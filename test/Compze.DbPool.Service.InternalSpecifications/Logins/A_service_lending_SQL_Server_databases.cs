using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Logins;

///<summary>The login a pool's connections to a SQL Server database log in as: the master connection string's, unless the service's configuration<br/>
/// has a pool whose process runs on Windows on the service's machine log in as its Windows account<br/>
/// (<see cref="DbPoolServiceConfiguration.MicrosoftSqlWindowsAuthenticationOnThisMachine"/>). Where the master connection string's login is<br/>
/// a Windows account's, every pool of this process logs in as that account anyway, and nothing here is seen.</summary>
public class A_service_lending_SQL_Server_databases : DbPoolServiceSpecification
{
   protected string MasterLogin { get; private set; } = "";

   protected override async Task InitializeAsyncInternal()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.MsSql, "Only SQL Server's connections log in as a Windows account.");
      Assert.SkipWhen(Instance.MasterLoginIsAWindowsAccount, "The master connection string logs in as this process's Windows account: so does every pool of this process, however it is lent.");
      await base.InitializeAsyncInternal();
      MasterLogin = await Instance.LoginOfAsync(Instance.MasterConnectionString);
   }

   ///<summary>The login the connections of a new pool of this process log in as.</summary>
   protected async Task<string> LoginOfANewPoolOfThisProcessAsync()
   {
      await using var connection = await NewPool().DatabaseFor("of this process").OpenConnectionAsync();
      return await Instance.LoginOfAsync(connection);
   }

   public class by_default : A_service_lending_SQL_Server_databases
   {
      string _loginOfAPoolOfThisProcess = "";

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _loginOfAPoolOfThisProcess = await LoginOfANewPoolOfThisProcessAsync();
      }

      [PCT] public void a_pool_of_this_process_logs_in_with_the_master_login() => _loginOfAPoolOfThisProcess.Must().Be(MasterLogin);
   }

   public class with_Windows_authentication_on_its_machine : A_service_lending_SQL_Server_databases
   {
      ///<summary>Null where this process can't log in to the server with Windows authentication: see<br/>
      /// <see cref="a_pool_of_this_process_on_Windows_on_the_servers_machine_logs_in_as_its_Windows_account"/>.</summary>
      string? _loginOfAPoolOfThisProcess;

      string _loginOfAPoolOfAProcessOnAnotherMachine = "", _loginOfAPoolOfAProcessNotOnWindows = "", _loginOfAPoolOfAnOlderClient = "";

      protected override bool MicrosoftSqlWindowsAuthenticationOnThisMachine => true;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         if(OperatingSystem.IsWindows() && await Instance.RunsOnThisMachineAsync()) _loginOfAPoolOfThisProcess = await LoginOfANewPoolOfThisProcessAsync();
         _loginOfAPoolOfAProcessOnAnotherMachine = await LoginOfANewPoolReportingItsProcessAsAsync(new ClientProcess(4242, "testhost", "ANOTHER-MACHINE", runsOnWindows: true));
         _loginOfAPoolOfAProcessNotOnWindows = await LoginOfANewPoolReportingItsProcessAsAsync(new ClientProcess(4242, "testhost", Environment.MachineName, runsOnWindows: false));
         _loginOfAPoolOfAnOlderClient = await Instance.LoginOfAsync(await NewPoolOfAnOlderClient().ConnectionStringForAsync("of an older client"));
      }

      async Task<string> LoginOfANewPoolReportingItsProcessAsAsync(ClientProcess process) =>
         await Instance.LoginOfAsync(await NewPoolReportingItsProcessAs(process).ConnectionStringForAsync($"of {process}"));

      [PCT] public void a_pool_of_this_process_on_Windows_on_the_servers_machine_logs_in_as_its_Windows_account()
      {
         Assert.SkipWhen(_loginOfAPoolOfThisProcess is null, "This process runs on another machine than the SQL Server, or not on Windows: Windows authentication between two machines with no domain fails.");
         _loginOfAPoolOfThisProcess.Must().Be(TheSqlInstance.LoginOfTheWindowsAccountOfThisProcess);
      }

      [PCT] public void a_pool_whose_client_says_its_process_runs_on_another_machine_logs_in_with_the_master_login() => _loginOfAPoolOfAProcessOnAnotherMachine.Must().Be(MasterLogin);

      [PCT] public void a_pool_whose_client_says_its_process_runs_on_this_machine_but_not_on_Windows_logs_in_with_the_master_login() => _loginOfAPoolOfAProcessNotOnWindows.Must().Be(MasterLogin);

      [PCT] public void a_pool_of_a_client_through_0_27_0_alpha_which_doesnt_say_where_its_process_runs_logs_in_with_the_master_login() => _loginOfAPoolOfAnOlderClient.Must().Be(MasterLogin);
   }
}
