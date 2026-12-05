using System.Diagnostics;
using Compze.DbPool._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool._internal.Tasks;
using Compze.Threading;
using Compze.Threading.ResourceAccess;

namespace Compze.DbPool.ServiceClient._private;

///<summary>The <see cref="IDatabaseLender"/> of a <see cref="IDbPool"/> that reserves its databases from the DbPool service: the service<br/>
/// lends databases it has emptied already, and empties them again, in the background, once the pool returns them.</summary>
///<remarks>It keeps the connection that opened the pool at the service until it is disposed: the service holds the pool open until that<br/>
/// connection ends, and takes the pool's databases back if it ends first, as when the process ends.</remarks>
sealed class DbPoolServiceLender : IDatabaseLender
{
   static readonly WaitTimeout WaitForAnotherCallOpeningThePool = new(TimeSpan.FromMinutes(2));

   readonly DbPoolServiceClient _service;
   readonly SqlEngine _engine;
   readonly TimeSpan _reservationLength;
   readonly Action<string> _clearDriverPools;
   readonly IAwaitableThreadShared<PoolAtTheService> _pool = IAwaitableThreadShared.New(new PoolAtTheService());

   internal DbPoolServiceLender(DbPoolServiceClient service, SqlEngine engine, TimeSpan reservationLength, Action<string> clearDriverPools)
   {
      _service = service;
      _engine = engine;
      _reservationLength = reservationLength;
      _clearDriverPools = clearDriverPools;
   }

   ///<summary>Reserves a database for <paramref name="reservationName"/>, set up by the service with <paramref name="schema"/>.</summary>
   public LentDatabase Lend(string reservationName, DatabaseSchema schema, CancellationToken cancellationToken)
   {
      var poolId = OpenedPoolId(cancellationToken);
      return Lent(_service.Exchange(new ReserveDatabase(_engine, poolId, reservationName, schema.Statements), cancellationToken), reservationName);
   }

   ///<summary><see cref="Lend"/>, for a caller that awaits it.</summary>
   public async Task<LentDatabase> LendAsync(string reservationName, DatabaseSchema schema, CancellationToken cancellationToken)
   {
      var poolId = await OpenedPoolIdAsync(cancellationToken).caf();
      return Lent(await _service.ExchangeAsync(new ReserveDatabase(_engine, poolId, reservationName, schema.Statements), cancellationToken).caf(), reservationName);
   }

   LentDatabase Lent(DatabaseReserved reserved, string reservationName)
   {
      _pool.Update(it => it.Lent.Add(new DatabaseLent(reserved, reservationName)));
      return new LentDatabase(reserved.DatabaseName, reserved.ConnectionString);
   }

   ///<summary>The identity of this pool at the service, which the first call opens the pool under, while the others wait for it: a new one,<br/>
   /// which the service takes from the pool, so that opening it again, as after an answer that was lost, opens nothing more.</summary>
   Guid OpenedPoolId(CancellationToken cancellationToken)
   {
      var (poolId, thisCallOpensIt) = _pool.UpdateWhen(it => !it.IsBeingOpened,
                                                       it => it.Id is {} id ? (id, false) : (Guid.Empty, it.IsBeingOpened = true),
                                                       cancellationToken, timeout: WaitForAnotherCallOpeningThePool);
      if(!thisCallOpensIt) return poolId;

      (Guid Id, ConnectionToTheService HoldingItOpen)? opened = null;
      try
      {
         var id = Guid.CreateVersion7();
         opened = (id, _service.OpenPool(new OpenPool(_engine, id, _reservationLength), cancellationToken));
         return id;
      }
      finally
      {
         _pool.Update(it => it.Opened(opened));
      }
   }

