using System.Data.Common;
using System.Diagnostics;
using Compze.DbPool._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._internal;
using Compze.Threading.Tasks;
using Compze.Threading;
using Compze.Threading.ResourceAccess;

namespace Compze.DbPool.ServiceClient._private;

///<summary>The <see cref="IDatabaseLender{TConnection}"/> of a <see cref="IDbPool"/> that reserves its databases from the DbPool service: the<br/>
/// service lends databases it has emptied already, and empties them again, in the background, once the pool returns them.</summary>
///<remarks>It keeps the connection that opened the pool at the service until it is disposed: the service holds the pool open until that<br/>
/// connection ends, and takes the pool's databases back if it ends first, as when the process ends.</remarks>
sealed class DbPoolServiceLender<TConnection> : IDatabaseLender<TConnection> where TConnection : DbConnection
{
   static readonly WaitTimeout WaitForAnotherCallOpeningThePool = new(TimeSpan.FromMinutes(2));

   ///<summary>How long a lend or a join may take before the client says so on the standard error: one of a database the service had ready<br/>
   /// takes milliseconds, and one it waited seconds for, such as for a database server that stalls on its disk, ate much of the time a test<br/>
   /// or an operation it waited in had.</summary>
   static TimeSpan LongForALend => TimeSpan.FromSeconds(2);

   readonly DbPoolServiceClient _service;
   readonly SqlEngine _engine;
   readonly CommitDurability _durability;
   readonly TimeSpan _reservationLength;
   readonly DriverPoolsOfLentDatabases<TConnection> _driverPools;

   readonly IAwaitableThreadShared<PoolAtTheService> _pool = IAwaitableThreadShared.New(new PoolAtTheService());

   internal DbPoolServiceLender(DbPoolServiceClient service, SqlEngine engine, CommitDurability durability, TimeSpan reservationLength, DriverPoolsOfLentDatabases<TConnection> driverPools)
   {
      _service = service;
      _engine = engine;
      _durability = durability;
      _reservationLength = reservationLength;
      _driverPools = driverPools;
   }

   ///<summary>Reserves a database for <paramref name="reservationName"/>, set up by the service with <paramref name="schema"/>: one the process<br/>
   /// keeps idle connections to, when the service has one ready.</summary>
   public LentDatabase<TConnection> Lend(string reservationName, DatabaseSchema schema, CancellationToken cancellationToken)
   {
      var startedAt = Stopwatch.GetTimestamp();
      var poolId = OpenedPoolId(cancellationToken);
      var lent = Lent(DatabaseLentBy(_service.Exchange(RequestToReserve(poolId, reservationName, schema), cancellationToken)), reservationName);
      SayIfItTookLong(startedAt, $"the lend of a database for the reservation '{reservationName}'", lent);
      return lent;
   }

   ///<summary><see cref="Lend"/>, for a caller that awaits it.</summary>
   public async Task<LentDatabase<TConnection>> LendAsync(string reservationName, DatabaseSchema schema, CancellationToken cancellationToken)
   {
      var startedAt = Stopwatch.GetTimestamp();
      var poolId = await OpenedPoolIdAsync(cancellationToken).caf();
      var reserved = await _service.ExchangeAsync(RequestToReserve(poolId, reservationName, schema), cancellationToken).caf();
      var lent = Lent(await DatabaseLentByAsync(reserved, cancellationToken).caf(), reservationName);
      SayIfItTookLong(startedAt, $"the lend of a database for the reservation '{reservationName}'", lent);
      return lent;
   }

   ///<summary>The request that reserves a database for <paramref name="reservationName"/>, naming the databases whose idle connections the<br/>
   /// process keeps, for the service to lend one of them first.</summary>
   ReserveDatabase RequestToReserve(Guid poolId, string reservationName, DatabaseSchema schema) =>
      new(_engine, poolId, reservationName, schema.Statements, _driverPools.NamesOfTheDatabasesKept, _durability);

   ///<summary>Joins the reservation another process's pool shares: the service lends this pool its database too.</summary>
   public LentDatabase<TConnection> Join(SharedReservation sharedReservation, CancellationToken cancellationToken)
   {
      var startedAt = Stopwatch.GetTimestamp();
      var poolId = OpenedPoolId(cancellationToken);
      var joined = Joined(DatabaseLentBy(_service.Exchange(new JoinReservation(_engine, poolId, sharedReservation.PoolId, sharedReservation.ReservationName, _durability), cancellationToken)));
      SayIfItTookLong(startedAt, $"the join of the shared reservation '{sharedReservation.ReservationName}'", joined);
      return joined;
   }

   ///<summary><see cref="Join"/>, for a caller that awaits it.</summary>
   public async Task<LentDatabase<TConnection>> JoinAsync(SharedReservation sharedReservation, CancellationToken cancellationToken)
   {
      var startedAt = Stopwatch.GetTimestamp();
      var poolId = await OpenedPoolIdAsync(cancellationToken).caf();
      var reserved = await _service.ExchangeAsync(new JoinReservation(_engine, poolId, sharedReservation.PoolId, sharedReservation.ReservationName, _durability), cancellationToken).caf();
      var joined = Joined(await DatabaseLentByAsync(reserved, cancellationToken).caf());
      SayIfItTookLong(startedAt, $"the join of the shared reservation '{sharedReservation.ReservationName}'", joined);
      return joined;
   }

