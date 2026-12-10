using System.Data.Common;
using Compze.DbPool._internal.Connections;
using Compze.DbPool._private;
using Compze.Threading.Tasks;
using Compze.Threading;
using Compze.Threading.ResourceAccess;

#pragma warning disable CA1724 //I don't care that the class uses the same name as the namespace

namespace Compze.DbPool._internal;

///<summary>The one implementation of <see cref="IDbPool{TConnection}"/>: it reserves its databases from an <see cref="IDatabaseLender{TConnection}"/>,<br/>
/// as each database's package creates it, and tracks the connections it opens to them until they close.</summary>
sealed partial class DbPool<TConnection> : IDbPool<TConnection> where TConnection : DbConnection
{
   ///<summary>A pool whose reservations last <paramref name="reservationLength"/>, else <see cref="ReservationLengths.Default"/>, borrowing its<br/>
   /// databases from the lender <paramref name="lenderFor"/> creates for that length: how each database's package creates its pools.</summary>
   internal static IDbPool<TConnection> ReservingFrom(Func<TimeSpan, IDatabaseLender<TConnection>> lenderFor, TimeSpan? reservationLength)
   {
      var length = reservationLength ?? ReservationLengths.Default;
      ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(length, TimeSpan.Zero, nameof(reservationLength));
      return new DbPool<TConnection>(lenderFor(length));
   }

   ///<summary>Where the pool borrows its databases.</summary>
   readonly IDatabaseLender<TConnection> _lender;

   DbPool(IDatabaseLender<TConnection> lender) => _lender = lender;

   readonly NeverDisposedPoolDetector _neverDisposedPoolDetector = new();

   ///<summary>Whether <see cref="Dispose"/> has begun: read and written under the pool's lock.</summary>
   bool _disposed;

   ///<summary>How long a call waits for another call that is reserving and resetting the same database, and <see cref="Dispose"/> for the<br/>
   /// calls still doing so, or opening a connection: longer than a reservation waits for a free database, and than a reset takes on a server<br/>
   /// that a test suite keeps busy.</summary>
   static readonly WaitTimeout WaitForAnotherCallsPreparation = new(TimeSpan.FromMinutes(2));

   ///<summary>The pool's lock: held only to read and change the reservations and the connections open, never while a database is reserved or<br/>
   /// reset, nor while a connection opens.</summary>
   readonly IAwaitableThreadShared<Reservations> _reservations = IAwaitableThreadShared.New(new Reservations(), LockTimeout.Seconds(30));

   ///<inheritdoc/>
   public void DeclareSchema(string reservationName, IReadOnlyList<string> statements) =>
      _reservations.Update(reservations =>
      {
         ObjectDisposedException.ThrowIf(_disposed, this);
         reservations.Named(reservationName).Declare(statements);
      });

   ///<inheritdoc/>
   public IReservedDatabase<TConnection> DatabaseFor(string reservationName) =>
      _reservations.Update(reservations =>
      {
         ObjectDisposedException.ThrowIf(_disposed, this);
         return new ReservedDatabase(this, reservations.Named(reservationName), ConnectionSettings.None);
      });

   ///<inheritdoc/>
   public IReservedDatabase<TConnection> DatabaseFor(SharedReservation sharedReservation) =>
      _reservations.Update(reservations =>
      {
         ObjectDisposedException.ThrowIf(_disposed, this);
         return new ReservedDatabase(this, reservations.Joining(sharedReservation), ConnectionSettings.None);
      });

   IReservedDatabase IDbPool.DatabaseFor(string reservationName) => DatabaseFor(reservationName);
   IReservedDatabase IDbPool.DatabaseFor(SharedReservation sharedReservation) => DatabaseFor(sharedReservation);

   ///<summary>Opens a connection with <paramref name="settings"/> to the database of <paramref name="reservation"/>, borrowing the database<br/>
   /// first unless another call has, and tracks it until it closes.</summary>
   TConnection OpenConnection(Reservation reservation, ConnectionSettings settings, CancellationToken cancellationToken) =>
      InACall(reservation, lentDatabase =>
      {
         var connection = lentDatabase.NewConnection(settings);
         ConnectionHandedOut.Track(connection, reservation, settings, _reservations);
         try
         {
            connection.Open();
         }
         catch(Exception failure)
         {
            //Opening can fail after the connection opened, such as when an ambient transaction refuses it: it is closed, not left open.
            connection.Dispose();
            if(lentDatabase.ExplainedFailureToOpen(failure) is {} explained) throw explained;
            throw;
         }

         lentDatabase.Opened(connection, settings);
         return connection;
      }, cancellationToken);

   ///<summary><see cref="OpenConnection"/>, awaiting the lender, and the driver's opening.</summary>
   Task<TConnection> OpenConnectionAsync(Reservation reservation, ConnectionSettings settings, CancellationToken cancellationToken) =>
      InACallAsync(reservation, async lentDatabase =>
      {
         var connection = lentDatabase.NewConnection(settings);
         ConnectionHandedOut.Track(connection, reservation, settings, _reservations);
         try
         {
            await connection.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
         }
         catch(Exception failure)
         {
            //Opening can fail after the connection opened, such as when an ambient transaction refuses it: it is closed, not left open.
            await connection.DisposeAsync().caf();
            if(lentDatabase.ExplainedFailureToOpen(failure) is {} explained) throw explained;
            throw;
         }

         lentDatabase.Opened(connection, settings);
         return connection;
      }, cancellationToken);

