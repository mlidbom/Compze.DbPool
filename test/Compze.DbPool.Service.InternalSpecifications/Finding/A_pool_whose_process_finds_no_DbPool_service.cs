using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Compze.DbPool.ServiceClient;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Threading;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Finding;

///<summary>A pool whose process looks for its DbPool service, for the first time, where none runs: it is told within a few seconds, with<br/>
/// <see cref="DbPoolServiceNotFoundException"/>, whatever a reservation would wait for a database, and the message says what it found.</summary>
public abstract class A_pool_whose_process_finds_no_DbPool_service : UniversalTestBase
{
   //todo:compze: Compze.xUnitMatrix discovers a matrix theory, as [PCT] is, only in the class that declares it, so one declared in this
   //   abstract class would run nowhere, as the_message_says_how_to_start_a_service did until 2026-12-11: each class derived from it
   //   declares it. Once a matrix theory declared in an abstract class runs in each class derived from it, as xUnit's [Fact] does, declare
   //   it once, here.
   ///<summary>How long the first search for the service may take.</summary>
   static readonly TimeSpan PatienceWhileFindingTheService = TimeSpan.FromSeconds(5);

   readonly TheSqlInstance _instance = TheSqlInstance.OfTheEngineTheSpecificationRunsOn();
   IDbPool? _pool;

   protected DbPoolServiceNotFoundException NotFound { get; private set; } = null!;

   protected TimeSpan HowLongItTook { get; private set; }

   ///<summary>What the project's setting <c>CompzeDbPoolService</c> names: where the pool's process looks for the service.</summary>
   protected abstract string WhereThePoolLooks { get; }

   ///<summary>A loopback address the services of the other specifications don't listen on. The process keeps its connection to each address<br/>
   /// it looked for a service at, and a connection that found a service once waits for it as for one that restarts: at 127.0.0.1, a port<br/>
   /// an earlier specification's service had would find that connection.</summary>
   static readonly IPAddress AnAddressNoServiceOfTheSpecificationsListensOn = IPAddress.Parse("127.0.0.2");

   protected override async Task InitializeAsyncInternal()
   {
      TheProjectsDbPoolServiceSetting.PointThePoolsAt(WhereThePoolLooks);
      var pool = _pool = _instance.NewPool(TimeSpan.FromMinutes(2));
      var stopwatch = Stopwatch.StartNew();
      NotFound = (await InvokingAsync(() => pool.DatabaseFor("reserved where no service runs").OpenConnectionAsync()).Must().ThrowAsync<DbPoolServiceNotFoundException>()).Which;
      HowLongItTook = stopwatch.Elapsed;
   }

   protected override Task DisposeAsyncInternal()
   {
      _pool?.Dispose();
      TheProjectsDbPoolServiceSetting.PutBack();
      return Task.CompletedTask;
   }

   static int APortWhereNothingListens()
   {
      using var listener = new TcpListener(AnAddressNoServiceOfTheSpecificationsListensOn, 0);
      listener.Start();
      return ((IPEndPoint)listener.LocalEndpoint).Port;
   }

   public class at_a_port_where_nothing_listens : A_pool_whose_process_finds_no_DbPool_service
   {
      readonly int _portWhereNothingListens = APortWhereNothingListens();

      protected override string WhereThePoolLooks => $"{AnAddressNoServiceOfTheSpecificationsListensOn}:{_portWhereNothingListens}";

      [PCT] public void the_message_says_how_to_start_a_service() => NotFound.Message.Must().Contain("compze-dbpool-service run");
      [PCT] public void it_is_told_that_nothing_listens_there() => NotFound.Message.Must().Contain($"nothing listens at {WhereThePoolLooks}");
      [PCT] public void it_is_told_before_the_search_would_end() => HowLongItTook.Must().BeLessThan(PatienceWhileFindingTheService);
   }

   public class at_a_machine_whose_name_doesnt_resolve : A_pool_whose_process_finds_no_DbPool_service
   {
      ///<summary>The top-level domain <c>.invalid</c> is reserved never to resolve (RFC 2606).</summary>
      protected override string WhereThePoolLooks => "no-dbpool-service-here.invalid:7531";

      [PCT] public void the_message_says_how_to_start_a_service() => NotFound.Message.Must().Contain("compze-dbpool-service run");
      [PCT] public void it_is_told_that_the_name_doesnt_resolve() => NotFound.Message.Must().Contain($"the machine at {WhereThePoolLooks}, which the project's setting CompzeDbPoolService names, doesn't resolve");
      [PCT] public void it_is_told_before_the_search_would_end() => HowLongItTook.Must().BeLessThan(PatienceWhileFindingTheService);
   }

