using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Compze.DbPool;
using Compze.DbPool.PostgreSql;

// Temporary: measures what a connect throws, and what a pool throws, when the machine has no free port. It uses up the machine's dynamic
// ports, which the workflow has narrowed first, so it runs on GitHub's disposable runners alone.
if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") throw new InvalidOperationException("Only for a disposable GitHub runner: this uses up the machine's ports.");

var service = new IPEndPoint(IPAddress.Parse("127.0.0.1"), 7531);
var another = new IPEndPoint(IPAddress.Parse("127.0.0.1"), 7532);
Console.WriteLine($"{Environment.OSVersion}, .NET {Environment.Version}");

if(args is ["what-else"])
{
   // What else than a shortage of ports has a connect fail so, with thousands of ports free.
   foreach(var address in new[] { "[::1]:7531", "127.0.0.1:7531", "[fe80::1]:7531", "[2001:db8::1]:7531", "[::1]:0", "127.0.0.1:0", "255.255.255.255:7531" })
      Console.WriteLine($"  a connect to {address}: {Outcome(IPEndPoint.Parse(address), [])}");
   Console.WriteLine($"  localhost is {string.Join(", ", Dns.GetHostAddresses("localhost").Select(it => it.ToString()))}");
   WhatAPoolThrows("[::1]:7531", "synchronous", pool => pool.GetDatabase("measured").OpenConnection().Dispose());
   WhatAPoolThrows("localhost:7531", "synchronous", pool => pool.GetDatabase("measured").OpenConnection().Dispose());
   return;
}

using var serviceListener = Listener.At(service);
using var anotherListener = Listener.At(another);

Measure("Ports used up by open connections to the service's own address", held =>
{
   while(TryConnect(service, held) is null) {}
});

Measure("Ports used up by connections to the service's own address that the client closed (TIME_WAIT)", _ =>
{
   for(var closed = 0; closed < 5000; closed++)
   {
      var once = new List<Socket>();
      if(TryConnect(service, once) is not null) return;
      once[0].Shutdown(SocketShutdown.Send);
      while(once[0].Receive(new byte[16]) != 0) {}
      once[0].Dispose();
   }
   Console.WriteLine("  5,000 closed connections used up no ports");
});

Measure("Ports used up by listeners that the operating system picked a port for", held =>
{
   while(true)
   {
      var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
      try
      {
         socket.Bind(new IPEndPoint(IPAddress.Any, 0));
         socket.Listen();
         held.Add(socket);
      }
      catch(SocketException failed)
      {
         Console.WriteLine($"  the bind that found none: {Described(failed)}");
         socket.Dispose();
         return;
      }
   }
});

void Measure(string shortage, Action<List<Socket>> useUpThePorts)
{
   Console.WriteLine();
   Console.WriteLine($"== {shortage}");
   var held = new List<Socket>();
   try
   {
      useUpThePorts(held);
      Console.WriteLine($"  {held.Count} sockets held");
      for(var time = 1; time <= 3; time++)
         Console.WriteLine($"  a connect to the service's address, {time}: {Outcome(service, held)}");
      Console.WriteLine($"  a connect to another port of the same address: {Outcome(another, held)}");
      Console.WriteLine($"  a connect to 127.0.0.1:9, where nothing listens: {Outcome(new IPEndPoint(IPAddress.Loopback, 9), held)}");
      foreach(var address in shortage.Contains("listeners") ? [] : new[] { "127.0.0.1:7531", "localhost:7531" }) //Listeners cost the connects the same as open connections do.
      {
         useUpThePorts(held); //Again, as ports that other processes held may have come free.
         WhatAPoolThrows(address, "synchronous", pool => pool.GetDatabase("measured").OpenConnection().Dispose());
         useUpThePorts(held);
         WhatAPoolThrows(address, "asynchronous", pool => pool.GetDatabase("measured").OpenConnectionAsync().GetAwaiter().GetResult().Dispose());
      }
   }
   finally
   {
      foreach(var socket in held)
      {
         socket.LingerState = new LingerOption(true, 0);
         socket.Dispose();
      }
   }
   Thread.Sleep(2000);
}

static string Outcome(IPEndPoint address, List<Socket> held) => TryConnect(address, held) is {} failed ? Described(failed) : "connected";

static string Described(SocketException failed) => $"SocketError.{failed.SocketErrorCode}, native error {failed.NativeErrorCode}: {failed.Message}";

static SocketException? TryConnect(IPEndPoint address, List<Socket> held)
{
   var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
   try
   {
      socket.Connect(address);
      held.Add(socket);
      return null;
   }
   catch(SocketException failed)
   {
      socket.Dispose();
      return failed;
   }
}

static void WhatAPoolThrows(string address, string how, Action<IDbPool> reserve)
{
   AppContext.SetData("Compze.DbPool.Service", address);
   using var pool = IDbPool.NewPgSql(TimeSpan.FromMinutes(1));
   var writtenToStandardError = new StringWriter();
   var standardError = Console.Error;
   Console.SetError(writtenToStandardError);
   var startedAt = Stopwatch.GetTimestamp();
   Exception? thrown = null;
   try
   {
      reserve(pool);
   }
   catch(Exception failed)
   {
      thrown = failed;
   }

   var took = Stopwatch.GetElapsedTime(startedAt);
   Console.SetError(standardError);
   Console.WriteLine($"  a pool whose service is at {address}, {how}, after {took.TotalSeconds:0.00} seconds: {(thrown is null ? "reserved" : $"{thrown.GetType().Name}: {thrown.Message[..Math.Min(thrown.Message.Length, 520)]}")}");
   var lines = writtenToStandardError.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
   Console.WriteLine($"     {lines.Length} lines on standard error{(lines.Length == 0 ? "" : $", the first: {lines[0].Trim()}")}");
}

///<summary>Accepts connections until disposed, and reads each to its end, so that its client is the one that closes first. It answers a request as
/// no DbPool service does, so that a pool that gets a port ends at once.</summary>
sealed class Listener : IDisposable
{
   readonly TcpListener _listener;

   Listener(IPEndPoint at)
   {
      _listener = new TcpListener(at);
      _listener.Start(1000);
      new Thread(Accept) { IsBackground = true }.Start();
   }

   internal static Listener At(IPEndPoint at) => new(at);

   void Accept()
   {
      try
      {
         while(true) _ = ReadToTheEndAsync(_listener.AcceptSocket());
      }
      catch(SocketException) {}
   }

   static async Task ReadToTheEndAsync(Socket connection)
   {
      using(connection)
      {
         try
         {
            while(await connection.ReceiveAsync(new byte[1024]) != 0) await connection.SendAsync("HTTP/1.1 400 Bad Request\r\n\r\n"u8.ToArray());
         }
         catch(SocketException) {}
      }
   }

   public void Dispose() => _listener.Dispose();
}
