using Compze.DbPool.Service.InternalSpecifications.Network;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;

namespace Compze.DbPool.Service.InternalSpecifications.Lending;

///<summary>A pool whose process has found the service, through a proxy that then loses the answer to every other request: the service did what<br/>
/// was asked, the pool got no answer, and made the request again, as it does after a failed exchange. The service may create one database<br/>
/// only, so a reservation made again that reserved another database would wait for one, and be refused.</summary>
///<remarks>The connection whose answer to the pool's opening was lost stays open at the service until the pool has been opened again over<br/>
/// another, which holds it open from then on, and has reserved: then the proxy ends it. The service takes nothing back for it, so another<br/>
/// pool that reserves meanwhile is refused the only database, which the pool still holds.</remarks>
public abstract class A_pool_whose_answers_from_the_service_are_lost : DbPoolServiceSpecification
{
   //todo:compze: Compze.xUnitMatrix discovers a matrix theory, as [PCT] is, only in the class that declares it, so one declared in this
   //   abstract class would run nowhere, as these three did until 2026-12-11: each class derived from it declares them. Once a matrix theory
   //   declared in an abstract class runs in each class derived from it, as xUnit's [Fact] does, declare them once, here.
   AProxyInFrontOfTheService _proxy = null!;
   string _returnedBeforehand = "";

   protected string Reserved { get; private set; } = "";

   protected int AnswersLost { get; private set; }

   string _whyAnotherPoolWasRefused = "";

   protected override int MaximumNumberOfDatabases => 1;

   protected override TimeSpan HowLongAPoolWaits => TimeSpan.FromSeconds(5);

   protected abstract Task<string> ReserveAsync(IDbPool pool, string reservationName);

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _proxy = new AProxyInFrontOfTheService(ServiceAddress);
      PointThePoolsAt(_proxy.Address);
      var findingTheService = NewPool();
      _returnedBeforehand = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(findingTheService, "reserved as the process finds the service"));
      findingTheService.Dispose();
      _proxy.LosesEveryOtherAnswer();
      Reserved = Instance.DatabaseNamed(await ReserveAsync(NewPool(), "reserved while every other answer is lost"));
      _proxy.StopsLosingAnswers();
      _proxy.EndsTheConnectionsWhoseAnswersItLost();
      _whyAnotherPoolWasRefused = await WhyAnotherPoolIsRefusedADatabaseAsync();
      _proxy.LosesEveryOtherAnswer();
      await ReturnThePoolsAsync();
      AnswersLost = _proxy.AnswersLost;
   }

   ///<summary>Why another pool's reservation is refused, which waits for a database for as long as a pool waits: the message of what it threw.</summary>
   async Task<string> WhyAnotherPoolIsRefusedADatabaseAsync()
   {
      using var another = Instance.NewPool(TimeSpan.FromMinutes(2));
      try
      {
         await ConnectionStringOfTheDatabaseLentAsync(another, "reserved by another pool while the pool holds the only database");
         return "It was given a database.";
      }
#pragma warning disable CA1031 // What the reservation threw is what the specification asserts on.
      catch(Exception refused)
#pragma warning restore CA1031
      {
         return refused.Message;
      }
   }

   protected override async Task DisposeAsyncInternal()
   {
      await ReturnThePoolsAsync();
      await _proxy.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   public class reserving_synchronously : A_pool_whose_answers_from_the_service_are_lost
   {
      protected override Task<string> ReserveAsync(IDbPool pool, string reservationName) => Task.Run(() => ConnectionStringOfTheDatabaseLent(pool, reservationName));

      [PCT] public void the_pool_is_given_the_only_database() => Reserved.Must().Be(_returnedBeforehand);

      [PCT] public void the_answers_to_its_opening_to_its_reservation_and_to_its_return_were_each_lost_once() => AnswersLost.Must().Be(3);

      [PCT] public void once_the_connection_whose_answer_to_its_opening_was_lost_ended_another_pool_is_refused_the_only_database_which_it_still_holds() =>
         _whyAnotherPoolWasRefused.Must().Contain("1 database was reserved out of a maximum of 1");
   }

   public class reserving_asynchronously : A_pool_whose_answers_from_the_service_are_lost
   {
      protected override Task<string> ReserveAsync(IDbPool pool, string reservationName) => ConnectionStringOfTheDatabaseLentAsync(pool, reservationName);

      [PCT] public void the_pool_is_given_the_only_database() => Reserved.Must().Be(_returnedBeforehand);

      [PCT] public void the_answers_to_its_opening_to_its_reservation_and_to_its_return_were_each_lost_once() => AnswersLost.Must().Be(3);

      [PCT] public void once_the_connection_whose_answer_to_its_opening_was_lost_ended_another_pool_is_refused_the_only_database_which_it_still_holds() =>
         _whyAnotherPoolWasRefused.Must().Contain("1 database was reserved out of a maximum of 1");
   }
}
