using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Security.Authentication;
using Compze.DbPool._internal.Connections;
using Compze.DbPool.Tests.Infrastructure;
using Compze.Must;
using Compze.xUnitBDD;
using Npgsql;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Connections;

///<summary>How <see cref="DbConnectionBX.OpenReportingCancellationAsSuchAsync"/> distinguishes cancelled opens from failures.</summary>
public class When_a_driver_fails_to_open_a_connection : UniversalTestBase
{
   readonly CancellationTokenSource _caller = new();

   protected override void DisposeInternal() => _caller.Dispose();

   [XF] public async Task a_cancellation_with_the_callers_token_reaches_the_caller_unchanged()
   {
      var cancellation = new OperationCanceledException("Open cancelled", new OperationCanceledException(), _caller.Token);
      (await OpenAsync<OperationCanceledException>(cancellation, cancelDuringOpen: true)).Must().ReferenceEqual(cancellation);
   }

   [XF] public async Task a_cancellation_with_another_token_is_reported_with_the_callers_cancelled_token()
   {
      var original = new OperationCanceledException(new CancellationToken(canceled: true));
      var reported = await OpenAsync<OperationCanceledException>(original, cancelDuringOpen: true);

      reported.CancellationToken.Must().Be(_caller.Token);
      reported.InnerException.Must().ReferenceEqual(original);
      reported.Message.Must().Be(original.Message);
   }

   [XF] public async Task a_cancellation_without_a_token_reaches_the_caller_unchanged_when_the_caller_did_not_cancel()
   {
      var original = new OperationCanceledException();
      (await OpenAsync<OperationCanceledException>(original, cancelDuringOpen: false)).Must().ReferenceEqual(original);
   }

   [XF] public async Task a_cancelled_Windows_host_name_lookup_is_reported_with_the_callers_cancelled_token()
   {
      const int wsaECancelled = 10111;
      var failure = new SocketException(wsaECancelled);
      (await OpenAsync<OperationCanceledException>(failure, cancelDuringOpen: true)).CancellationToken.Must().Be(_caller.Token);
   }

   [XF] public async Task a_wrapped_cancellation_is_reported_with_the_callers_cancelled_token()
   {
      var failure = new IOException("TLS handshake failed", new OperationCanceledException());
      var cancellation = await OpenAsync<OperationCanceledException>(failure, cancelDuringOpen: true);

      cancellation.CancellationToken.Must().Be(_caller.Token);
      cancellation.InnerException.Must().ReferenceEqual(failure);
      cancellation.Message.Must().Be(failure.Message);
   }

   [XF] public async Task a_cancellation_further_down_the_chain_is_also_reported_as_cancellation()
   {
      var failure = new IOException("Open failed", new IOException("TLS handshake failed", new TaskCanceledException()));
      (await OpenAsync<OperationCanceledException>(failure, cancelDuringOpen: true)).CancellationToken.Must().Be(_caller.Token);
   }

   [XF] public async Task a_failed_handshake_reaches_the_caller_unchanged_even_when_the_caller_cancelled()
   {
      var failure = new IOException("TLS handshake failed", new AuthenticationException());
      (await OpenAsync<IOException>(failure, cancelDuringOpen: true)).Must().ReferenceEqual(failure);
   }

   [XF] public async Task a_wrapped_cancellation_reaches_the_caller_unchanged_when_the_caller_did_not_cancel()
   {
      var failure = new IOException("TLS handshake failed", new OperationCanceledException());
      (await OpenAsync<IOException>(failure, cancelDuringOpen: false)).Must().ReferenceEqual(failure);
   }

   [XF] public async Task a_cancelled_Windows_socket_read_in_a_TLS_handshake_is_reported_with_the_callers_cancelled_token()
   {
      var failure = FailedTlsHandshake(SocketError.OperationAborted);
      var cancellation = await OpenAsync<OperationCanceledException>(failure, cancelDuringOpen: true);

      cancellation.CancellationToken.Must().Be(_caller.Token);
      cancellation.InnerException.Must().ReferenceEqual(failure);
      cancellation.Message.Must().Be(failure.Message);
   }

   [XF] public async Task an_aborted_socket_read_in_a_TLS_handshake_reaches_the_caller_unchanged_when_the_caller_did_not_cancel()
   {
      var failure = FailedTlsHandshake(SocketError.OperationAborted);
      (await OpenAsync<NpgsqlException>(failure, cancelDuringOpen: false)).Must().ReferenceEqual(failure);
   }

   [XF] public async Task a_connection_reset_in_a_TLS_handshake_reaches_the_caller_unchanged_even_when_the_caller_cancelled()
   {
      var failure = FailedTlsHandshake(SocketError.ConnectionReset);
      (await OpenAsync<NpgsqlException>(failure, cancelDuringOpen: true)).Must().ReferenceEqual(failure);
   }

   ///<summary>What Npgsql throws when a read from the socket fails with <paramref name="readFailure"/> during the TLS handshake.</summary>
   static NpgsqlException FailedTlsHandshake(SocketError readFailure) =>
      new("Exception while performing SSL handshake", new IOException("Unable to read data from the transport connection", new SocketException((int)readFailure)));

   async Task<TException> OpenAsync<TException>(Exception failure, bool cancelDuringOpen) where TException : Exception
   {
      await using var connection = new FailingConnectionTestDouble(failure, cancelDuringOpen ? _caller.CancelAsync : null);
      return (await InvokingAsync(() => connection.OpenReportingCancellationAsSuchAsync(_caller.Token)).Must().ThrowAsync<TException>()).Which;
   }

   sealed class FailingConnectionTestDouble(Exception failure, Func<Task>? cancelCaller) : DbConnection
   {
      readonly Exception _failure = failure;
      readonly Func<Task>? _cancelCaller = cancelCaller;

      public override async Task OpenAsync(CancellationToken cancellationToken)
      {
         if(_cancelCaller != null) await _cancelCaller();
         throw _failure;
      }

      [AllowNull] public override string ConnectionString { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
      public override string Database => throw new NotSupportedException();
      public override string DataSource => throw new NotSupportedException();
      public override string ServerVersion => throw new NotSupportedException();
      public override ConnectionState State => ConnectionState.Closed;
      public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
      public override void Close() {}
      public override void Open() => throw new NotSupportedException();
      protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
      protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
   }
}