   ///<summary>Says on the standard error, as the client says what it handled, that <paramref name="whatTookLong"/>, which started at<br/>
   /// <paramref name="startedAt"/> and got <paramref name="database"/>, took longer than <see cref="LongForALend"/>: naming the database's<br/>
   /// server, by its engine and the service that lends on it, and how long it took. Its time includes opening the pool at the service, for<br/>
   /// the first, and waiting for the service to have a database ready.</summary>
   void SayIfItTookLong(long startedAt, string whatTookLong, LentDatabase<TConnection> database)
   {
      var took = Stopwatch.GetElapsedTime(startedAt);
      if(took < LongForALend) return;
      Console.Error.WriteLine($"Compze.DbPool: {whatTookLong} took {took.TotalSeconds:F1} seconds: the {_engine} database {database.Name}, from the DbPool service at {_service.ServiceAddress}.");
   }

   public SharedReservation Sharing(string reservationName) =>
      new(_pool.Read(it => it.Id) ?? throw new InvalidOperationException("The pool is open at the service once it has been lent a database: only a reservation lent is shared."), reservationName);

   LentDatabase<TConnection> Lent(DatabaseLentByTheService<TConnection> database, string reservationName)
   {
      _pool.Update(it => it.Lent.Add(new DatabaseLent(database, reservationName)));
      return database;
   }

   LentDatabase<TConnection> Joined(DatabaseLentByTheService<TConnection> database)
   {
      _pool.Update(it => it.Joined.Add(database));
      return database;
   }

   ///<summary>The database the service's answer <paramref name="reserved"/> lends, connected to with the connection string a borrower gets:<br/>
   /// <see cref="Driver{TConnection}.ConnectionStringOfABorrower"/>. The idle connections the process kept to it are its borrower's now: see<br/>
   /// <see cref="DriverPoolsOfLentDatabases{TConnection}.Lent"/>.</summary>
   DatabaseLentByTheService<TConnection> DatabaseLentBy(DatabaseReserved reserved)
   {
      var connectionString = _driverPools.Driver.ConnectionStringOfABorrower(reserved.ConnectionString);
      _driverPools.Lent(connectionString);
      return new DatabaseLentByTheService<TConnection>(reserved.DatabaseName, connectionString, _driverPools);
   }

   ///<summary><see cref="DatabaseLentBy"/>, for a caller that awaits it.</summary>
   async Task<DatabaseLentByTheService<TConnection>> DatabaseLentByAsync(DatabaseReserved reserved, CancellationToken cancellationToken)
   {
      var connectionString = _driverPools.Driver.ConnectionStringOfABorrower(reserved.ConnectionString);
      await _driverPools.LentAsync(connectionString, cancellationToken).caf();
      return new DatabaseLentByTheService<TConnection>(reserved.DatabaseName, connectionString, _driverPools);
   }

   ///<summary>The request that opens the pool at the service under <paramref name="poolId"/>, which returns no session holding locks: it closes<br/>
   /// each connection it opened, and has the server reset each session the driver keeps, before it returns a database.</summary>
   OpenPool RequestToOpenThePoolUnder(Guid poolId) => new(_engine, poolId, _reservationLength, returnsNoSessionHoldingLocks: true, openedBy: ClientProcess.Current, durability: _durability);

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
         opened = (id, _service.OpenPool(RequestToOpenThePoolUnder(id), cancellationToken));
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
         opened = (id, await _service.OpenPoolAsync(RequestToOpenThePoolUnder(id), cancellationToken).caf());
         return id;
      }
      finally
      {
         _pool.Update(it => it.Opened(opened));
      }
   }

   ///<summary>Has the server reset the sessions the driver keeps of each database lent or joined, then returns the pool at the service: the<br/>
   /// service takes back the databases lent, and forgets those joined, which stay the pools' that shared them. A database held past the end of<br/>
   /// its reservation, which the service retires and drops, keeps no idle connection of the process's.</summary>
   public void TakeBackEverythingLent()
   {
      var (poolId, lent, joined) = _pool.Read(it => (it.Id, it.Lent.ToList(), it.Joined.ToList()));
      if(poolId is not {} id) return;
      var heldPastTheirReservations = lent.Where(database => database.HeldFor > _reservationLength).ToList();
      lent.ForEach(it =>
      {
         if(heldPastTheirReservations.Contains(it)) it.Database.ReturningRetired();
         else it.Database.Returning();
      });
      joined.ForEach(it => it.Returning());
      _service.Exchange(new ReturnPool(_engine, id, _durability), CancellationToken.None);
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

      ///<summary>The databases of other processes' pools that the pool joined.</summary>
      internal List<DatabaseLentByTheService<TConnection>> Joined { get; } = [];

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
      readonly string _reservationName;
      readonly Stopwatch _heldFor = Stopwatch.StartNew();

      internal DatabaseLent(DatabaseLentByTheService<TConnection> database, string reservationName)
      {
         Database = database;
         _reservationName = reservationName;
      }

      internal DatabaseLentByTheService<TConnection> Database { get; }
      internal TimeSpan HeldFor => _heldFor.Elapsed;
      internal ReservationHeldPastItsEnd HeldPastItsEnd() => new(Database.Name, _reservationName, HeldFor);
   }
}
