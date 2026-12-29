using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;
using Compze.DbPool.ServiceClient;
using Compze.DbPool.ServiceClient._private;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Threading;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Finding;

///<summary>A pool whose process looks for its DbPool service, for the first time, while the lookup of the name of the service's machine doesn't end,<br/>
/// as when no DNS server answers. Once the 5 seconds that the search may take have passed, it is told so. The exception isn't a<br/>
/// <see cref="DbPoolServiceNotFoundException"/>, as the service may be running.</summary>
public class A_pool_whose_process_looks_for_its_DbPool_service_while_the_lookup_of_its_machines_name_is_pending : UniversalTestBase
{
   const string Host = "pending-dbpool-lookup.invalid";

   readonly TheSqlInstance _instance = TheSqlInstance.OfTheEngineTheSpecificationRunsOn();
   IDbPool? _pool;
   DbPoolServiceUnreachableException _unreachable = null!;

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
      TheProjectsDbPoolServiceSetting.PointThePoolsAt($"{Host}:7531");
      var pool = _pool = _instance.NewPool(TimeSpan.FromMinutes(2));
      try { _unreachable = (await InvokingAsync(() => pool.GetDatabase("reserved while the lookup is pending").OpenConnectionAsync()).Must().ThrowAsync<DbPoolServiceUnreachableException>()).Which; }
      finally { lookup.Update(() => released = true); }
   }

   protected override Task DisposeAsyncInternal()
   {
      _pool?.Dispose();
      TheProjectsDbPoolServiceSetting.PutBack();
      return Task.CompletedTask;
   }

   [PCT] public void it_is_told_which_lookup_didnt_end_and_after_how_long_and_how_to_start_a_service_if_none_runs() =>
      _unreachable.Message.Must().Satisfy(it => Regex.IsMatch(it, $@"The lookup of the name {Regex.Escape(Host)} didn't end within \d+(?:\D\d+)? seconds\. That doesn't show whether a DbPool service runs there\. ")
                                             && it.Contains("If no DbPool service runs, start one on this machine", StringComparison.Ordinal));
}
