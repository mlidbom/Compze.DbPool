using Compze.DbPool.Service._private.Status;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private;

///<summary>The DbPool service's program: <c>compze-dbpool-service run</c> runs the service in the foreground, as its configuration file says,<br/>
/// until it is told to stop (<see cref="RunCommand"/>), <c>status</c> shows what a running service is doing (<see cref="StatusCommand"/>),<br/>
/// <c>install-windows-service</c> registers it as a Windows service<br/>
/// (<see cref="AsAWindowsService"/>), and <c>install-logon-task</c> as a scheduled task that starts when its user logs on<br/>
/// (<see cref="AsALogonTask"/>).</summary>
static class Program
{
   const string Usage = """
                        The DbPool service. Its commands:


                        """ + RunCommand.Usage + """


                        """ + StatusCommand.Usage + """


                          install-windows-service [--configuration <file>]
                              Registers the service as a Windows service that starts with Windows, reading that configuration file
                              each time it starts, and starts it. Run it in an elevated prompt, with the configuration filled in.
                              What it logs goes to service.log beside the configuration file.

                          uninstall-windows-service
                              Stops the Windows service and removes its registration. Its configuration file stays.

                          install-logon-task [--configuration <file>]
                              Registers the service as a scheduled task named Compze.DbPool.Service that starts when you log on, as
                              you, with no window, reading that configuration file each time it starts, and starts it. Takes no
                              elevated prompt. What it logs goes to service.log beside the configuration file. Ending the task, as
                              Stop-ScheduledTask Compze.DbPool.Service does, stops the service.

                          uninstall-logon-task
                              Ends the scheduled task, which stops the service, and removes it. Its configuration file stays.
                        """;

   static readonly FileInfo DefaultConfigurationFile = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Compze.DbPool.Service", "configuration.json"));

   const string ConfigurationToFillIn = """
                                        {
                                          // The IP address of this machine that the machines whose tests use the service can connect to.
                                          "ListenOn": "127.0.0.1",
                                          // The port the service listens at: a test process is configured with this machine's name and this port, as
                                          // <CompzeDbPoolService><machine>:<port></CompzeDbPoolService> in its project, or finds the service on its own machine at 7531 without it.
                                          "Port": 7531,
                                          // The port of the service's web page, which shows what it is doing, as `compze-dbpool-service status` does: open
                                          // http://<ListenOn>:<WebPagePort>/ in a browser. Remove it for no page.
                                          "WebPagePort": 7532,
                                          // The master connection string of each SQL instance the service owns, a login that may create and drop databases.
                                          // Remove an engine to own no instance of it. The tests connect with these too, so use a host name they can reach.
                                          "PostgreSql": "Host=localhost;Database=postgres;Username=postgres;Password=Development!1;",
                                          "MySql": "Server=localhost;Database=mysql;Uid=root;Pwd=Development!1;",
                                          "MicrosoftSql": "Data Source=localhost;Initial Catalog=master;User Id=sa;Password=Development!1;TrustServerCertificate=True;"
                                        }
                                        """;

   public static Task<int> Main(string[] args) => RunAsync(args, DbPoolServiceBuiltInSettings.Default);

   ///<summary>Runs the command <paramref name="args"/> name, as <see cref="Main"/> does, with <paramref name="builtInSettings"/>: the<br/>
   /// <see cref="DbPoolServiceBuiltInSettings.Default"/>, but for a service the specifications run as a child process, through a program of their<br/>
   /// own, so that it runs beside the service that owns the SQL instances, under a pool name of its own. No configuration file or command line<br/>
   /// holds them.</summary>
   internal static async Task<int> RunAsync(string[] args, DbPoolServiceBuiltInSettings builtInSettings)
   {
      switch(args)
      {
         case ["run", .. var options] when RunCommand.Parse(options, DefaultConfigurationFile) is {} run:
            return await run.RunAsync(ConfigurationToFillIn, builtInSettings).caf();
         case ["status", .. var options] when StatusCommand.Parse(options) is {} status:
            return await status.RunAsync().caf();
         case ["install-windows-service"]:
            return await AsAWindowsService.InstallAsync(DefaultConfigurationFile).caf();
         case ["install-windows-service", "--configuration", var configurationFile]:
            return await AsAWindowsService.InstallAsync(new FileInfo(configurationFile)).caf();
         case ["uninstall-windows-service"]:
            return await AsAWindowsService.UninstallAsync().caf();
         case ["windows-service", "--configuration", var configurationFile]:
            return await AsAWindowsService.RunAsync(new FileInfo(configurationFile)).caf();
         case ["install-logon-task"]:
            return await AsALogonTask.InstallAsync(DefaultConfigurationFile).caf();
         case ["install-logon-task", "--configuration", var configurationFile]:
            return await AsALogonTask.InstallAsync(new FileInfo(configurationFile)).caf();
         case ["uninstall-logon-task"]:
            return await AsALogonTask.UninstallAsync().caf();
         case ["logon-task", "--configuration", var configurationFile]:
            return await AsALogonTask.RunAsync(new FileInfo(configurationFile), ConfigurationToFillIn, builtInSettings).caf();
         default:
            await Console.Error.WriteLineAsync(Usage).caf();
            return 1;
      }
   }
}
