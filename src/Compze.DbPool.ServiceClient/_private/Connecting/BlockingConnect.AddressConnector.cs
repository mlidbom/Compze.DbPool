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

      ///<summary>Whether the address refused the last connect, and the one under way, if any, hasn't waited long enough to tell otherwise.</summary>
      internal bool WasRefused => !IsUnanswered && LastFailure is { SocketErrorCode: SocketError.ConnectionRefused };

      bool IsUnanswered => _socket != null && Stopwatch.GetElapsedTime(_connectStartedAt) >= LongEnoughForAnAnswer;

      ///<summary>Returns once a connect has connected, or the <see cref="BlockingConnect"/> is over. Throws what a connect threw other than a<br/>
      /// <see cref="SocketException"/>.</summary>
      internal void Connect()
      {
         while(true)
         {
            try
            {
               if(StartConnect() is not {} socket) return;
               _owner._network.Connect(socket, _address);
               _owner.NoteConnected(this);
               return;
            }
            catch(SocketException failure)
            {
               NoteFailure(failure);
            }

            Thread.Sleep(PauseBeforeNextConnect);
            if(_failures == 1 && !WasRefused) SayThatItConnectsAgain();
         }
      }

      ///<summary>Written before the next connect starts, so that a write that blocks isn't taken for a connect that nothing answers.</summary>
      void SayThatItConnectsAgain()
      {
         if(_owner._outcomes.Read(() => _owner._isOver ? null : Describe()) is {} whatHappened) Console.Error.WriteLine($"Compze.DbPool: {whatHappened} Connecting again.");
      }

      ///<summary>The socket of the next connect, or null when the <see cref="BlockingConnect"/> is over.</summary>
      Socket? StartConnect() => _owner._outcomes.Update(() =>
      {
         if(_owner._isOver) return null;
         _socket = new Socket(_address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
         _connectStartedAt = Stopwatch.GetTimestamp();
         return _socket;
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
         if(IsUnanswered) return $"{_address} gave no answer within {Stopwatch.GetElapsedTime(_connectStartedAt).TotalSeconds:0.#} seconds.";
         if(WasRefused) return $"{_address} refused the connection.";
         if(LastFailure is {} failure)
         {
            var possibleCause = _owner._network.FindPossibleCause(failure.SocketErrorCode, _address) is {} cause ? $", as can happen when {cause}" : "";
            return $"The connect to {_address} failed with {failure.SocketErrorCode}{possibleCause}: {failure.OperatingSystemMessage}";
         }

         return _socket != null
                   ? $"The connect to {_address} hadn't ended after {Stopwatch.GetElapsedTime(_connectStartedAt).TotalSeconds:0.#} seconds."
                   : $"There was no time to connect to {_address}.";
      }
   }
}
