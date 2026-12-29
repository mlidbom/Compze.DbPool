using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.Service._private.Listening;

static class TcpListenerBX
{
   extension(TcpListener)
   {
      ///<summary>Starts a new listener at <paramref name="listenAt"/>, and returns it. An IPv6 address of every interface,<br/>
      /// <see cref="IPAddress.IPv6Any"/>, listens for IPv4 connections too. Port 0 has the operating system pick a free one.</summary>
      internal static TcpListener StartNew(IPEndPoint listenAt)
      {
         try
         {
            return Start(listenAt);
         }
         catch(SocketException failed) when(listenAt.Port == 0 && failed.SocketErrorCode == SocketError.NoBufferSpaceAvailable)
         {
            //hack: Windows' port tracker (fse.sys, on with Hyper-V) can fail a bind whose port Windows picks, as if none were free.
            //   See windows-port-tracker-fails-a-random-port in dev_docs/hacks-and-fragile-ways.md.
            return Start(listenAt);
         }
      }
   }

   static TcpListener Start(IPEndPoint listenAt)
   {
      var listener = new TcpListener(listenAt);
      try
      {
         if(listenAt.Address.Equals(IPAddress.IPv6Any)) listener.Server.DualMode = true;
         listener.Start();
         return listener;
      }
      catch //Only releases the socket, which no caller has received, and rethrows.
      {
         listener.Dispose();
         throw;
      }
   }
}
