using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;

namespace Compze.DbPool.ServiceClient._private.Connecting;

sealed partial class BlockingConnect
{
   ///<summary>One connect to <see cref="Address"/>, over a <see cref="Socket"/> of its own, which the <see cref="BlockingConnect"/> disposes unless it<br/>
   /// returns it connected.</summary>
   sealed class ConnectAttempt
   {
      static readonly TimeSpan PauseAfterLocalFailure = TimeSpan.FromMilliseconds(200);

      ///<summary>The <see cref="LocalFailure"/> of the connect to the address before this one: null for the first connect to it.</summary>
      readonly SocketException? _localFailureBefore;

      long? _connectStartedAt;

      ///<summary>The first connect to <paramref name="address"/>.</summary>
      internal ConnectAttempt(IPEndPoint address) : this(address, TimeSpan.Zero, localFailureBefore: null) {}

      ConnectAttempt(IPEndPoint address, TimeSpan pause, SocketException? localFailureBefore)
      {
         Address = address;
         Socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
         Pause = pause;
         _localFailureBefore = localFailureBefore;
      }

      internal IPEndPoint Address { get; }
      internal Socket Socket { get; }

      ///<summary>How long the connect waits before it starts.</summary>
      internal TimeSpan Pause { get; }

      ///<summary>Notes that the connect starts now. Called under <see cref="_outcomes"/>.</summary>
      internal void MarkConnectStarted() => _connectStartedAt = Stopwatch.GetTimestamp();

      ///<summary>Why the connect failed, or null when it didn't. Set under <see cref="_outcomes"/>, as the attempt joins <see cref="_finished"/>.</summary>
      internal ExceptionDispatchInfo? Failure { get; set; }

      ///<summary>What the connect threw when it failed on this machine, before it reached the service's, as Windows has it fail when no port is<br/>
      /// free: with <see cref="SocketError.NoBufferSpaceAvailable"/> when every port is in use, and with <see cref="SocketError.AddressAlreadyInUse"/><br/>
      /// when each is in use for a connection to this same address, as one that waits out its close is. Else null.</summary>
      ///<remarks>Neither error shows that no port was free: Windows documents the first for a lack of buffer space too, and a defect of its port<br/>
      /// tracker brings it about while thousands of ports are free.</remarks>
      ///<remarks>What Linux throws when no port is free, <see cref="SocketError.AddressNotAvailable"/>, isn't among them: Linux throws it for a<br/>
      /// connect to an IPv6 address where IPv6 is turned off too, as to <c>localhost</c>'s <c>::1</c>. A process that finds no service there would<br/>
      /// then go on trying, and not say how to start one.</remarks>
      internal SocketException? LocalFailure =>
         Failure?.SourceException is SocketException { SocketErrorCode: SocketError.NoBufferSpaceAvailable or SocketError.AddressAlreadyInUse } failure ? failure : null;

      ///<summary>For a connect still pending: the <see cref="LocalFailure"/> of the one before it, unless this one has since waited for an answer for<br/>
      /// as long as <see cref="HeadStart"/>. One that waited for less, as when a port came free just before the patience ended, doesn't show<br/>
      /// that nothing answers. Read under <see cref="_outcomes"/>.</summary>
      internal SocketException? UnresolvedLocalFailure => _connectStartedAt is {} startedAt && Stopwatch.GetElapsedTime(startedAt) >= HeadStart ? null : _localFailureBefore;

      ///<summary>The next connect to the address, once this one failed with <paramref name="localFailure"/>: after a pause, but for the second.</summary>
      internal ConnectAttempt NextAfter(SocketException localFailure)
      {
         if(_localFailureBefore != null) return new ConnectAttempt(Address, PauseAfterLocalFailure, localFailure);

         Console.Error.WriteLine($"Compze.DbPool: a connect to {Address} failed on this machine with {localFailure.SocketErrorCode}, as when no port is free. Connecting again until it doesn't.");

         //hack: Windows' port tracker (fse.sys, on with Hyper-V) can fail a connect whose port Windows picks, as if none were free, while
         //   thousands are, so the second connect follows at once. See windows-port-tracker-fails-a-random-port in
         //   dev_docs/hacks-and-fragile-ways.md.
         var pause = localFailure.SocketErrorCode == SocketError.NoBufferSpaceAvailable ? TimeSpan.Zero : PauseAfterLocalFailure;
         return new ConnectAttempt(Address, pause, localFailure);
      }
   }
}
