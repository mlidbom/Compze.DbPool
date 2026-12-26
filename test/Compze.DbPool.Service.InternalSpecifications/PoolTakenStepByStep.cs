using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>A pool that takes each step at the service as a specification has it take it, where an <see cref="IDbPool"/> takes several in one<br/>
/// call: so that the connection holding it open ends with the pool never returned, as when its process is killed, at a moment the<br/>
/// specification chooses, and so that it makes a return again. It reserves where the pools of this process do.</summary>
sealed class PoolTakenStepByStep : IAsyncDisposable
{
   readonly DbPoolServiceClient _service = DbPoolServiceClient.Of(ConfiguredDbPoolService.OfThisProcess);
   readonly SqlEngine _engine;
   readonly bool _returnsNoSessionHoldingLocks;
   readonly TimeSpan _reservationLength;
   readonly Guid _id = Guid.CreateVersion7();
   ConnectionToTheService? _holdingItOpen;

   ///<param name="engine">The engine of the instance it is a pool of.</param>
   ///<param name="returnsNoSessionHoldingLocks">Whether it tells the service that no session of its holds a lock in a database once it is<br/>
   /// returned, as this version's client does, and one of 0.21.0-alpha and earlier doesn't.</param>
   ///<param name="reservationLength">How long its reservations last: two minutes when not given.</param>
   internal PoolTakenStepByStep(SqlEngine engine, bool returnsNoSessionHoldingLocks, TimeSpan? reservationLength = null)
   {
      _engine = engine;
      _reservationLength = reservationLength ?? TimeSpan.FromMinutes(2);
      _returnsNoSessionHoldingLocks = returnsNoSessionHoldingLocks;
   }

   ///<summary>Reserves a database for <paramref name="reservationName"/>, empty, and returns the reservation for another pool to join.</summary>
   internal async Task<SharedReservation> ShareAsync(string reservationName)
   {
      await ReserveAsync(reservationName);
      return new SharedReservation(_id, reservationName);
   }

   ///<summary>Reserves a database for <paramref name="reservationName"/>, set up with <paramref name="schemaStatements"/>, and returns its name.</summary>
   internal async Task<string> ReserveAsync(string reservationName, params IReadOnlyList<string> schemaStatements)
   {
      await OpenAsync();
      return (await _service.ExchangeAsync(new ReserveDatabase(_engine, _id, reservationName, schemaStatements), CancellationToken.None)).DatabaseName;
   }

   ///<summary>Joins the reservation <paramref name="shared"/>: throws when the service refuses.</summary>
   internal async Task JoinAsync(SharedReservation shared)
   {
      await OpenAsync();
      await _service.ExchangeAsync(new JoinReservation(_engine, _id, shared.PoolId, shared.ReservationName), CancellationToken.None);
   }

   async Task OpenAsync() =>
      _holdingItOpen ??= await _service.OpenPoolAsync(new OpenPool(_engine, _id, _reservationLength, _returnsNoSessionHoldingLocks, ClientProcess.Current), CancellationToken.None);

   ///<summary>Asks the service to return the pool: throws when the service refuses. Cancelling <paramref name="cancellationToken"/> ends the<br/>
   /// connection the return went over, so that its answer is lost.</summary>
   internal async Task ReturnAsync(CancellationToken cancellationToken = default) => await _service.ExchangeAsync(new ReturnPool(_engine, _id), cancellationToken);

   ///<summary>Ends the connection that holds the pool open, as the operating system does once the pool's process has ended.</summary>
   internal async Task EndTheConnectionHoldingItOpenAsync()
   {
      if(_holdingItOpen is {} holdingItOpen) await holdingItOpen.DisposeAsync();
      _holdingItOpen = null;
   }

   public async ValueTask DisposeAsync() => await EndTheConnectionHoldingItOpenAsync();
}
