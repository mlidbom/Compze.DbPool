using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Expiry;

///<summary>The service may create one database only, so a pool that reserves after the reservation ended would be given the database that<br/>
/// pool held, were it not retired. The service's drop may wait minutes for a checkpoint of a busy PostgreSQL server, which the<br/>
/// specification waits out.</summary>
public class A_pool_that_holds_its_database_past_its_reservation : DbPoolServiceSpecification
{
   static readonly TimeSpan ReservationLength = TimeSpan.FromSeconds(2);
   const string ReservationName = "held past its reservation";
   string _held = "", _reservedAfterTheEnd = "";
   Exception? _disposal;
   IReadOnlyList<string> _remaining = [];

   protected override int MaximumNumberOfDatabases => 1;

   ///<summary>The pool that holds its database past its reservation.</summary>
   protected virtual IDbPool NewHolder() => NewPool(ReservationLength);

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      var holder = NewHolder();
      _held = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(holder, ReservationName));
      await Task.Delay(ReservationLength + TimeSpan.FromSeconds(2));
      _reservedAfterTheEnd = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved after the other's reservation ended"));
      _disposal = Invoking(holder.Dispose).Must().Throw<Exception>().Which;
      var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(10);
      do
      {
         await Task.Delay(TimeSpan.FromMilliseconds(250));
         _remaining = await Instance.DatabasesNamedStartingWithAsync(_held);
      } while(_remaining.Count != 0 && DateTime.UtcNow < deadline);
   }

   [PCT] public void a_pool_that_reserves_after_the_end_is_given_another_database() => _reservedAfterTheEnd.Must().NotBe(_held);
   [PCT] public void its_disposal_throws_naming_the_reservation() => _disposal.Must().NotBeNull().Actual.Message.Must().Contain(ReservationName);
   [PCT] public void once_it_is_disposed_the_service_drops_the_database() => _remaining.Must().BeEmpty();

   ///<summary>The service set the database up with the table the pool declared, working in it: on PostgreSQL, whose sessions can't switch<br/>
   /// databases, on a session of its own there, which it keeps idle there, here for longer than the specification waits for the drop, and<br/>
   /// which would keep the drop waiting.</summary>
   public class that_declared_a_table : A_pool_that_holds_its_database_past_its_reservation
   {
      protected override TimeSpan HowLongTheServiceKeepsAnIdleSessionInADatabase => TimeSpan.FromHours(1);

      protected override IDbPool NewHolder()
      {
         var holder = base.NewHolder();
         holder.DeclareSchema(ReservationName, [TheSqlInstance.StatementCreating("declared_by_the_holder")]);
         return holder;
      }

      [PCT] public void once_it_is_disposed_the_service_drops_the_database_it_set_up() => _remaining.Must().BeEmpty();
   }
}
