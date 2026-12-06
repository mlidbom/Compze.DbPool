using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>A pool of a DbPool client of 0.21.0-alpha or earlier, which handed out connection strings: it opens its pool at the service saying<br/>
/// nothing of its users' sessions, which the service reads as that one may still hold locks in a database the pool returns, and so looks for<br/>
/// such sessions, and ends them. It reserves where the pools of this process do.</summary>
sealed class PoolOfAnOlderClient : IAsyncDisposable
{
   readonly DbPoolServiceClient _service = DbPoolServiceClient.Of(ConfiguredDbPoolService.OfThisProcess);
   readonly SqlEngine _engine;
   readonly Guid _id = Guid.CreateVersion7();
   readonly TimeSpan _reservationLength;
   ConnectionToTheService? _holdingItOpen;

   internal PoolOfAnOlderClient(SqlEngine engine, TimeSpan reservationLength)
   {
      _engine = engine;
      _reservationLength = reservationLength;
   }

   ///<summary>The connection string of the database the service reserves for the pool under <paramref name="reservationName"/>, set up with<br/>
   /// <paramref name="schemaStatements"/>: as an older client handed out.</summary>
   internal async Task<string> ConnectionStringForAsync(string reservationName, params IReadOnlyList<string> schemaStatements)
   {
      _holdingItOpen ??= await _service.OpenPoolAsync(new OpenPool(_engine, _id, _reservationLength, returnsNoSessionHoldingLocks: false), CancellationToken.None);
      return (await _service.ExchangeAsync(new ReserveDatabase(_engine, _id, reservationName, schemaStatements), CancellationToken.None)).ConnectionString;
   }

   ///<summary>Returns the pool's databases: throws when the service refuses.</summary>
   internal async Task ReturnAsync()
   {
      await _service.ExchangeAsync(new ReturnPool(_engine, _id), CancellationToken.None);
      await DisposeAsync();
   }

   public async ValueTask DisposeAsync()
   {
      if(_holdingItOpen is {} holdingItOpen) await holdingItOpen.DisposeAsync();
      _holdingItOpen = null;
   }
}