   ///<summary><see cref="OpenedPoolId"/>, awaiting the call that opens the pool, and the service.</summary>
   async Task<Guid> OpenedPoolIdAsync(CancellationToken cancellationToken)
   {
      var (poolId, thisCallOpensIt) = await _pool.UpdateWhenAsync(it => !it.IsBeingOpened,
                                                                  it => it.Id is {} id ? (id, false) : (Guid.Empty, it.IsBeingOpened = true),
                                                                  cancellationToken, timeout: WaitForAnotherCallOpeningThePool).caf();
      if(!thisCallOpensIt) return poolId;

      (Guid Id, ConnectionToTheService HoldingItOpen)? opened = null;
      try
      {
         var id = Guid.CreateVersion7();
         opened = (id, await _service.OpenPoolAsync(new OpenPool(_engine, id, _reservationLength), cancellationToken).caf());
         return id;
      }
      finally
      {
         _pool.Update(it => it.Opened(opened));
      }
   }

   public void TakeBackEverythingLent()
   {
      var (poolId, lent) = _pool.Read(it => (it.Id, it.Lent.ToList()));
      if(poolId is not {} id) return;
      //todo: (compze-owner-rep, 2026-12-04) Keeping the process's connections to a returned database, for its next borrower in the
      //   process to reuse (2bc7702a0 and 7e9c4ad16, reverted in f67b0d6b6), comes back as a change of its own: bounded so that database
      //   servers at their default connection limits suffice, which CI's (100 on PostgreSQL, 151 on MySQL) did not, proven in CI first,
      //   and with a specification that runs against a server at its default limit, or one set low on purpose, so it can't regress silently.
      lent.ForEach(database => _clearDriverPools(database.ConnectionString));
      _service.Exchange(new ReturnPool(_engine, id), CancellationToken.None);
      var heldPastTheirReservations = lent.Where(database => database.HeldFor > _reservationLength).ToList();
      if(heldPastTheirReservations.Count != 0)
         throw new DatabaseHeldPastItsReservationException([..heldPastTheirReservations.Select(it => it.HeldPastItsEnd())], _reservationLength);
   }

   ///<summary>Ends the connection that holds the pool open at the service: once the pool is returned, or, when it wasn't, so that the service<br/>
   /// takes it back.</summary>
   public void Dispose() => _pool.Update(it => it.TakeTheConnectionHoldingItOpen())?.Dispose();

   ///<summary>The pool as the service knows it: its identity once opened, the connection that holds it open at the service, and the databases<br/>
   /// lent to it.</summary>
   sealed class PoolAtTheService
   {
      ConnectionToTheService? _holdingItOpen;

      internal Guid? Id { get; private set; }
      internal bool IsBeingOpened { get; set; }
      internal List<DatabaseLent> Lent { get; } = [];

      internal void Opened((Guid Id, ConnectionToTheService HoldingItOpen)? opened)
      {
         Id = opened?.Id;
         _holdingItOpen = opened?.HoldingItOpen;
         IsBeingOpened = false;
      }

      ///<summary>The connection that holds the pool open, which the caller ends, or null when none does.</summary>
      internal ConnectionToTheService? TakeTheConnectionHoldingItOpen()
      {
         var holdingItOpen = _holdingItOpen;
         _holdingItOpen = null;
         return holdingItOpen;
      }
   }

   ///<summary>A database the service lent the pool, and how long the pool has held it: from when the service's answer arrived, which is no<br/>
   /// earlier than the service's grant, so a pool may hold a database a few milliseconds longer than it says.</summary>
   sealed class DatabaseLent
   {
      readonly string _databaseName;
      readonly string _reservationName;
      readonly Stopwatch _heldFor = Stopwatch.StartNew();

      internal DatabaseLent(DatabaseReserved reserved, string reservationName)
      {
         _databaseName = reserved.DatabaseName;
         ConnectionString = reserved.ConnectionString;
         _reservationName = reservationName;
      }

      internal string ConnectionString { get; }
      internal TimeSpan HeldFor => _heldFor.Elapsed;
      internal ReservationHeldPastItsEnd HeldPastItsEnd() => new(_databaseName, _reservationName, HeldFor);
   }
}
