using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using Compze.Threading;

namespace Compze.DbPool.ServiceClient._private;

///<summary>Connects to a DbPool service with blocking connects, which need no thread-pool thread: to the first of the addresses of the<br/>
/// service's machine that answers, within a patience. A pool's synchronous reservations, such as at a test's first<br/>
/// <see cref="IReservedDatabase.OpenConnection"/>, connect so while every thread-pool thread may be busy.</summary>
///<remarks>The name lookup and each connect run on a thread of their own, and the connecting thread waits for the first to succeed, with the<br/>
/// time left of the patience as its wait's timeout: no timer, which would need a thread-pool thread to fire. The first address gets a<br/>
/// head start of <see cref="HeadStart"/>, then the next, of the other address family first, starts while the first is still pending<br/>
/// (RFC 8305): an address that never answers, such as a link-local IPv6 address that another machine's firewall drops, costs a quarter of<br/>
/// a second, not the operating system's 21 seconds. Compze.Tessaging's <c>TcpConnectByName</c> connects the same way.</remarks>
///<remarks>An address is connected to a second time, from another port, when the first connect to it failed for want of a free port on this<br/>
/// machine: see <see cref="ConnectAttempt.FoundNoFreePort"/>.</remarks>
///<remarks>Each socket stays a blocking one throughout: on Unix, a socket switched back from non-blocking mode goes on emulating blocking<br/>
/// I/O, which can need a thread-pool thread.</remarks>
sealed class BlockingConnect
{
   static readonly TimeSpan HeadStart = TimeSpan.FromMilliseconds(250);

   readonly IAwaitableMonitor _outcomes = IAwaitableMonitor.New();
   readonly Queue<ConnectAttempt> _finished = new();
   readonly EndPoint _service;
   readonly TimeSpan _patience;
   readonly long _startedAt = Stopwatch.GetTimestamp();

   BlockingConnect(EndPoint service, TimeSpan patience)
   {
      _service = service;
      _patience = patience;
   }

   ///<summary>Returns a blocking socket connected to <paramref name="service"/>, which the caller owns.</summary>
   ///<exception cref="NameResolutionTimeoutException">The host name lookup did not finish within <paramref name="patience"/>.</exception>
   ///<exception cref="TimeoutException">No address answered the connect within <paramref name="patience"/>.</exception>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
   ///<exception cref="SocketException">The name doesn't resolve, or every address refused the connect or failed otherwise.</exception>
   internal static Socket To(EndPoint service, TimeSpan patience, CancellationToken cancellationToken)
   {
      var connect = new BlockingConnect(service, patience);
      IReadOnlyList<IPAddress> addresses = service is DnsEndPoint host ? connect.AddressesOf(host, cancellationToken) : [((IPEndPoint)service).Address];
      return connect.FirstConnectionTo(InterleavingAddressFamilies(addresses, PortOf(service)), cancellationToken);
   }

   static int PortOf(EndPoint service) => service switch
   {
      DnsEndPoint host => host.Port,
      IPEndPoint address => address.Port,
      _ => throw new ArgumentOutOfRangeException(nameof(service), service, "A DbPool service is at a host name or an IP address.")
   };

   TimeSpan TimeLeft => _patience - Stopwatch.GetElapsedTime(_startedAt) is var left && left > TimeSpan.Zero ? left : TimeSpan.Zero;

   TimeoutException TimedOut() => new($"Nothing answered a connect to {_service} within {_patience.TotalSeconds:0.#} seconds.");

   IPAddress[] AddressesOf(DnsEndPoint host, CancellationToken cancellationToken)
   {
      IPAddress[]? resolved = null;
      ExceptionDispatchInfo? failure = null;
      OnAThreadOfItsOwn(() => Dns.GetHostAddresses(host.Host, host.AddressFamily), addresses => resolved = addresses, failed => failure = failed);
      if(!_outcomes.TryUpdateWhen(() => resolved != null || failure != null, () => {}, cancellationToken, new WaitTimeout(TimeLeft)))
         throw new NameResolutionTimeoutException(host.Host, _patience);
      return _outcomes.Read(() =>
      {
         failure?.Throw();
         return resolved is { Length: > 0 } ? resolved : throw new SocketException((int)SocketError.NoData);
      });
   }

