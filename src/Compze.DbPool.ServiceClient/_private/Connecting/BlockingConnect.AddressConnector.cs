using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

sealed partial class BlockingConnect
{
   ///<summary>Connects to one address of the service's machine: again after each connect that failed, until one connects, or the<br/>
   /// <see cref="BlockingConnect"/> is over. Each connect has a socket of its own.</summary>
   ///<remarks>It connects again to an address that refused too: as long as another address keeps the <see cref="BlockingConnect"/> undecided, the<br/>
   /// service may come to listen at this one, as when it restarts.</remarks>
   ///<remarks>Only <see cref="Connect"/>'s thread changes its state, under <see cref="_outcomes"/>, under which the connecting thread reads it.</remarks>
   sealed class AddressConnector : IDisposable
   {
      static readonly TimeSpan PauseBeforeConnectingAgain = TimeSpan.FromMilliseconds(200);

      ///<summary>How long a connect must have waited for an answer for the address to be described by that, rather than by how the connect before it<br/>
      /// failed. The packet that asks for the connection may be lost, and Windows sends it again after up to 3 seconds.</summary>
      static readonly TimeSpan LongEnoughForAnAnswer = TimeSpan.FromSeconds(3);

      readonly BlockingConnect _owner;
      readonly IPEndPoint _address;

      ///<summary>The socket of the connect under way, or of the connection it made. Null before the first connect, and between two.</summary>
      Socket? _socket;

      long _connectStartedAt;
      int _failures;

      internal AddressConnector(BlockingConnect owner, IPEndPoint address)
      {
         _owner = owner;
         _address = address;
      }

      ///<summary>What the last connect that failed threw, or null when none has failed.</summary>
      internal SocketException? LastFailure { get; private set; }

      internal bool WasRefused => LastFailure is { SocketErrorCode: SocketError.ConnectionRefused };

      ///<summary>Returns once a connect has connected, or the <see cref="BlockingConnect"/> is over. Throws what a connect threw other than a<br/>
      /// <see cref="SocketException"/>.</summary>
      internal void Connect()
      {
         while(true)
         {
            try
            {
               if(StartConnect() is not {} socket) return;
               if(_failures == 1 && LastFailure is {} first && !WasRefused) Console.Error.WriteLine($"Compze.DbPool: {DescribeFailure(first)} Connecting again.");
               _owner._network.Connect(socket, _address);
               _owner.HasConnected(this);
               return;
            }
            catch(SocketException failure)
            {
               NoteFailure(failure);
               Thread.Sleep(PauseBeforeNextConnect);
            }
         }
      }

      ///<summary>The socket of the next connect, or null when the <see cref="BlockingConnect"/> is over.</summary>
      Socket? StartConnect() => _owner._outcomes.Update(() =>
      {
         if(_owner._isOver) return null;
         _connectStartedAt = Stopwatch.GetTimestamp();
         return _socket = new Socket(_address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
      });

      void NoteFailure(SocketException failure) => _owner._outcomes.Update(() =>
      {
         Dispose();
         LastFailure = failure;
         _failures++;
      });

      TimeSpan PauseBeforeNextConnect
      {
         get
         {
            //hack: Windows' port tracker (fse.sys, on with Hyper-V) can fail a connect whose port Windows picks, as if none were free, while
            //   thousands are, so the second connect follows at once. See windows-port-tracker-fails-a-random-port in
            //   dev_docs/hacks-and-fragile-ways.md.
            var mayBeThePortTracker = _failures == 1 && LastFailure is { SocketErrorCode: SocketError.NoBufferSpaceAvailable };
            return mayBeThePortTracker ? TimeSpan.Zero : PauseBeforeConnectingAgain;
         }
      }

      ///<summary>The socket of the connection that was made, which the caller owns from now on.</summary>
      internal Socket HandOverSocket()
      {
         var socket = _socket ?? throw new InvalidOperationException($"No connection to {_address} was made.");
         _socket = null;
         return socket;
      }

      ///<summary>Ends the connect under way, if any, or the connection it made.</summary>
      public void Dispose()
      {
         _socket?.Dispose();
         _socket = null;
      }

      ///<summary>What became of the connects to the address, in a sentence that says only what was observed.</summary>
      internal string Describe()
      {
         var hasWaited = Stopwatch.GetElapsedTime(_connectStartedAt);
         if(_socket != null && (LastFailure == null || hasWaited >= LongEnoughForAnAnswer)) return $"{_address} gave no answer within {hasWaited.TotalSeconds:0.#} seconds.";
         return LastFailure != null ? DescribeFailure(LastFailure) : $"There was no time to connect to {_address}.";
      }

      string DescribeFailure(SocketException failure)
      {
         if(failure.SocketErrorCode == SocketError.ConnectionRefused) return $"{_address} refused the connection.";
         var possibleCause = _owner._network.FindPossibleCause(failure.SocketErrorCode, _address) is {} cause ? $", as can happen when {cause}" : "";
         return $"The connect to {_address} failed with {failure.SocketErrorCode}{possibleCause}: {failure.OperatingSystemMessage}";
      }
   }
}
