using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using Compze.Threading;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>Connects to a DbPool service with blocking connects, which need no thread-pool thread: to the first of the addresses of the<br/>
/// service's machine that answers, within a patience. A pool's synchronous reservations, such as at a test's first<br/>
/// <see cref="IReservedDatabase.OpenConnection"/>, connect so while every thread-pool thread may be busy.</summary>
///<remarks>The name lookup and the connects to each address run on a thread of their own, and the connecting thread waits for the first to succeed,<br/>
/// with the time left of the patience as its wait's timeout: no timer, which would need a thread-pool thread to fire. The first address gets a<br/>
/// head start of <see cref="HeadStart"/>, then the next, of the other address family first, starts while the first is still pending<br/>
/// (RFC 8305): an address that never answers, such as a link-local IPv6 address that another machine's firewall drops, costs a quarter of<br/>
/// a second, not the operating system's 21 seconds. Compze.Tessaging's <c>TcpConnectByName</c> connects the same way.</remarks>
///<remarks>It ends before the patience does only when a connect succeeds, or when what it met means that it found no service: the name doesn't<br/>
/// resolve, or every address refused the connection. No other failure shows whether the service runs, such as one of the machine that<br/>
/// connects, so the lookup or the connects are then made again until the patience ends.</remarks>
///<remarks>Each socket stays a blocking one throughout: on Unix, a socket switched back from non-blocking mode goes on emulating blocking<br/>
/// I/O, which can need a thread-pool thread.</remarks>
sealed partial class BlockingConnect
{
   static readonly TimeSpan HeadStart = TimeSpan.FromMilliseconds(250);
   static readonly TimeSpan PauseBeforeLookingUpAgain = TimeSpan.FromMilliseconds(200);

   ///<summary>How long a connect must have waited for an answer to show that nothing answers. The packet that asks for the connection may be lost,<br/>
   /// and Windows sends it again after up to 3 seconds. A refusal takes time too: Windows reports one after 2 seconds.</summary>
   internal static TimeSpan LongEnoughForAnAnswer { get; } = TimeSpan.FromSeconds(3);

   readonly IAwaitableMonitor _outcomes = IAwaitableMonitor.New();
   readonly INetwork _network;
   readonly EndPoint _service;
   readonly TimeSpan _patience;
   readonly CancellationToken _cancellationToken;
   readonly long _startedAt = Stopwatch.GetTimestamp();

   ///<summary>The first connector that connected. Read and written under <see cref="_outcomes"/>, as are the two below.</summary>
   AddressConnector? _connected;

   ///<summary>What a connector threw that no failed connect throws: a bug.</summary>
   ExceptionDispatchInfo? _unexpected;

   bool _isOver;

   BlockingConnect(INetwork network, EndPoint service, TimeSpan patience, CancellationToken cancellationToken)
   {
      _network = network;
      _service = service;
      _patience = patience;
      _cancellationToken = cancellationToken;
   }

   ///<summary>Returns a blocking socket connected over <paramref name="network"/> to <paramref name="service"/>, which the caller owns.</summary>
   ///<exception cref="ConnectFailedException">The name doesn't resolve or every address refused the connection, or no connection was made within<br/>
   /// <paramref name="patience"/>.</exception>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
   internal static Socket To(INetwork network, EndPoint service, TimeSpan patience, CancellationToken cancellationToken)
   {
      var connect = new BlockingConnect(network, service, patience, cancellationToken);
      return connect.FirstConnectionTo(InterleavingAddressFamilies(connect.GetAddresses(), PortOf(service)));
   }

   static int PortOf(EndPoint service) => service switch
   {
      DnsEndPoint host => host.Port,
      IPEndPoint address => address.Port,
      _ => throw new ArgumentOutOfRangeException(nameof(service), service, "A DbPool service is at a host name or an IP address.")
   };

   TimeSpan TimeLeft => _patience - Stopwatch.GetElapsedTime(_startedAt) is var left && left > TimeSpan.Zero ? left : TimeSpan.Zero;

   ///<summary>Waits until <paramref name="condition"/> holds, for at most <paramref name="atMost"/> and the time left of the patience: returns<br/>
   /// whether it does. It is evaluated under <see cref="_outcomes"/>.</summary>
   bool Await(Func<bool> condition, TimeSpan atMost) =>
      _outcomes.TryAwait(condition, _cancellationToken, new WaitTimeout(TimeLeft < atMost ? TimeLeft : atMost));

   IReadOnlyList<IPAddress> GetAddresses() => _service is DnsEndPoint host ? LookUp(host) : [((IPEndPoint)_service).Address];

