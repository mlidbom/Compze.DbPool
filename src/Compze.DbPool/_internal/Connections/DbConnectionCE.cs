using System.Data.Common;
using System.Net.Sockets;
using Compze.Threading.Tasks;

namespace Compze.DbPool._internal.Connections;

///<summary>Opening a <see cref="DbConnection"/> the way every asynchronous open in DbPool does: see <see cref="OpenReportingCancellationAsSuchAsync"/>.</summary>
static class DbConnectionCE
{
   extension(DbConnection @this)
   {
      ///<summary>Opens the connection, as <see cref="DbConnection.OpenAsync(CancellationToken)"/> does, and throws an<br/>
      /// <see cref="OperationCanceledException"/> for an open that <paramref name="cancellationToken"/> cancels, also where .NET on Windows<br/>
      /// reports a cancelled lookup of the server's host name as a <see cref="SocketException"/>: see <see cref="IsACancelledNameLookup"/>.</summary>
      ///<remarks>Code that stops by cancelling its work, such as the DbPool service, takes an <see cref="OperationCanceledException"/> for the<br/>
      /// stop, and any other exception for a failure.</remarks>
      internal async Task OpenReportingCancellationAsSuchAsync(CancellationToken cancellationToken)
      {
         //review-naming: an open whose every cancellation is an OperationCanceledException, unlike DbConnection.OpenAsync's in .NET's race.
         try
         {
            await @this.OpenAsync(cancellationToken).caf();
         }
         //hack: .NET on Windows can report a name lookup that a cancellation ended as a SocketException rather than as a cancellation. See
         //   windows-cancelled-name-lookup-is-a-socket-exception in dev_docs/hacks-and-fragile-ways.md.
         catch(SocketException failure) when(cancellationToken.IsCancellationRequested && IsACancelledNameLookup(failure))
         {
            throw new OperationCanceledException(failure.Message, failure, cancellationToken);
         }
      }
   }

   ///<summary>Whether <paramref name="failure"/> is Windows' WSA_E_CANCELLED, 10111: how Windows ends a name lookup that a cancellation ended.</summary>
   ///<remarks>.NET reports it as a cancellation, unless the cancellation came just as the lookup started: then .NET ends the lookup before it<br/>
   /// knows which cancellation token ended it, and reports the error as it is, a <see cref="SocketException"/>. Npgsql passes it on as it is.</remarks>
   static bool IsACancelledNameLookup(SocketException failure) => failure.SocketErrorCode == WsaECancelled;

   ///<summary>Windows' WSA_E_CANCELLED, which <see cref="SocketError"/> has no member for: see <see cref="IsACancelledNameLookup"/>.</summary>
   const SocketError WsaECancelled = (SocketError)10111;
}
