using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Compze.DbPool.Service._private.Listening;
using Compze.Threading.ResourceAccess;

namespace Compze.DbPool.Service.InternalSpecifications.Network;

///<summary>A TCP proxy between this process's pools and a DbPool service, as a network between them: it forwards each connection to the<br/>
/// service, and can be told to lose the answers to requests, or to stop answering, as a network or a service in trouble would. The pools<br/>
/// reach the service through it at its <see cref="Address"/>.</summary>
sealed class AProxyInFrontOfTheService : IAsyncDisposable
{
   readonly TcpListener _listener = TcpListener.StartNew(new IPEndPoint(IPAddress.Loopback, 0));
   readonly IPEndPoint _service;
   readonly IThreadShared<Connections> _connections = IThreadShared.New(new Connections());
   readonly CancellationTokenSource _endingEveryConnection = new();
   CancellationTokenSource _stoppingToAccept = new();
   Task _accepting;

   internal AProxyInFrontOfTheService(IPEndPoint service)
   {
      _service = service;
      _accepting = Task.Run(AcceptUntilItStopsAnsweringAsync);
   }

   internal IPEndPoint Address => (IPEndPoint)_listener.LocalEndpoint;

   ///<summary>How many answers it has lost.</summary>
   internal int AnswersLost => _connections.Locked(it => it.AnswersLost);

   ///<summary>From now on, it loses the answer of every other connection, starting with the next, or the one after the last it lost: it forwards<br/>
   /// the request to the service, takes the service's answer, and ends the connection to the pool without it. It keeps its connection to the<br/>
   /// service open, as a network that lost the pool's end of it, until <see cref="EndsTheConnectionsWhoseAnswersItLost"/>.</summary>
   internal void LosesEveryOtherAnswer() => _connections.Locked(it => it.LosingEveryOtherAnswer = true);

   ///<summary>From now on, it loses no answer, until <see cref="LosesEveryOtherAnswer"/> again.</summary>
   internal void StopsLosingAnswers() => _connections.Locked(it => it.LosingEveryOtherAnswer = false);

   ///<summary>Ends its connections to the service whose answers it lost, so far and from now on.</summary>
   internal void EndsTheConnectionsWhoseAnswersItLost() => _connections.Locked(it => it.ConnectionsWhoseAnswersWereLostEnd.TrySetResult());

   ///<summary>From now on, it answers nothing, as a service that hangs: it accepts no more connections, so that each waits, connected, in its<br/>
   /// listening socket's queue, its request unread. Needs no thread-pool thread meanwhile.</summary>
   internal async Task StopsAnsweringAsync()
   {
      await _stoppingToAccept.CancelAsync();
      await _accepting;
   }

   ///<summary>Answers again, after <see cref="StopsAnsweringAsync"/>: it accepts the connections that waited, and forwards them.</summary>
   internal void AnswersAgain()
   {
      _stoppingToAccept.Dispose();
      _stoppingToAccept = new CancellationTokenSource();
      _accepting = Task.Run(AcceptUntilItStopsAnsweringAsync);
   }

   async Task AcceptUntilItStopsAnsweringAsync()
   {
      try
      {
         while(true)
         {
            if(await TheNextConnectionAsync() is not {} pool) continue;
            _connections.Locked(it => it.Forwarding.Add(ForwardAsync(pool, it.LosesTheAnswerOfTheNext())));
         }
      }
      catch(OperationCanceledException) when(_stoppingToAccept.IsCancellationRequested) {}
   }

   ///<summary>The next connection of a pool, or null when the pool reset it while it waited to be accepted, as a pool does with a request it<br/>
   /// gave up on while the proxy answered nothing: on Windows, accepting it then fails, as the service's listener knows too.</summary>
   async Task<Socket?> TheNextConnectionAsync()
   {
      try
      {
         return await _listener.AcceptSocketAsync(_stoppingToAccept.Token);
      }
      catch(SocketException reset) when(reset.SocketErrorCode == SocketError.ConnectionReset)
      {
         return null;
      }
   }

