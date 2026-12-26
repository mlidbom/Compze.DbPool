using Compze.DbPool.Service._private.Instances;
using Compze.DbPool.Service.InternalSpecifications.Network;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Xunit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Returns;

///<summary>A pool declared a table, its borrower created another, and the pool is returned: the service refuses the return, naming the change.<br/>
/// The pool's client gets no answer, as the connection the return came over ends, and makes the return again: it gets the same answer.</summary>
public abstract class A_return_made_again_of_a_database_whose_tables_its_borrower_changed : DbPoolServiceSpecification
{
   const string ReservationName = "changed by its borrower";
   const string DeclaredTable = "declared_by_the_pool", TableOfTheBorrower = "created_by_the_borrower";

   ///<summary>The return made again comes while the service still checks the tables for the first, which the specification has it do until the<br/>
   /// return made again waits too, or is answered. On PostgreSQL alone, where it can: see<br/>
   /// <see cref="TheSqlInstance.OpenTransactionHoldingUpEveryReadingOfTheCatalogAsync"/>.</summary>
   public class while_the_service_checks_the_tables_for_the_first : A_return_made_again_of_a_database_whose_tables_its_borrower_changed
   {
      PoolTakenStepByStep _pool = null!;
      Task _madeAgain = null!;

      protected override async Task InitializeAsyncInternal()
      {
         Assert.SkipUnless(Instance.Layer == SqlLayer.PgSql, "Only PostgreSQL's catalog can be locked, to keep the service checking the tables.");
         await base.InitializeAsyncInternal();
         _pool = new PoolTakenStepByStep(Instance.Served().Engine, returnsNoSessionHoldingLocks: true);
         var database = Instance.ConnectionStringTo(await _pool.ReserveAsync(ReservationName, TheSqlInstance.StatementCreating(DeclaredTable)));
         await Instance.CreateTableAsync(database, TableOfTheBorrower);

         await using var holdingUpTheCheck = await Instance.OpenTransactionHoldingUpEveryReadingOfTheCatalogAsync(database);
         using var answerLost = new CancellationTokenSource();
         var first = _pool.ReturnAsync(answerLost.Token);
         await SnapshotOnceTheInstanceAsync(it => it.Databases.Single().State == PoolDatabaseState.BeingChecked);
         await answerLost.CancelAsync();
         await InvokingAsync(() => first).Must().ThrowAsync<OperationCanceledException>();

         _madeAgain = _pool.ReturnAsync();
         await SnapshotOnceTheInstanceAsync(it => _madeAgain.IsCompleted || it.RequestsWaiting == 2);
      }

      protected override async Task DisposeAsyncInternal()
      {
         if(_madeAgain is {} madeAgain) await madeAgain.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
         if(_pool is {} pool) await pool.DisposeAsync();
         await base.DisposeAsyncInternal();
      }

      [PCT] public async Task is_refused_naming_the_table_the_borrower_created() =>
         (await InvokingAsync(() => _madeAgain).Must().ThrowAsync<Exception>()).Which.Message.Must().Contain(TableOfTheBorrower);
   }

   ///<summary>A proxy between the pool and the service takes the service's answer to the first return, and loses it.</summary>
   public class once_the_service_refused_the_first : A_return_made_again_of_a_database_whose_tables_its_borrower_changed
   {
      AProxyInFrontOfTheService _proxy = null!;
      string _whyRefused = "";

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _proxy = new AProxyInFrontOfTheService(ServiceAddress);
         PointThePoolsAt(_proxy.Address);
         var pool = NewPool();
         pool.DeclareSchema(ReservationName, [TheSqlInstance.StatementCreating(DeclaredTable)]);
         await Instance.CreateTableAsync(await ConnectionStringOfTheDatabaseLentAsync(pool, ReservationName), TableOfTheBorrower);
         _proxy.LosesEveryOtherAnswer();
         _whyRefused = Invoking(pool.Dispose).Must().Throw<Exception>().Which.Message;
      }

      protected override async Task DisposeAsyncInternal()
      {
         await ReturnThePoolsAsync();
         await _proxy.DisposeAsync();
         await base.DisposeAsyncInternal();
      }

      [PCT] public void is_refused_naming_the_table_the_borrower_created() => _whyRefused.Must().Contain(TableOfTheBorrower);
      [PCT] public void the_answer_to_the_first_was_lost() => _proxy.AnswersLost.Must().Be(1);
   }
}