   Socket FirstConnectionTo(Queue<IPEndPoint> addresses, CancellationToken cancellationToken)
   {
      var pending = new HashSet<ConnectAttempt>();
      var retried = new HashSet<IPEndPoint>();
      try
      {
         while(true)
         {
            cancellationToken.ThrowIfCancellationRequested();
            if(addresses.TryDequeue(out var address)) pending.Add(StartConnecting(address));

            var untilTheNextAttempt = addresses.Count == 0 || TimeLeft < HeadStart ? TimeLeft : HeadStart;
            if(!_outcomes.TryUpdateWhen(() => _finished.Count != 0, _finished.Dequeue, out var finished, cancellationToken, new WaitTimeout(untilTheNextAttempt)))
            {
               if(TimeLeft == TimeSpan.Zero) throw TimedOut();
               continue;
            }

            pending.Remove(finished);
            if(finished.Failure == null) return finished.Socket;
            finished.Socket.Dispose();

            if(finished.FoundNoFreePort && retried.Add(finished.Address))
            {
               //hack: Windows' port tracker (fse.sys, on with Hyper-V) can fail a connect whose port Windows picks, as if none were free.
               //   See windows-port-tracker-fails-a-random-port in dev_docs/hacks-and-fragile-ways.md.
               Console.Error.WriteLine($"Compze.DbPool: a connect to {finished.Address} failed with {SocketError.NoBufferSpaceAvailable}, as when this machine has no free port. Connecting once more.");
               addresses.Enqueue(finished.Address);
            }

            if(finished.Failure.SourceException is not SocketException || (addresses.Count == 0 && pending.Count == 0)) finished.Failure.Throw();
         }
      }
      finally
      {
         foreach(var attempt in pending) attempt.Socket.Dispose();
      }
   }

   ConnectAttempt StartConnecting(IPEndPoint address)
   {
      var attempt = new ConnectAttempt(address, new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp));
      OnAThreadOfItsOwn(() =>
                        {
                           attempt.Socket.Connect(address);
                           return attempt;
                        },
                        _finished.Enqueue,
                        failure =>
                        {
                           attempt.Failure = failure;
                           _finished.Enqueue(attempt);
                        });
      return attempt;
   }

   ///<summary>The addresses, alternating between the families, starting with the first address's: an address of the other family is tried<br/>
   /// second, as RFC 8305 has it, since what keeps one address from answering is often the whole family's route.</summary>
   static Queue<IPEndPoint> InterleavingAddressFamilies(IReadOnlyList<IPAddress> addresses, int port)
   {
      var preferred = new Queue<IPAddress>(addresses.Where(it => it.AddressFamily == addresses[0].AddressFamily));
      var other = new Queue<IPAddress>(addresses.Where(it => it.AddressFamily != addresses[0].AddressFamily));
      var ordered = new Queue<IPEndPoint>();
      while(preferred.Count != 0 || other.Count != 0)
      {
         if(preferred.TryDequeue(out var first)) ordered.Enqueue(new IPEndPoint(first, port));
         if(other.TryDequeue(out var second)) ordered.Enqueue(new IPEndPoint(second, port));
      }
      return ordered;
   }

   ///<summary>Runs the blocking <paramref name="operation"/> on a thread of its own, and hands its outcome, a failure included, to the<br/>
   /// connecting thread, under <see cref="_outcomes"/>, which wakes its wait.</summary>
   void OnAThreadOfItsOwn<T>(Func<T> operation, Action<T> succeeded, Action<ExceptionDispatchInfo> failed) =>
      new Thread(() =>
      {
         T result;
         try
         {
            result = operation();
         }
#pragma warning disable CA1031 // A thread's entry point: every failure of the lookup or the connect is handed to the connecting thread, which throws it.
         catch(Exception failure)
#pragma warning restore CA1031
         {
            _outcomes.Update(() => failed(ExceptionDispatchInfo.Capture(failure)));
            return;
         }

         _outcomes.Update(() => succeeded(result));
      }) { IsBackground = true, Name = "Compze.DbPool connect to its service" }.Start();

   ///<summary>One connect to <see cref="Address"/>, over a <see cref="Socket"/> of its own, which the <see cref="BlockingConnect"/> disposes unless it<br/>
   /// returns it connected.</summary>
   sealed class ConnectAttempt
   {
      internal ConnectAttempt(IPEndPoint address, Socket socket)
      {
         Address = address;
         Socket = socket;
      }

      internal IPEndPoint Address { get; }
      internal Socket Socket { get; }

      ///<summary>Why the connect failed, or null when it didn't. Set under <see cref="_outcomes"/>, as the attempt joins <see cref="_finished"/>.</summary>
      internal ExceptionDispatchInfo? Failure { get; set; }

      ///<summary>Whether the connect failed as if this machine had no free port. A defect of Windows makes it fail so for a single port that<br/>
      /// it picked, while thousands are free, so that another connect likely succeeds.</summary>
      internal bool FoundNoFreePort => Failure?.SourceException is SocketException { SocketErrorCode: SocketError.NoBufferSpaceAvailable };
   }
}
