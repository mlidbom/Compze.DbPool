using Compze.DbPool.Service._private.Instances;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;

namespace Compze.DbPool.Service.InternalSpecifications.Ownership;

///<summary>A service stops while an attempt of its to take the lock is under way, at one moment or another: before the attempt has connected, once<br/>
/// it has taken the lock, or once it is done, and the service hasn't taken that in yet.</summary>
public class A_service_stopped_as_it_takes_the_lock : DbPoolServiceSpecification
{
   readonly List<string> _sessionsHoldingTheLock = [];

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      await StopTheServiceAsync();
      for(var milliseconds = 0; milliseconds < 60; milliseconds += 3)
      {
         var instances = new OwnedSqlInstances(ConfigurationOfTheService());
         await Task.Delay(TimeSpan.FromMilliseconds(milliseconds));
         await instances.DisposeAsync();
         if(await Instance.SessionHoldingTheLockOfAsync(PoolName) is {} session) _sessionsHoldingTheLock.Add($"stopped after {milliseconds} ms: {session.Identity}");
      }
   }

   [PCT] public void holds_the_lock_no_more() => _sessionsHoldingTheLock.Must().BeEmpty();
}
