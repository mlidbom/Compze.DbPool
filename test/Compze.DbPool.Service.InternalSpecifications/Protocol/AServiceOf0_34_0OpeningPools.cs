using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Compze.DbPool.Service._private.Listening;

namespace Compze.DbPool.Service.InternalSpecifications.Protocol;

///<summary>A DbPool service of 0.34.0-alpha, as far as the opening of a pool goes: it answers each request as such a service answered an<br/>
/// <c>OpenPool</c>, saying nothing of how the pool's databases commit, as it knew nothing of it, and holds the connection open until the client<br/>
/// ends it. The pools reach it at its <see cref="Address"/>.</summary>
sealed class AServiceOf0_34_0OpeningPools : IAsyncDisposable
{
   static readonly byte[] PoolOpenedAsThatServiceAnsweredIt = """{"WhyRefused":null}"""u8.ToArray();

   readonly TcpListener _listener = TcpListener.StartNew(new IPEndPoint(IPAddress.Loopback, 0));
   readonly CancellationTokenSource _stopping = new();
   readonly Task _accepting;

   internal AServiceOf0_34_0OpeningPools() => _accepting = Task.Run(AcceptUntilStoppedAsync);

   internal IPEndPoint Address => (IPEndPoint)_listener.LocalEndpoint;

   async Task AcceptUntilStoppedAsync()
   {
      var answering = new List<Task>();
      try
      {
         while(true) answering.Add(AnswerAsync(await _listener.AcceptTcpClientAsync(_stopping.Token)));
      }
      catch(OperationCanceledException) when(_stopping.IsCancellationRequested) //How the loop is told that the service stops.
      {
      }

      await Task.WhenAll(answering);
   }

   async Task AnswerAsync(TcpClient client)
   {
      using var _ = client;
      try
      {
         var stream = client.GetStream();
         var length = new byte[sizeof(int)];
         await stream.ReadExactlyAsync(length, _stopping.Token);
         await stream.ReadExactlyAsync(new byte[BinaryPrimitives.ReadInt32BigEndian(length)], _stopping.Token);
         var answer = new byte[sizeof(int) + PoolOpenedAsThatServiceAnsweredIt.Length];
         BinaryPrimitives.WriteInt32BigEndian(answer, PoolOpenedAsThatServiceAnsweredIt.Length);
         PoolOpenedAsThatServiceAnsweredIt.CopyTo(answer, sizeof(int));
         await stream.WriteAsync(answer, _stopping.Token);
         while(await stream.ReadAsync(new byte[1], _stopping.Token) != 0) {}
      }
      catch(Exception ended) when(ended is IOException or OperationCanceledException) //The client ended the connection, or the service stops.
      {
      }
   }

   public async ValueTask DisposeAsync()
   {
      await _stopping.CancelAsync();
      _listener.Dispose();
      await _accepting;
      _stopping.Dispose();
   }
}
