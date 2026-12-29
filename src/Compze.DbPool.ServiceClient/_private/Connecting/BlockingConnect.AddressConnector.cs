using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using Compze.Threading.ResourceAccess;

namespace Compze.DbPool.ServiceClient._private.Connecting;

sealed partial class BlockingConnect
{
   ///<summary>Connects to one address of the service's machine: again after each connect that failed on this machine<br/>
   /// (<see cref="INetwork.IsLocalFailure"/>), until one connects, or fails otherwise, or the connector is stopped. Each connect has a socket of its<br/>
   /// own.</summary>
   sealed class AddressConnector
   {
      static readonly TimeSpan PauseAfterLocalFailure = TimeSpan.FromMilliseconds(200);

      ///<summary>How long a connect must have waited for an answer to show that nothing answers. The packet that asks for the connection may be<br/>
      /// lost, and Windows sends it again after up to 3 seconds.</summary>
      static readonly TimeSpan LongEnoughForAnAnswer = TimeSpan.FromSeconds(3);

      readonly INetwork _network;
      readonly IPEndPoint _address;
      readonly IThreadShared<Progress> _progress = IThreadShared.New(new Progress());

      internal AddressConnector(INetwork network, IPEndPoint address)
      {
         _network = network;
         _address = address;
      }

      ///<summary>The socket that <see cref="Connect"/> returned, or null when it threw. Set under <see cref="_outcomes"/>, as the connector joins<br/>
      /// <see cref="_finished"/>, as is <see cref="Failure"/>.</summary>
      internal Socket? Connected { get; set; }

      ///<summary>What <see cref="Connect"/> threw, or null when it didn't.</summary>
      internal ExceptionDispatchInfo? Failure { get; set; }

      ///<summary>While <see cref="Connect"/> runs: how the last connect that failed on this machine did, unless the one after it has waited for an<br/>
      /// answer for <see cref="LongEnoughForAnAnswer"/>. Null too when none failed so.</summary>
      internal SocketException? UnresolvedLocalFailure => _progress.Locked(it => it.ConnectStartedAt is {} startedAt && Stopwatch.GetElapsedTime(startedAt) >= LongEnoughForAnAnswer ? null : it.LocalFailure);

      ///<summary>Returns a blocking socket connected to the address. Throws what the first connect threw that failed otherwise than on this machine,<br/>
      /// and an <see cref="OperationCanceledException"/> once the connector is stopped.</summary>
      internal Socket Connect()
      {
         while(true)
         {
            try
            {
               var socket = StartConnect();
               _network.Connect(socket, _address);
               return socket;
            }
            catch(SocketException failure) when(_network.IsLocalFailure(failure))
            {
               NoteLocalFailure(failure);
               Thread.Sleep(PauseBeforeNextConnect);
            }
         }
      }

      Socket StartConnect() => _progress.Locked(it =>
      {
         if(it.IsStopped) throw new OperationCanceledException($"Connecting to {_address} was stopped.");
         it.Socket = new Socket(_address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
         it.ConnectStartedAt = Stopwatch.GetTimestamp();
         return it.Socket;
      });

      void NoteLocalFailure(SocketException failure)
      {
         var localFailures = _progress.Locked(it =>
         {
            it.EndConnect();
            it.LocalFailure = failure;
            return ++it.LocalFailures;
         });
         if(localFailures == 1) Console.Error.WriteLine($"Compze.DbPool: a connect to {_address} failed on this machine with {failure.SocketErrorCode}, as when no port is free. Connecting again.");
      }

      ///<summary>How long to wait after the last connect, which failed on this machine, before the next.</summary>
      TimeSpan PauseBeforeNextConnect
      {
         get
         {
            //hack: Windows' port tracker (fse.sys, on with Hyper-V) can fail a connect whose port Windows picks, as if none were free, while
            //   thousands are, so the second connect follows at once. See windows-port-tracker-fails-a-random-port in
            //   dev_docs/hacks-and-fragile-ways.md.
            var mayBeThePortTracker = _progress.Locked(it => it is { LocalFailures: 1, LocalFailure.SocketErrorCode: SocketError.NoBufferSpaceAvailable });
            return mayBeThePortTracker ? TimeSpan.Zero : PauseAfterLocalFailure;
         }
      }

      ///<summary>Ends the connect under way, or the connection it made, and has <see cref="Connect"/> start no other.</summary>
      internal void Stop() => _progress.Locked(it =>
      {
         it.IsStopped = true;
         it.EndConnect();
      });

      ///<summary>How far <see cref="Connect"/> has come.</summary>
      sealed class Progress
      {
         internal bool IsStopped { get; set; }

         ///<summary>The socket of the last connect, null in the pause after one.</summary>
         internal Socket? Socket { get; set; }

         ///<summary>When the last connect started, null in the pause after one.</summary>
         internal long? ConnectStartedAt { get; set; }

         ///<summary>What the last connect that failed on this machine threw.</summary>
         internal SocketException? LocalFailure { get; set; }

         ///<summary>How many of the connects failed on this machine.</summary>
         internal int LocalFailures { get; set; }

         internal void EndConnect()
         {
            Socket?.Dispose();
            Socket = null;
            ConnectStartedAt = null;
         }
      }
   }
}