   IPAddress[] LookUp(DnsEndPoint host)
   {
      SocketException? lastFailure = null;
      while(true)
      {
         IPAddress[]? addresses = null;
         ExceptionDispatchInfo? failure = null;
         OnAThreadOfItsOwn(() =>
                           {
                              var found = _network.GetAddresses(host);
                              _outcomes.Update(() => addresses = found);
                           },
                           failed => failure = failed);

         if(!Await(() => addresses != null || failure != null, atMost: TimeLeft))
            throw lastFailure == null
                     ? new ConnectFailedException($"The lookup of the name {host.Host} didn't end within {_patience.TotalSeconds:0.#} seconds.", foundNoService: false, [])
                     : LookupFailed(lastFailure);

         if(addresses is { Length: > 0 }) return addresses;
         if(failure is { SourceException: not SocketException }) failure.Throw();

         lastFailure = failure?.SourceException as SocketException ?? new SocketException((int)SocketError.NoData);
         if(lastFailure.SocketErrorCode is SocketError.HostNotFound or SocketError.NoData)
            throw new ConnectFailedException($"The name {host.Host} doesn't resolve: {lastFailure.OperatingSystemMessage}", foundNoService: true, [lastFailure]);

         Await(() => false, PauseBeforeLookingUpAgain);
         if(TimeLeft == TimeSpan.Zero) throw LookupFailed(lastFailure);
      }

      ConnectFailedException LookupFailed(SocketException failure) =>
         new($"The lookup of the name {host.Host} failed with {failure.SocketErrorCode}: {failure.OperatingSystemMessage}", foundNoService: false, [failure]);
   }

   Socket FirstConnectionTo(IReadOnlyList<IPEndPoint> addresses)
   {
      var connectors = addresses.Select(it => new AddressConnector(this, it)).ToList();
      try
      {
         foreach(var (index, connector) in connectors.Index())
         {
            StartConnecting(connector);
            Await(() => IsDecided() || connectors.Take(index + 1).All(it => it.LastFailure != null), atMost: HeadStart);
            if(_outcomes.Read(IsDecided) || TimeLeft == TimeSpan.Zero) break;
         }

         Await(IsDecided, atMost: TimeLeft);
         return _outcomes.Update(() =>
         {
            _unexpected?.Throw();
            if(_connected != null) return _connected.HandOverSocket();

            var foundNoService = WasRefusedEverywhere();
            throw new ConnectFailedException(string.Join(" ", connectors.Select(it => it.Describe())), foundNoService, [..connectors.Select(it => it.LastFailure).OfType<SocketException>()]);
         });
      }
      finally
      {
         _outcomes.Update(() =>
         {
            _isOver = true;
            connectors.ForEach(it => it.Dispose());
         });
      }

      bool IsDecided() => _connected != null || _unexpected != null || WasRefusedEverywhere();
      bool WasRefusedEverywhere() => connectors.All(it => it.WasRefused);
   }

   void StartConnecting(AddressConnector connector) => OnAThreadOfItsOwn(connector.Connect, failure => _unexpected ??= failure);

   ///<summary>Notes that <paramref name="connector"/> has connected: the first decides, and the socket of another is disposed with the rest.</summary>
   void NoteConnected(AddressConnector connector) => _outcomes.Update(() => _connected ??= connector);

   ///<summary>The addresses, alternating between the families, starting with the first address's: an address of the other family is tried<br/>
   /// second, as RFC 8305 has it, since what keeps one address from answering is often the whole family's route.</summary>
   static List<IPEndPoint> InterleavingAddressFamilies(IReadOnlyList<IPAddress> addresses, int port)
   {
      var preferred = new Queue<IPAddress>(addresses.Where(it => it.AddressFamily == addresses[0].AddressFamily));
      var other = new Queue<IPAddress>(addresses.Where(it => it.AddressFamily != addresses[0].AddressFamily));
      var ordered = new List<IPEndPoint>();
      while(preferred.Count != 0 || other.Count != 0)
      {
         if(preferred.TryDequeue(out var first)) ordered.Add(new IPEndPoint(first, port));
         if(other.TryDequeue(out var second)) ordered.Add(new IPEndPoint(second, port));
      }
      return ordered;
   }

   ///<summary>Runs the blocking <paramref name="operation"/> on a thread of its own, and hands what it throws to <paramref name="failed"/>, under<br/>
   /// <see cref="_outcomes"/>, which wakes the connecting thread's wait.</summary>
   void OnAThreadOfItsOwn(Action operation, Action<ExceptionDispatchInfo> failed) =>
      new Thread(() =>
      {
         try
         {
            operation();
         }
#pragma warning disable CA1031 // A thread's entry point: every failure of the lookup or the connects is handed to the connecting thread, which throws it.
         catch(Exception failure)
#pragma warning restore CA1031
         {
            _outcomes.Update(() => failed(ExceptionDispatchInfo.Capture(failure)));
         }
      }) { IsBackground = true, Name = "Compze.DbPool connect to its service" }.Start();
}
