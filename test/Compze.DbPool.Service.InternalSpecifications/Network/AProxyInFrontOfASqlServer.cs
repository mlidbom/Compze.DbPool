using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Compze.DbPool.Service._private.Listening;
using Compze.Threading;
using Compze.Threading.ResourceAccess;

namespace Compze.DbPool.Service.InternalSpecifications.Network;

///<summary>A TCP proxy between a DbPool service and its SQL server, which the service reaches through it at <see cref="Address"/>: it forwards<br/>
/// what each sends the other, and can be told to stop answering, or to let no new connection in, as a server too busy to would. A connection<br/>
/// it doesn't forward is made, and gets no answer until the service gives it up, or the proxy answers again.</summary>
sealed class AProxyInFrontOfASqlServer : IAsyncDisposable
{
   readonly TcpListener _listener = TcpListener.StartNew(new IPEndPoint(IPAddress.Loopback, 0));
   readonly DnsEndPoint _server;
   readonly IAwaitableThreadShared<Behavior> _behavior;
   readonly CancellationTokenSource _disposing = new();
   readonly Task _accepting;

   AProxyInFrontOfASqlServer(DnsEndPoint server, Behavior behavior)
   {
      _server = server;
      _behavior = IAwaitableThreadShared.New(behavior);
      _accepting = Task.Run(AcceptUntilDisposedAsync);
   }

   ///<summary>One that forwards from the start.</summary>
   internal static AProxyInFrontOfASqlServer ThatAnswers(DnsEndPoint server) => new(server, new Behavior { Answers = true });

   ///<summary>One that doesn't answer until <see cref="AnswersAgain"/>.</summary>
   internal static AProxyInFrontOfASqlServer ThatDoesntAnswer(DnsEndPoint server) => new(server, new Behavior { Answers = false });

   internal IPEndPoint Address => (IPEndPoint)_listener.LocalEndpoint;

   ///<summary>From now on, it holds back what the service and the server send, on every connection.</summary>
   internal void StopsAnswering() => _behavior.Update(it => { it.Answers = false; });

   ///<summary>From now on, it lets new connections in, and forwards again, beginning with what it held back.</summary>
   internal void AnswersAgain() => _behavior.Update(it =>
   {
      it.Answers = true;
      it.EndsThoseBefore = 0;
   });

   ///<summary>Ends every connection but the first, which is the service's ownership connection, the first that a service opens, and from now<br/>
   /// on answers no new one.</summary>
   internal void KeepsOnlyTheOwnershipConnection() => _behavior.Update(it => { it.EndsThoseBefore = it.Had; });

   ///<summary>Completes once it has no connection.</summary>
   internal Task HasNoConnectionAsync() => _behavior.AwaitAsync(it => it.Open == 0, CancellationToken.None, WaitTimeout.Seconds(5));

   ///<summary>Completes once the service has given up <paramref name="connections"/> connections that the proxy never let in.</summary>
   internal Task TheServiceHasGivenUpAsync(int connections) => _behavior.AwaitAsync(it => it.GivenUp >= connections, CancellationToken.None, WaitTimeout.Seconds(60));

   async Task AcceptUntilDisposedAsync()
   {
      var connections = new List<Task>();
      try
      {
         while(true) connections.Add(HaveAsync(await _listener.AcceptSocketAsync(_disposing.Token)));
      }
      catch(OperationCanceledException) when(_disposing.IsCancellationRequested) {}

      await Task.WhenAll(connections);
   }

   ///<summary>Forwards what the service sends over <paramref name="accepted"/> to the server, on a connection of its own, and what the server<br/>
   /// answers back, as its <see cref="Behavior"/> lets it, until either ends its connection, or the proxy ends both.</summary>
   async Task HaveAsync(Socket accepted)
   {
      await using var service = new NetworkStream(accepted, ownsSocket: true);
      using var server = new TcpClient();
      await ForwardUntilEitherEndsAsync(service, server);
   }

   async Task ForwardUntilEitherEndsAsync(NetworkStream service, TcpClient server)
   {
      var number = _behavior.Update(it =>
      {
         it.Open++;
         return it.Had++;
      });
      var letIn = false;
      using var ending = CancellationTokenSource.CreateLinkedTokenSource(_disposing.Token);
      var fromTheService = Channel.CreateUnbounded<byte[]>();
      var theServiceEndsIt = ReceiveUntilItEndsAsync(service, fromTheService.Writer, ending.Token);
      var forwarding = ForwardAsync();

      await Task.WhenAny(theServiceEndsIt, forwarding, _behavior.AwaitAsync(it => it.Ends(number), ending.Token, WaitTimeout.Infinite));

      _behavior.Update(it =>
      {
         it.Open--;
         if(theServiceEndsIt.IsCompleted && !letIn) it.GivenUp++;
      });
      await ending.CancelAsync();
      await Task.WhenAll(theServiceEndsIt, forwarding).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

      async Task ForwardAsync()
      {
         await _behavior.AwaitAsync(it => it.LetsIn(number), ending.Token, WaitTimeout.Infinite);
         letIn = true;
         await server.ConnectAsync(_server.Host, _server.Port, ending.Token);
         var fromTheServer = Channel.CreateUnbounded<byte[]>();
         var theServerEndsIt = ReceiveUntilItEndsAsync(server.GetStream(), fromTheServer.Writer, ending.Token);
         await Task.WhenAny(SendAsync(fromTheService.Reader, server.GetStream(), ending.Token), SendAsync(fromTheServer.Reader, service, ending.Token));
         await ending.CancelAsync();
         await theServerEndsIt;
      }
   }

   ///<summary>Hands on to <paramref name="received"/> what comes over <paramref name="connection"/>, until its other end ends it.</summary>
   static async Task ReceiveUntilItEndsAsync(NetworkStream connection, ChannelWriter<byte[]> received, CancellationToken cancellation)
   {
      var buffer = new byte[64 * 1024];
      try
      {
         while(await connection.ReadAsync(buffer, cancellation) is var count and not 0) received.TryWrite(buffer[..count]);
      }
      catch(Exception ended) when(ended is IOException or OperationCanceledException or ObjectDisposedException) {}

      received.Complete();
   }

   ///<summary>Sends what <paramref name="received"/> holds on over <paramref name="connection"/> while the proxy answers, until there is no more.</summary>
   async Task SendAsync(ChannelReader<byte[]> received, NetworkStream connection, CancellationToken cancellation)
   {
      await foreach(var bytes in received.ReadAllAsync(cancellation))
      {
         await _behavior.AwaitAsync(it => it.Answers, cancellation, WaitTimeout.Infinite);
         await connection.WriteAsync(bytes, cancellation);
      }
   }

   public async ValueTask DisposeAsync()
   {
      await _disposing.CancelAsync();
      await _accepting;
      _listener.Dispose();
      _disposing.Dispose();
   }

   ///<summary>What the proxy does with the connections it has, and how many it has had.</summary>
   sealed class Behavior
   {
      internal required bool Answers { get; set; }

      ///<summary>It ends each connection but the first made before as many as this, and lets no other in: 0 until it is told to.</summary>
      internal int EndsThoseBefore { get; set; }

      ///<summary>How many connections it has had.</summary>
      internal int Had { get; set; }

      ///<summary>How many it has now.</summary>
      internal int Open { get; set; }

      ///<summary>How many the service ended that it never let in.</summary>
      internal int GivenUp { get; set; }

      internal bool LetsIn(int number) => Answers && (EndsThoseBefore == 0 || number == 0);
      internal bool Ends(int number) => number != 0 && number < EndsThoseBefore;
   }
}
