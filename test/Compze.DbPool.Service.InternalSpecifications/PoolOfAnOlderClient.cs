using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._private;
using Compze.DbPool.ServiceClient._private.Connecting;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>A pool of a DbPool client of 0.21.0-alpha or earlier, which handed out connection strings: it opens its pool at the service with the<br/>
/// request such a client wrote, which says nothing of its users' sessions. The service reads that as one may still hold locks in a database the<br/>
/// pool returns, and so looks for such sessions, and ends them. Its reservations name no database its process keeps connections to, as no<br/>
/// client of 0.23.0-alpha and earlier did. It reserves where the pools of this process do.</summary>
///<remarks>Its requests to open the pool and to reserve a database are written here as such a client wrote them, not made of this version's<br/>
/// <see cref="OpenPool"/> and <see cref="ReserveDatabase"/>: so that the service is seen to serve what older clients send, whatever this<br/>
/// version's requests have since gained.</remarks>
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
      await using var connection = Connected();
      await connection.Stream.WriteAsync(WithItsLength(TheRequestOfAnOlderClient(new JsonObject
      {
         ["Operation"] = "ReserveDatabase",
         ["ReservationName"] = reservationName,
         ["SchemaStatements"] = new JsonArray([..schemaStatements.Select(it => JsonValue.Create(it))])
      })));
      var reserved = await new DbPoolServiceWire(connection.Stream).ReadAnswerAsync<DatabaseReserved>(CancellationToken.None);
      reserved.AssertNotRefused();
      return reserved.ConnectionString;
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
         await connection.Stream.WriteAsync(WithItsLength(TheRequestOfAnOlderClient(new JsonObject
         {
            ["Operation"] = "OpenPool",
            ["ReservationLength"] = _reservationLength.ToString("c", CultureInfo.InvariantCulture)
         })));
         (await new DbPoolServiceWire(connection.Stream).ReadAnswerAsync<PoolOpened>(CancellationToken.None)).AssertNotRefused();
         return connection;
      }
      catch
      {
         await connection.DisposeAsync();
         throw;
      }
   }

   ConnectionToTheService Connected() => new(BlockingConnect.To(INetwork.OperatingSystem, _configuredService.Address.EndPoint, DbPoolServiceWire.PatienceForAnAnswer, CancellationToken.None));

   ///<summary>The request whose own properties are <paramref name="ofTheOperation"/>, as an older client wrote it: with what every request has.</summary>
   byte[] TheRequestOfAnOlderClient(JsonObject ofTheOperation)
   {
      ofTheOperation["Engine"] = _engine.ToString();
      ofTheOperation["PoolId"] = _id;
      ofTheOperation["ProtocolVersion"] = DbPoolServiceWire.ProtocolVersion;
      return Encoding.UTF8.GetBytes(ofTheOperation.ToJsonString());
   }

   static byte[] WithItsLength(byte[] message)
   {
      var written = new byte[sizeof(int) + message.Length];
      BinaryPrimitives.WriteInt32BigEndian(written, message.Length);
      message.CopyTo(written, sizeof(int));
      return written;
   }

   public async ValueTask DisposeAsync()
   {
      if(_holdingItOpen is {} holdingItOpen) await holdingItOpen.DisposeAsync();
      _holdingItOpen = null;
   }
}