   public class while_the_lookup_of_its_machine_name_is_still_pending : A_pool_whose_process_finds_no_DbPool_service
   {
      const string Host = "pending-dbpool-lookup.invalid";
      protected override string WhereThePoolLooks => $"{Host}:7531";

      ///<summary>The DNS duration measurement runs on the lookup thread before it delivers the result. Hold just this lookup there until<br/>
      /// the pool has reported the timeout, independently of how quickly this machine's resolver answers.</summary>
      protected override async Task InitializeAsyncInternal()
      {
         var lookup = IAwaitableMonitor.New(waitTimeout: WaitTimeout.Infinite);
         var released = false;
         using var listener = new MeterListener();
         listener.InstrumentPublished = (instrument, listening) =>
         {
            if(instrument.Meter.Name == "System.Net.NameResolution" && instrument.Name == "dns.lookup.duration") listening.EnableMeasurementEvents(instrument);
         };
         listener.SetMeasurementEventCallback<double>((_, _, tags, _) =>
         {
            foreach(var tag in tags)
               if(tag.Key == "dns.question.name" && Equals(tag.Value, Host)) lookup.TryAwait(() => released);
         });
         listener.Start();
         try { await base.InitializeAsyncInternal(); }
         finally { lookup.Update(() => released = true); }
      }

      [PCT] public void the_message_says_how_to_start_a_service() => NotFound.Message.Must().Contain("compze-dbpool-service run");
      [PCT] public void it_is_told_which_name_timed_out_and_after_how_long() =>
         NotFound.Message.Must().Satisfy(it => Regex.IsMatch(it, $@"Timed out resolving '{Regex.Escape(Host)}' after \d+(?:\D\d+)? seconds\."));
   }

   ///<summary>Such as an HTTP server, or a DbPool service older than this client, which speaks another protocol.</summary>
   public class at_a_listener_that_speaks_another_protocol : A_pool_whose_process_finds_no_DbPool_service
   {
      AListenerThatSpeaksAnotherProtocol? _listener;

      protected override string WhereThePoolLooks => $"{AnAddressNoServiceOfTheSpecificationsListensOn}:{(_listener ?? throw new InvalidOperationException("The listener hasn't started.")).Port}";

      protected override async Task InitializeAsyncInternal()
      {
         _listener = new AListenerThatSpeaksAnotherProtocol(AnAddressNoServiceOfTheSpecificationsListensOn);
         await base.InitializeAsyncInternal();
      }

      protected override async Task DisposeAsyncInternal()
      {
         await base.DisposeAsyncInternal();
         if(_listener != null) await _listener.DisposeAsync();
      }

      [PCT] public void the_message_says_how_to_start_a_service() => NotFound.Message.Must().Contain("compze-dbpool-service run");
      [PCT] public void it_is_told_that_what_answers_there_is_no_DbPool_service() =>
         NotFound.Message.Must().Contain($"what answers at {WhereThePoolLooks}, which the project's setting CompzeDbPoolService names, answered as no DbPool service of this version");
      [PCT] public void it_is_told_before_the_search_would_end() => HowLongItTook.Must().BeLessThan(PatienceWhileFindingTheService);
   }

   ///<summary>Answers each connection as an HTTP server does a request it can't read: with a 400, whose first bytes no DbPool message starts with.</summary>
   sealed class AListenerThatSpeaksAnotherProtocol : IAsyncDisposable
   {
      readonly TcpListener _listener;
      readonly CancellationTokenSource _stopping = new();
      readonly Task _answering;

      internal AListenerThatSpeaksAnotherProtocol(IPAddress listenOn)
      {
         _listener = new TcpListener(listenOn, 0);
         _listener.Start();
         _answering = Task.Run(AnswerUntilStoppedAsync);
      }

      internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

      async Task AnswerUntilStoppedAsync()
      {
         try
         {
            while(true)
            {
               using var connection = await _listener.AcceptSocketAsync(_stopping.Token);
               await connection.SendAsync("HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), _stopping.Token);
            }
         }
         catch(OperationCanceledException) when(_stopping.IsCancellationRequested) {}
      }

      public async ValueTask DisposeAsync()
      {
         await _stopping.CancelAsync();
         await _answering;
         _listener.Dispose();
         _stopping.Dispose();
      }
   }
}
