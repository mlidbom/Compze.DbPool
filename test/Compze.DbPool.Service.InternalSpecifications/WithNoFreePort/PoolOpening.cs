using System.Diagnostics;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._private;
using Compze.DbPool.ServiceClient._private.Connecting;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service.InternalSpecifications.WithNoFreePort;

///<summary>How a request to open a pool ended, made through a <see cref="DbPoolServiceClient"/> of a specification's own, which knows of the<br/>
/// service only what its own requests have shown it, as the client of a new process does.</summary>
sealed class PoolOpening
{
   PoolOpening(Exception thrown, TimeSpan took)
   {
      Thrown = thrown.GetType().Name;
      Message = thrown.Message;
      Took = took;
   }

   ///<summary>The type of the exception that the request threw.</summary>
   public string Thrown { get; }

   public string Message { get; }
   public TimeSpan Took { get; }

   ///<summary>A new client of the service at <paramref name="address"/>, as the project's setting would name it, that connects over<br/>
   /// <paramref name="network"/>.</summary>
   internal static DbPoolServiceClient NewClient(string address, INetwork network)
   {
      TheProjectsDbPoolServiceSetting.PointThePoolsAt(address);
      try
      {
         return new DbPoolServiceClient(ConfiguredDbPoolService.OfThisProcess, network);
      }
      finally
      {
         TheProjectsDbPoolServiceSetting.PutBack();
      }
   }

   ///<summary>How the first request of a new client ends, made synchronously by one client and asynchronously by another, beside each other. Each<br/>
   /// connects over a network of its own, as <paramref name="newConnecting"/> has it.</summary>
   internal static async Task<IReadOnlyList<PoolOpening>> FirstOfNewClientsAsync(string address, Func<NetworkTestDouble.Connecting> newConnecting) =>
      await BothWaysAsync(() => NewClient(address, new NetworkTestDouble(newConnecting())));

   ///<summary>How a request ends, made synchronously by one client and asynchronously by another, beside each other.</summary>
   internal static async Task<IReadOnlyList<PoolOpening>> BothWaysAsync(Func<DbPoolServiceClient> getClient)
   {
      var synchronousClient = getClient();
      var asynchronousClient = getClient();
      return await Task.WhenAll(SynchronousAsync(synchronousClient), AsynchronousAsync(asynchronousClient));
   }

   ///<summary>How a synchronous request of <paramref name="client"/> ends, made on a thread of its own.</summary>
   internal static Task<PoolOpening> SynchronousAsync(DbPoolServiceClient client) =>
      EndedAsync(() => Task.RunOnDedicatedThreadAsync(() => client.OpenPool(NewRequest(), CancellationToken.None)));

   ///<summary>How an asynchronous request of <paramref name="client"/> ends.</summary>
   internal static Task<PoolOpening> AsynchronousAsync(DbPoolServiceClient client) =>
      EndedAsync(() => client.OpenPoolAsync(NewRequest(), CancellationToken.None));

   static OpenPool NewRequest() => new(SqlEngine.PostgreSql, Guid.CreateVersion7(), TimeSpan.FromMinutes(2));

   static async Task<PoolOpening> EndedAsync(Func<Task<ConnectionToTheService>> open)
   {
      var startedAt = Stopwatch.GetTimestamp();
      try
      {
         await (await open()).DisposeAsync();
      }
#pragma warning disable CA1031 // What the request threw is what the specifications assert on.
      catch(Exception thrown)
#pragma warning restore CA1031
      {
         return new PoolOpening(thrown, Stopwatch.GetElapsedTime(startedAt));
      }

      throw new InvalidOperationException("The service opened the pool: the specifications ask one that owns no SQL instance, which refuses.");
   }
}
