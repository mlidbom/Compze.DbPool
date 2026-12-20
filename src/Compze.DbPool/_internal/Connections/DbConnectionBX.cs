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
      /// cancels the open, the caller gets an <see cref="OperationCanceledException"/> even when the driver wraps it in another exception<br/>
      /// or Windows reports a cancelled host name lookup as a <see cref="SocketException"/>.</summary>
      ///<remarks>Code that stops by cancelling its work, such as the DbPool service, takes an <see cref="OperationCanceledException"/> for the<br/>
      /// stop, and any other exception for a failure.</remarks>
      internal async Task OpenReportingCancellationAsSuchAsync(CancellationToken cancellationToken)
      {
         //review-naming: an open whose every cancellation is an OperationCanceledException, unlike DbConnection.OpenAsync's in .NET's race.
         try
         {
            await @this.OpenAsync(cancellationToken).caf();
         }
         catch(Exception failure) when(cancellationToken.IsCancellationRequested && IsCancellationReportedAsFailure(failure))
         {
            throw new OperationCanceledException(failure.Message, failure, cancellationToken);
         }
      }
   }

   static bool IsCancellationReportedAsFailure(Exception failure)
   {
      //hack: Windows can report a cancelled host name lookup as a Sockets.SocketException. See
      //   windows-cancelled-name-lookup-is-a-socket-exception in dev_docs/hacks-and-fragile-ways.md.
      if(failure is SocketException socket && IsACancelledNameLookup(socket)) return true;

      //hack: NpgsqlConnector.NegotiateEncryption wraps a cancelled TLS handshake in an Npgsql.NpgsqlException. See
      //   npgsql-wraps-a-cancelled-tls-handshake in dev_docs/hacks-and-fragile-ways.md.
      for(var inner = failure.InnerException; inner != null; inner = inner.InnerException)
         if(inner is OperationCanceledException) return true;

      return false;
   }

   ///<summary>Whether <paramref name="failure"/> is Windows' WSA_E_CANCELLED, 10111: how Windows ends a name lookup that a cancellation ended.</summary>
   ///<remarks>.NET reports it as a cancellation, unless the cancellation came just as the lookup started: then .NET ends the lookup before it<br/>
   /// knows which cancellation token ended it, and reports the error as it is, a <see cref="SocketException"/>. Npgsql passes it on as it is.</remarks>
   static bool IsACancelledNameLookup(SocketException failure) => failure.SocketErrorCode == WsaECancelled;

   ///<summary>Windows' WSA_E_CANCELLED, which <see cref="SocketError"/> has no member for: see <see cref="IsACancelledNameLookup"/>.</summary>
   const SocketError WsaECancelled = (SocketError)10111;
}
