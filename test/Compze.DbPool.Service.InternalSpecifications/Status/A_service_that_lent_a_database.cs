using System.Text.RegularExpressions;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;

namespace Compze.DbPool.Service.InternalSpecifications.Status;

///<summary>A service that lent a database to a pool of this process, under the reservation name <see cref="Reservation"/>: what it shows of<br/>
/// who holds the database, as a person or an aigent on any machine of the network asks it.</summary>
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
}