   ///<summary>Forwards the pool's request to the service, and the service's answer to the pool, unless <paramref name="losesTheAnswer"/>: each<br/>
   /// a message of the DbPool service's protocol, its length in 4 bytes, big-endian, then that many bytes. Once the answer is forwarded, it<br/>
   /// keeps both connections open until either end ends its own, as a connection that holds a pool open stays open, and then ends the<br/>
   /// other: its connection to the service as the pools' client does, by aborting it.</summary>
   async Task ForwardAsync(Socket pool, bool losesTheAnswer)
   {
      await using var poolsConnection = new NetworkStream(pool, ownsSocket: true);
      using var service = new Socket(SocketType.Stream, ProtocolType.Tcp);
      service.LingerState = new LingerOption(enable: true, seconds: 0);
      await service.ConnectAsync(_service);
      //A stream that owned the socket would shut it down as it is disposed, which ends the connection in the usual way, not by the abort.
      await using var servicesConnection = new NetworkStream(service, ownsSocket: false);
      try
      {
         await servicesConnection.WriteAsync(await TheMessageFromAsync(poolsConnection));
         var answer = await TheMessageFromAsync(servicesConnection);
         if(losesTheAnswer)
         {
            var connectionsWhoseAnswersWereLostEnd = _connections.Locked(it =>
            {
               it.AnswersLost++;
               return it.ConnectionsWhoseAnswersWereLostEnd.Task;
            });
            pool.Shutdown(SocketShutdown.Both); //Ends the connection to the pool, without the answer.
            await Task.WhenAny(connectionsWhoseAnswersWereLostEnd, EveryConnectionEnds());
         } else
         {
            await poolsConnection.WriteAsync(answer);
            await Task.WhenAny(TheEndOfAsync(poolsConnection), TheEndOfAsync(servicesConnection), EveryConnectionEnds());
         }
      }
      catch(IOException) //A pool that gave up waiting, as while the proxy didn't answer, ended its connection: it gets no answer.
      {
      }
   }

   ///<summary>Completes as the proxy is disposed, and ends every connection it forwards.</summary>
   Task EveryConnectionEnds() => Task.Delay(Timeout.Infinite, _endingEveryConnection.Token);

   ///<summary>Completes as <paramref name="connection"/> ends, at the other end or as the proxy disposes it.</summary>
   static async Task TheEndOfAsync(Stream connection)
   {
      var anyBytes = new byte[1];
      try
      {
         while(await connection.ReadAsync(anyBytes) != 0) {}
      }
      catch(Exception ended) when(ended is IOException or ObjectDisposedException) //Reset by the other end, or disposed here once the other connection ended.
      {
      }
   }

   ///<summary>The next message <paramref name="from"/> sends, its length included.</summary>
   static async Task<byte[]> TheMessageFromAsync(Stream from)
   {
      var length = new byte[sizeof(int)];
      await from.ReadExactlyAsync(length);
      var message = new byte[sizeof(int) + BinaryPrimitives.ReadInt32BigEndian(length)];
      length.CopyTo(message, 0);
      await from.ReadExactlyAsync(message.AsMemory(sizeof(int)));
      return message;
   }

   public async ValueTask DisposeAsync()
   {
      await StopsAnsweringAsync();
      _listener.Dispose();
      await _endingEveryConnection.CancelAsync();
      await Task.WhenAll(_connections.Locked(it => it.Forwarding.ToList()));
      _stoppingToAccept.Dispose();
      _endingEveryConnection.Dispose();
   }

   ///<summary>The connections it forwards, and which answers it loses.</summary>
   sealed class Connections
   {
      int _sinceItStartedLosing;

      internal List<Task> Forwarding { get; } = [];
      internal bool LosingEveryOtherAnswer { get; set; }
      internal int AnswersLost { get; set; }
      internal TaskCompletionSource ConnectionsWhoseAnswersWereLostEnd { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

      internal bool LosesTheAnswerOfTheNext() => LosingEveryOtherAnswer && _sinceItStartedLosing++ % 2 == 0;
   }
}
