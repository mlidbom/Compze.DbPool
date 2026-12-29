using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

static class SocketExceptionBX
{
   extension(SocketException @this)
   {
      ///<summary>The operating system's own message for the error, as a sentence. .NET's <see cref="Exception.Message"/> may have the address after it.</summary>
      internal string OperatingSystemMessage => $"{new SocketException((int)@this.SocketErrorCode).Message.TrimEnd('.')}.";
   }
}
