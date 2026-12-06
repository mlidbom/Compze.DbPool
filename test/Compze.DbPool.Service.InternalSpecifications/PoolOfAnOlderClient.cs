using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>A pool of a DbPool client of 0.21.0-alpha or earlier, which handed out connection strings: it opens its pool at the service with the<br/>
/// request such a client wrote, which says nothing of its users' sessions. The service reads that as one may still hold locks in a database the<br/>
/// pool returns, and so looks for such sessions, and ends them. It reserves where the pools of this process do.</summary>
///<remarks>Its request to open the pool is written here as such a client wrote it, not made of this version's <see cref="OpenPool"/>: so that<br/>
/// the service is seen to serve what older clients send, whatever this version's request has since gained.</remarks>
sealed class PoolOfAnOlderClient : IAsyncDisposable
{
   readonly ConfiguredDbPoolService _configuredService = ConfiguredDbPoolService.OfThisProcess;
   readonly SqlEngine _engine;
   readonly Guid _id = Guid.CreateVersion7();
   readonly TimeSpan _reservationLength;
   ConnectionToTheService? _holdingItOpen;

   internal PoolOfAnOlderClient(SqlEngine engine, TimeSpan reservationLength)
   {
      _engine = engine;
      _reservationLength = reservationLength;
   }

   DbPoolServiceClient Service => DbPoolServiceClient.Of(_configuredService);

   ///<summary>The connection string of the database the service reserves for the pool under <paramref name="reservationName"/>, set up with<br/>
   /// <paramref name="schemaStatements"/>: as an older client handed out.</summary>
   internal async Task<string> ConnectionStringForAsync(string reservationName, params IReadOnlyList<string> schemaStatements)
   {
      _holdingItOpen ??= await OpenedAsAnOlderClientOpenedItAsync();
      return (await Service.ExchangeAsync(new ReserveDatabase(_engine, _id, reservationName, schemaStatements), CancellationToken.None)).ConnectionString;
   }

   ///<summary>Returns the pool's databases: throws when the service refuses.</summary>
   internal async Task ReturnAsync()
   {
      await Service.ExchangeAsync(new ReturnPool(_engine, _id), CancellationToken.None);
      await DisposeAsync();
   }

   ///<summary>Opens the pool with the request a client of 0.21.0-alpha wrote, over a connection of its own, which then holds the pool open.</summary>
   async Task<ConnectionToTheService> OpenedAsAnOlderClientOpenedItAsync()
   {
      var connection = Connected();
      try
      {
         await connection.Stream.WriteAsync(WithItsLength(TheRequestOfAnOlderClient()));
         (await new DbPoolServiceWire(connection.Stream).ReadAnswerAsync<PoolOpened>(CancellationToken.None)).AssertNotRefused();
         return connection;
      }
      catch
      {
         await connection.DisposeAsync();
         throw;
      }

      ConnectionToTheService Connected() => new(BlockingConnect.To(_configuredService.Address.EndPoint, DbPoolServiceWire.PatienceForAnAnswer, CancellationToken.None));

      byte[] TheRequestOfAnOlderClient() => Encoding.UTF8.GetBytes(new JsonObject
      {
         ["Operation"] = "OpenPool",
         ["ReservationLength"] = _reservationLength.ToString("c", CultureInfo.InvariantCulture),
         ["Engine"] = _engine.ToString(),
         ["PoolId"] = _id,
         ["ProtocolVersion"] = DbPoolServiceWire.ProtocolVersion
      }.ToJsonString());

      static byte[] WithItsLength(byte[] message)
      {
         var written = new byte[sizeof(int) + message.Length];
         BinaryPrimitives.WriteInt32BigEndian(written, message.Length);
         message.CopyTo(written, sizeof(int));
         return written;
      }
   }

   public async ValueTask DisposeAsync()
   {
      if(_holdingItOpen is {} holdingItOpen) await holdingItOpen.DisposeAsync();
      _holdingItOpen = null;
   }
}
