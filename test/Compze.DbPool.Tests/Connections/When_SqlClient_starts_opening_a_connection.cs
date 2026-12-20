using System.Diagnostics;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Microsoft.Data.SqlClient.Diagnostics;
using Xunit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Tests.Connections;

public class When_SqlClient_starts_opening_a_connection : DbPoolTestBase
{
   ///<summary>The first open reserves the database and loads SqlClient. Its diagnostics see every open in the process,<br/>
   /// so <see cref="AsyncLocal{T}"/> limits cancellation to the second open here.</summary>
   [PCT] public async Task cancellation_reaches_the_caller_with_its_token()
   {
      Assert.SkipUnless(TestEnv.SqlLayer == SqlLayer.MsSql, "Only SqlClient raises this event.");

      const string reservation = "cancelled at SqlClient's open event";
      await NameOfTheDatabaseForAsync(reservation, Pool);
      var database = Pool.DatabaseFor(reservation);
      using var caller = new CancellationTokenSource();
      var thisOpen = new AsyncLocal<CancellationTokenSource?> { Value = caller };
      var observer = new Observer<KeyValuePair<string, object?>>(CancelOnOpen);
      var subscriptions = SqlClientDiagnostics().Select(it => it.Subscribe(observer)).ToArray();
      try
      {
         var opening = database.OpenConnectionAsync(caller.Token);
         (await InvokingAsync(() => opening).Must().ThrowAsync<OperationCanceledException>()).Which.CancellationToken.Must().Be(caller.Token);
      }
      finally
      {
         foreach(var subscription in subscriptions) subscription.Dispose();
      }

      void CancelOnOpen(KeyValuePair<string, object?> notification)
      {
         if(notification.Value is SqlClientConnectionOpenBefore) thisOpen.Value?.Cancel();
      }
   }

   static IEnumerable<DiagnosticListener> SqlClientDiagnostics()
   {
      var listeners = new List<DiagnosticListener>();
      DiagnosticListener.AllListeners.Subscribe(new Observer<DiagnosticListener>(listeners.Add)).Dispose();
      return listeners.Where(it => it.Name == "SqlClientDiagnosticListener");
   }

   sealed class Observer<T>(Action<T> onNext) : IObserver<T>
   {
      readonly Action<T> _onNext = onNext;
      public void OnNext(T value) => _onNext(value);
      public void OnError(Exception error) => throw new InvalidOperationException("SqlClient diagnostics failed.", error);
      public void OnCompleted() {}
   }
}