   ///<summary>The reservation of the database of <paramref name="reservation"/>, for another process's pool to join: borrows the database first<br/>
   /// unless another call has.</summary>
   SharedReservation SharedWithAnotherProcess(Reservation reservation, CancellationToken cancellationToken) =>
      InACall(reservation, _ => reservation.Shared(_lender), cancellationToken);

   ///<summary><see cref="SharedWithAnotherProcess"/>, awaiting the lender.</summary>
   Task<SharedReservation> SharedWithAnotherProcessAsync(Reservation reservation, CancellationToken cancellationToken) =>
      InACallAsync(reservation, _ => Task.FromResult(reservation.Shared(_lender)), cancellationToken);

   ///<summary>Runs <paramref name="use"/> on the database of <paramref name="reservation"/> as a call that <see cref="Dispose"/> waits for. The call<br/>
   /// borrows the database first unless another call has, outside the pool's lock, while the other calls for the reservation wait for it.</summary>
   TResult InACall<TResult>(Reservation reservation, Func<LentDatabase<TConnection>, TResult> use, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var thisCallPreparesIt = _reservations.UpdateWhen(_ => !reservation.IsBeingPrepared,
                                                        reservations => BeginACall(reservations, reservation),
                                                        cancellationToken, timeout: WaitForAnotherCallsPreparation);
      try
      {
         if(thisCallPreparesIt) Prepare(reservation, cancellationToken);
         return use(reservation.LentDatabase);
      }
      finally
      {
         EndACall();
      }
   }

   ///<summary><see cref="InACall{TResult}"/>, awaiting the call that prepares the database, the lender, and <paramref name="use"/>.</summary>
   async Task<TResult> InACallAsync<TResult>(Reservation reservation, Func<LentDatabase<TConnection>, Task<TResult>> use, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var thisCallPreparesIt = await _reservations.UpdateWhenAsync(_ => !reservation.IsBeingPrepared,
                                                                   reservations => BeginACall(reservations, reservation),
                                                                   cancellationToken, timeout: WaitForAnotherCallsPreparation).caf();
      try
      {
         if(thisCallPreparesIt) await PrepareAsync(reservation, cancellationToken).caf();
         return await use(reservation.LentDatabase).caf();
      }
      finally
      {
         EndACall();
      }
   }

   ///<summary>Begins a call, under the pool's lock: returns whether it is the one that prepares <paramref name="reservation"/>.</summary>
   bool BeginACall(Reservations reservations, Reservation reservation)
   {
      ObjectDisposedException.ThrowIf(_disposed, this);
      reservations.CallBegan();
      return reservation.TryBeginPreparation();
   }

   void EndACall() => _reservations.Update(reservations => reservations.CallEnded());

   ///<summary>Borrows a database for <paramref name="reservation"/> outside the pool's lock. Whether it succeeds or throws, it ends the<br/>
   /// preparation, so that the calls waiting for it go on.</summary>
   void Prepare(Reservation reservation, CancellationToken cancellationToken)
   {
      LentDatabase<TConnection>? lentDatabase = null;
      try
      {
         lentDatabase = reservation.Borrow(_lender, cancellationToken);
      }
      finally
      {
         _reservations.Update(_ => reservation.EndPreparation(lentDatabase));
      }
   }

   ///<summary><see cref="Prepare"/>, awaiting the lender.</summary>
   async Task PrepareAsync(Reservation reservation, CancellationToken cancellationToken)
   {
      LentDatabase<TConnection>? lentDatabase = null;
      try
      {
         lentDatabase = await reservation.BorrowAsync(_lender, cancellationToken).caf();
      }
      finally
      {
         _reservations.Update(_ => reservation.EndPreparation(lentDatabase));
      }
   }

   ///<summary>Closes each connection the pool opened that is still open, and returns the pool's databases for other pools to reserve, once the<br/>
   /// calls still reserving or resetting one, or opening a connection, are done. Then throws if it closed any connection, and if the pool held<br/>
   /// a database past the end of its reservation, since another pool may then have reset it while it was still in use.</summary>
   public void Dispose()
   {
      var leftOpen = _reservations.UpdateWhen(reservations => reservations.NoCallIsUnderWay, reservations =>
      {
         if(_disposed) return null;
         _disposed = true;
         return reservations.TakeTheConnectionsStillOpen();
      }, CancellationToken.None, timeout: WaitForAnotherCallsPreparation);
      if(leftOpen is null) return;

      _neverDisposedPoolDetector.Dispose();
      leftOpen.ForEach(it => it.CloseAsItWasLeftOpen());
#pragma warning disable CA1065 // Magnus's decision, 2026-11-27: a pool that held a database past its reservation fails loudly here, at its end, since another pool may have reset the database while it was in use. A log entry would go unread. The same for connections left open, 2026-12-06.
      try
      {
         _lender.TakeBackEverythingLent();
      }
      catch(DatabaseHeldPastItsReservationException heldPastItsReservation) when(leftOpen.Count != 0)
      {
         throw new AggregateException(heldPastItsReservation, new ConnectionsLeftOpenException(leftOpen));
      }
      finally
      {
         _lender.Dispose();
      }

      if(leftOpen.Count != 0) throw new ConnectionsLeftOpenException(leftOpen);
#pragma warning restore CA1065
   }
}
