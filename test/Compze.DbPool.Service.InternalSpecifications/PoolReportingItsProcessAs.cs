using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>A pool whose client tells the service that the process that opens it is <see cref="_process"/>, whatever process opens it: so that a<br/>
/// specification on one machine sees what the service lends a process on another machine, or not on Windows. It reserves where the pools of<br/>
/// this process do, and hands out the connection strings the service lends.</summary>
sealed class PoolReportingItsProcessAs : IAsyncDisposable
{
   readonly DbPoolServiceClient _service = DbPoolServiceClient.Of(ConfiguredDbPoolService.OfThisProcess);
   readonly SqlEngine _engine;
   readonly ClientProcess _process;
   readonly Guid _id = Guid.CreateVersion7();
   ConnectionToTheService? _holdingItOpen;

   internal PoolReportingItsProcessAs(SqlEngine engine, ClientProcess process)
   {
      _engine = engine;
      _process = process;
   }

   ///<summary>The connection string of the database the service reserves for the pool under <paramref name="reservationName"/>, empty.</summary>
   internal async Task<string> ConnectionStringForAsync(string reservationName)
   {
      _holdingItOpen ??= await _service.OpenPoolAsync(new OpenPool(_engine, _id, TimeSpan.FromMinutes(2), returnsNoSessionHoldingLocks: true, openedBy: _process), CancellationToken.None);
      return (await _service.ExchangeAsync(new ReserveDatabase(_engine, _id, reservationName, []), CancellationToken.None)).ConnectionString;
   }

   ///<summary>Returns the pool's databases, and ends the connection that holds it open.</summary>
   public async ValueTask DisposeAsync()
   {
      if(_holdingItOpen is not {} holdingItOpen) return;
      await _service.ExchangeAsync(new ReturnPool(_engine, _id), CancellationToken.None);
      await holdingItOpen.DisposeAsync();
      _holdingItOpen = null;
   }
}
