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

if(args is ["no-service", ..])
{
   // What a pool throws where no service runs, with thousands of ports free.
   Console.WriteLine($"== {string.Join(" ", args[1..])}: localhost is {string.Join(", ", Dns.GetHostAddresses("localhost").Select(it => it.ToString()))}");
   var addresses = new[] { "127.0.0.1:7531", "localhost:7531", "no-such-machine.invalid:7531", "[2001:db8::1]:7531", "192.0.2.1:7531" };
   foreach(var address in addresses) WhatAPoolThrows(address, "synchronous", pool => pool.GetDatabase("measured").OpenConnection().Dispose());
   using var anotherProgram = Listener.At(service);
   WhatAPoolThrows("127.0.0.1:7531", "where another program answers, synchronous", pool => pool.GetDatabase("measured").OpenConnection().Dispose());
   return;
}

if(args is ["found", var serviceProgram])
{
   // What a pool throws once its process has found the service, when the service then stops, and when no port is free for it.
   Console.WriteLine("== The process has found its service");
   using var stopping = StartService(7541);
   using var running = StartService(7542);
   WhatAPoolThrows("127.0.0.1:7541", "as the process finds the service", pool => pool.GetDatabase("measured").OpenConnection().Dispose());
   WhatAPoolThrows("127.0.0.1:7542", "as the process finds the service", pool => pool.GetDatabase("measured").OpenConnection().Dispose());
   stopping.Kill();
   stopping.WaitForExit();
   var held = new List<Socket>();
   var used = 0;
   while(true)
   {
      var once = new List<Socket>();
      if(TryConnect(new IPEndPoint(IPAddress.Loopback, 7542), once) is not null) break;
      used++;
      if(OperatingSystem.IsWindows())
      {
         once[0].Shutdown(SocketShutdown.Send); //Its port then waits out the close, which costs only the connections to this address.
         while(once[0].Receive(new byte[16]) != 0) {}
         once[0].Dispose();
      } else held.AddRange(once); //Linux hands such a port out again after a second.
   }
   Console.WriteLine($"  {used} connections used up the ports for 127.0.0.1:7542");
   var stopped = NewPool("127.0.0.1:7541");
   var withoutPorts = NewPool("127.0.0.1:7542");
   var ended = new[] { ("whose service has stopped", stopped), ("with no free port for its service", withoutPorts) }.Select(it => Task.Factory.StartNew(() =>
   {
      var startedAt = Stopwatch.GetTimestamp();
      try { it.Item2.GetDatabase("measured").OpenConnection().Dispose(); return "reserved"; }
      catch(Exception thrown) { return $"  a pool {it.Item1}, after {Stopwatch.GetElapsedTime(startedAt).TotalSeconds:0.00} seconds: {thrown.GetType().Name}: {thrown.Message}"; }
   }, TaskCreationOptions.LongRunning)).ToArray();
   Task.WaitAll(ended);
   foreach(var one in ended) Console.WriteLine(one.Result);
   running.Kill();
   GC.KeepAlive(held);
   return;

   static IDbPool NewPool(string address)
   {
      AppContext.SetData("Compze.DbPool.Service", address);
      return IDbPool.NewPgSql(TimeSpan.FromMinutes(1));
   }

   Process StartService(int port)
   {
      var configuration = Path.GetFullPath($"service-{port}.json");
      var addressFile = Path.GetFullPath($"service-{port}.address");
      File.WriteAllText(configuration, $$"""{ "ListenOn": "127.0.0.1", "Port": {{port}} }""");
      var process = Process.Start(new ProcessStartInfo("dotnet", [serviceProgram, "run", "--configuration", configuration, "--address-file", addressFile]) { RedirectStandardOutput = true }) ?? throw new InvalidOperationException("The service didn't start.");
      process.OutputDataReceived += (_, _) => {};
      process.BeginOutputReadLine();
      for(var wait = 0; !File.Exists(addressFile); wait++)
      {
         if(wait > 300 || process.HasExited) throw new InvalidOperationException("The service didn't start.");
         Thread.Sleep(100);
      }
      return process;
   }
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
   Console.WriteLine($"  a pool whose service is at {address}, {how}, after {took.TotalSeconds:0.00} seconds: {(thrown is null ? "reserved" : $"{thrown.GetType().Name}: {thrown.Message}")}");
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
