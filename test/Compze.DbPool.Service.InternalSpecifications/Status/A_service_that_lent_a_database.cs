using System.Text.RegularExpressions;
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

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _status = await CommandOfTheServicesProgram.RunAsync(PoolName, "status", "--service", ServiceAddress.ToString());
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
