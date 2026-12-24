using System.Data.Common;
using System.Net.Sockets;
using Compze.Threading.Tasks;

namespace Compze.DbPool._internal.Connections;

///<summary>Opening a <see cref="DbConnection"/> the way every asynchronous open in DbPool does: see <see cref="OpenReportingCancellationAsSuchAsync"/>.</summary>
static class DbConnectionBX
{
   extension(DbConnection @this)
   {
      ///<summary>Opens the connection with <see cref="DbConnection.OpenAsync(CancellationToken)"/>. If <paramref name="cancellationToken"/><br/>
      /// cancels the open, the caller gets an <see cref="OperationCanceledException"/> carrying that token. This also applies when<br/>
      /// the driver omits or replaces the token, wraps the cancellation in another exception, or Windows reports a cancelled<br/>
      /// host name lookup, or a cancelled socket call that the driver wraps, as a <see cref="SocketException"/>.</summary>
      ///<remarks>Code that stops by cancelling its work, such as the DbPool service, takes an <see cref="OperationCanceledException"/> for the<br/>
      /// stop, and any other exception for a failure.</remarks>
      internal async Task OpenReportingCancellationAsSuchAsync(CancellationToken cancellationToken)
      {
         //review-naming: an open whose every cancellation is an OperationCanceledException, unlike DbConnection.OpenAsync's in .NET's race.
         try
         {
            await @this.OpenAsync(cancellationToken).caf();
         }
         catch(Exception failure) when(NeedsCallerCancellationToken(failure, cancellationToken))
         {
            throw new OperationCanceledException(failure.Message, failure, cancellationToken);
         }
      }
   }

   static bool NeedsCallerCancellationToken(Exception failure, CancellationToken callerToken)
   {
      if(!callerToken.IsCancellationRequested) return false;

      //hack: SqlClient can report a cancelled open with CancellationToken.None. See
      //   sqlclient-loses-the-callers-token in dev_docs/hacks-and-fragile-ways.md.
      if(failure is OperationCanceledException cancellation) return cancellation.CancellationToken != callerToken;

      //hack: Windows can report a cancelled host name lookup as a Sockets.SocketException. See
      //   windows-cancelled-name-lookup-is-a-socket-exception in dev_docs/hacks-and-fragile-ways.md.
      if(failure is SocketException socket && IsACancelledNameLookup(socket)) return true;

      for(var inner = failure.InnerException; inner != null; inner = inner.InnerException)
      {
         //hack: NpgsqlConnector.NegotiateEncryption wraps a cancelled TLS handshake in an Npgsql.NpgsqlException. See
         //   npgsql-wraps-a-cancelled-tls-handshake in dev_docs/hacks-and-fragile-ways.md.
         if(inner is OperationCanceledException) return true;

         //hack: Windows can report a cancelled socket call as a Sockets.SocketException. See
         //   windows-cancelled-socket-call-is-a-socket-exception in dev_docs/hacks-and-fragile-ways.md.
         if(inner is SocketException innerSocket && IsACancelledSocketCall(innerSocket)) return true;
      }

      return false;
   }

   ///<summary>Whether <paramref name="failure"/> is Windows' WSA_OPERATION_ABORTED, 995: how Windows ends a socket's read or write that a<br/>
   /// cancellation ended.</summary>
   ///<remarks>.NET reports it as a cancellation, unless the cancellation came just as the call started: then .NET reports the error as it is,<br/>
   /// a <see cref="SocketException"/> in an <see cref="IOException"/>. Npgsql wraps that in an exception of its own during the TLS handshake.</remarks>
   static bool IsACancelledSocketCall(SocketException failure) => failure.SocketErrorCode == SocketError.OperationAborted;

   ///<summary>Whether <paramref name="failure"/> is Windows' WSA_E_CANCELLED, 10111: how Windows ends a name lookup that a cancellation ended.</summary>
   ///<remarks>.NET reports it as a cancellation, unless the cancellation came just as the lookup started: then .NET ends the lookup before it<br/>
   /// knows which cancellation token ended it, and reports the error as it is, a <see cref="SocketException"/>. Npgsql passes it on as it is.</remarks>
   static bool IsACancelledNameLookup(SocketException failure) => failure.SocketErrorCode == WsaECancelled;

   ///<summary>Windows' WSA_E_CANCELLED, which <see cref="SocketError"/> has no member for: see <see cref="IsACancelledNameLookup"/>.</summary>
   const SocketError WsaECancelled = (SocketError)10111;
}
