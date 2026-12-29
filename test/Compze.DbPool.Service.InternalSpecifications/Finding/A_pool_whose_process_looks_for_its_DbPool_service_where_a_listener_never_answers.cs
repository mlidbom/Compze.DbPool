using System.Net;
using System.Net.Sockets;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.ServiceClient;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Finding;

///<summary>A pool whose process looks for its DbPool service, for the first time, where something listens and never accepts a connection, as a<br/>
/// DbPool service too starved to run does: the operating system completes the connect, and the request gets no answer. Once the 45 seconds a<br/>
/// pool waits for an answer have passed, it is told so, with <see cref="DbPoolServiceNotFoundException"/>, and nothing it didn't see: neither<br/>
/// what may listen there, nor how to start a service, which may be running.</summary>
public class A_pool_whose_process_looks_for_its_DbPool_service_where_a_listener_never_answers : UniversalTestBase
{
   ///<summary>A loopback address the services of the other specifications don't listen on: see<br/>
   /// <see cref="A_pool_whose_process_finds_no_DbPool_service"/>.</summary>
   static readonly IPAddress AnAddressNoServiceOfTheSpecificationsListensOn = IPAddress.Parse("127.0.0.2");

   readonly TheSqlInstance _instance = TheSqlInstance.OfTheEngineTheSpecificationRunsOn();
   readonly TcpListener _listenerThatNeverAccepts = TcpListener.StartNew(new IPEndPoint(AnAddressNoServiceOfTheSpecificationsListensOn, 0));
   IDbPool? _pool;
   DbPoolServiceNotFoundException _notFound = null!;

   string WhereThePoolLooks => $"{AnAddressNoServiceOfTheSpecificationsListensOn}:{((IPEndPoint)_listenerThatNeverAccepts.LocalEndpoint).Port}";

   protected override async Task InitializeAsyncInternal()
   {
      TheProjectsDbPoolServiceSetting.PointThePoolsAt(WhereThePoolLooks);
      var pool = _pool = _instance.NewPool(TimeSpan.FromMinutes(2));
      _notFound = (await InvokingAsync(() => pool.GetDatabase("reserved where a listener never answers").OpenConnectionAsync()).Must().ThrowAsync<DbPoolServiceNotFoundException>()).Which;
   }

   protected override Task DisposeAsyncInternal()
   {
      _pool?.Dispose();
      TheProjectsDbPoolServiceSetting.PutBack();
      _listenerThatNeverAccepts.Dispose();
      return Task.CompletedTask;
   }

   [PCT] public void it_is_told_only_that_its_connection_was_made_and_its_request_sent_and_that_no_answer_came_within_45_seconds() =>
      _notFound.Message.Must().Be($"No DbPool service answered: the connection to {WhereThePoolLooks}, which the project's setting CompzeDbPoolService names, was made and the request sent, but no answer came within 45 seconds.");
}
