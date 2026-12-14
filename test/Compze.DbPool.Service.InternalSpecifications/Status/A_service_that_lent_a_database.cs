using System.Data.Common;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Status;

///<summary>A service that lent a database to a pool of this process, under the reservation name <see cref="Reservation"/>: what its<br/>
/// <c>status</c> command and its web pages show of who holds the database, to a person or an aigent on any machine of the network.</summary>
public partial class A_service_that_lent_a_database : DbPoolServiceSpecification
{
   const string Reservation = "held while the status is shown";
   string _lent = "";

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _lent = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(NewPool(), Reservation));
   }

   ///<summary>The process holding the database, as the pool's client tells the service: this one.</summary>
   static ClientProcess Holder => ClientProcess.Current;

   [GeneratedRegex(@"\b\d\d:\d\d:\d\d\b")]
   private static partial Regex ATime();

   public class whose_status_command_is_run : A_service_that_lent_a_database
   {
      CommandOfTheServicesProgram _status = null!;
      ServerCommitDurability _howTheInstanceCommits = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _status = await CommandOfTheServicesProgram.RunAsync(PoolName, "status", "--service", ServiceAddress.ToString());
         _howTheInstanceCommits = await Instance.Served().CommitDurabilityAsync(CancellationToken.None);
      }

      string LineOfTheDatabaseLent => _status.LinesPrinted.Single(it => it.Contains(_lent, StringComparison.Ordinal));

      [PCT] public void it_exits_with_0_writing_no_error() => new { _status.ExitCode, _status.StandardError }.Must().Be(new { ExitCode = 0, StandardError = "" });

      [PCT] public void the_line_of_the_database_names_its_reservation_the_holding_process_its_id_and_machine_and_since_when() =>
         LineOfTheDatabaseLent.Must()
                              .Contain($" {Reservation} ")
                              .Contain($" {Holder.Name} ")
                              .Contain($" {Holder.Id} ")
                              .Contain($" {Holder.MachineName} ")
                              .Satisfy(it => ATime().IsMatch(it));

      [PCT] public void the_line_of_the_database_says_that_its_pool_asked_for_the_fastest_and_what_that_is_there() =>
         LineOfTheDatabaseLent.Must().Contain($" Fastest: {_howTheInstanceCommits.GivenTo(CommitDurability.Fastest)} ");

      [PCT] public void a_line_of_the_instance_says_how_its_commits_wait_for_the_disk() =>
         _status.LinesPrinted.Must().Satisfy(lines => lines.Any(it => it.Contains(Instance.Served().Description, StringComparison.Ordinal)
                                                                    && it.Contains(_howTheInstanceCommits.Briefly, StringComparison.Ordinal)));

      [PCT] public void a_note_tells_the_settings_of_the_instance_that_decide_it() =>
         _status.LinesPrinted.Must().Satisfy(lines => lines.Any(it => it.Contains($"{Instance.Served().Description} {_howTheInstanceCommits}", StringComparison.Ordinal)));
   }

   ///<summary><c>status --json</c>: the service's snapshot as JSON, which a program reads by the names of the snapshot's properties.</summary>
   public class whose_status_command_is_run_with_json : A_service_that_lent_a_database
   {
      CommandOfTheServicesProgram _status = null!;
      JsonNode _snapshot = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _status = await CommandOfTheServicesProgram.RunAsync(PoolName, "status", "--service", ServiceAddress.ToString(), "--json");
         _snapshot = JsonNode.Parse(_status.StandardOutput) ?? throw new InvalidOperationException($"The status command printed no JSON object: {_status.StandardOutput}");
      }

      JsonNode TheInstance => _snapshot["Instances"]!.AsArray().Single()!;

      JsonNode TheReservationOfTheDatabaseLent => TheInstance["Databases"]!.AsArray().Single(it => (string)it!["Name"]! == _lent)!["Reservation"]!;

      [PCT] public void it_exits_with_0_writing_no_error() => new { _status.ExitCode, _status.StandardError }.Must().Be(new { ExitCode = 0, StandardError = "" });

      [PCT] public void the_instance_names_its_engine_and_the_address_the_service_reaches_it_at() =>
         new { Engine = (string)TheInstance["Engine"]!, Address = (string)TheInstance["Address"]! }
            .Must().Be(new { Engine = Instance.Served().Engine.ToString(), Instance.Served().Address });

      [PCT] public async Task the_instance_tells_how_its_commits_wait_for_the_disk_as_its_server_is_set_up() =>
         Enum.Parse<CommitDurability>((string)TheInstance["ServerCommitDurability"]!["AsTheServerIs"]!).Must().Be(await Instance.CommitDurabilityAsTheServerIsAsync());

      [PCT] public void the_reservation_of_the_database_lent_names_its_name_and_the_holding_process_its_id_and_machine() =>
         new
         {
            Name = (string)TheReservationOfTheDatabaseLent["Name"]!,
            Holder = new
            {
               Name = (string)TheReservationOfTheDatabaseLent["Holder"]!["Name"]!,
               Id = (int)TheReservationOfTheDatabaseLent["Holder"]!["Id"]!,
               MachineName = (string)TheReservationOfTheDatabaseLent["Holder"]!["MachineName"]!
            }
         }.Must().Be(new { Name = Reservation, Holder = new { Holder.Name, Holder.Id, Holder.MachineName } });

      [PCT] public void it_holds_neither_the_master_connection_string_of_the_instance_nor_its_password() =>
         _status.StandardOutput.Must()
                .NotContain(Instance.MasterConnectionString)
                .Satisfy(it => PasswordOf(Instance.MasterConnectionString) is not {} password || !it.Contains(password, StringComparison.Ordinal));

      ///<summary>The password <paramref name="connectionString"/> logs in with, under the key any of the three drivers gives it, or null for a<br/>
      /// login with none, such as SQL Server's Windows authentication.</summary>
      static string? PasswordOf(string connectionString) =>
         new DbConnectionStringBuilder { ConnectionString = connectionString } is var builder
         && (builder.TryGetValue("Password", out var password) || builder.TryGetValue("Pwd", out password))
            ? (string)password
            : null;
   }

   ///<summary>The service's web pages, which a browser opens at their overview, and moves between by the links of the link bar on top of each.</summary>
   public partial class whose_web_pages_are_opened : A_service_that_lent_a_database
   {
      static readonly HttpClient Browser = new();

      protected override int? WebPagePort => 0;

      string _overview = "";
      string _pageOfTheDatabasesLent = "";
      string _pageOfThePoolsOpen = "";

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _overview = await OpenAsync(WebPage);
         _pageOfTheDatabasesLent = await OpenAsync(new Uri(WebPage, LinkOfTheLinkBar(_overview, "Databases lent")));
         _pageOfThePoolsOpen = await OpenAsync(new Uri(WebPage, LinkOfTheLinkBar(_overview, "Pools open")));
      }

      static Task<string> OpenAsync(Uri page) => Browser.GetStringAsync(page, TestContext.Current.CancellationToken);

      ///<summary>The links of the link bar on top of <paramref name="page"/>.</summary>
      static IReadOnlyList<Match> LinkBarOf(string page) => ALink().Matches(page.Split("</nav>")[0]);

      ///<summary>Where the link of the link bar on <paramref name="page"/> that says <paramref name="text"/> leads.</summary>
      static string LinkOfTheLinkBar(string page, string text) =>
         LinkBarOf(page).Single(it => it.Groups["text"].Value == text).Groups["address"].Value;

      [GeneratedRegex("""<a href="(?<address>[^"]*)"[^>]*>(?<text>[^<]*)</a>""")]
      private static partial Regex ALink();

      IReadOnlyList<string> EachPage => [_overview, _pageOfTheDatabasesLent, _pageOfThePoolsOpen];

      static string RowNaming(string value, string page) => page.Split("<tr").Single(it => it.Contains($">{value}<", StringComparison.Ordinal));

      [PCT] public void each_page_asks_the_browser_to_load_it_again_every_2_seconds_and_runs_no_script() =>
         EachPage.Must().Satisfy(pages => pages.All(it => it.Contains("""<meta http-equiv="refresh" content="2" """, StringComparison.Ordinal)
                                                       && !it.Contains("<script", StringComparison.Ordinal)));

      [PCT] public void each_page_has_a_link_bar_to_the_overview_the_databases_lent_and_the_pools_open() =>
         EachPage.Select(page => LinkBarOf(page).Select(it => it.Groups["text"].Value).ToList())
                 .Must().Satisfy(linkBars => linkBars.All(it => it.SequenceEqual(["Overview", "Databases lent", "Pools open"])));

      [PCT] public void the_overview_links_the_instances_count_of_the_databases_lent_1_to_their_page() =>
         _overview.Must().Contain($"""<a href="{LinkOfTheLinkBar(_overview, "Databases lent")}">1</a>""");

      [PCT] public void the_overview_lists_no_database() => _overview.Must().NotContain($">{_lent}<");

      [PCT] public void the_row_of_the_database_on_the_page_of_the_databases_lent_names_its_reservation_the_holding_process_its_id_and_machine_and_since_when() =>
         RowNaming(_lent, _pageOfTheDatabasesLent).Must()
                                                  .Contain($">{Reservation}<")
                                                  .Contain($">{Holder.Name}<")
                                                  .Contain($">{Holder.Id}<")
                                                  .Contain($">{Holder.MachineName}<")
                                                  .Satisfy(it => ATime().IsMatch(it));

      [PCT] public void the_page_of_the_pools_open_has_a_row_of_the_pool_naming_this_process_its_id_and_machine() =>
         RowNaming(Holder.Name, _pageOfThePoolsOpen).Must()
                                                    .Contain($">{Holder.Id}<")
                                                    .Contain($">{Holder.MachineName}<");
   }
}
