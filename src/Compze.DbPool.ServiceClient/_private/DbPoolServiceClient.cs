using System.Diagnostics;
using System.Net.Sockets;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._private.Connecting;
using Compze.Threading.Tasks;
using Compze.Threading.ResourceAccess;

namespace Compze.DbPool.ServiceClient._private;

///<summary>This process's client of the DbPool service at one address: one for each such address, shared by every pool in the process, for<br/>
/// as long as the process lives. Each request goes over a connection of its own, which carries the request and the service's answer<br/>
/// (<see cref="DbPoolServiceWire"/>). The connection that opened a pool then holds the pool open, for as long as the pool keeps it.</summary>
///<remarks>Until the process has had an answer from the service, a request tells at once when what it met means that no service was found: when<br/>
/// its machine's name doesn't resolve, every address of the machine refused the connection, or what answers is no DbPool service of this<br/>
/// version. No other failure shows whether the service runs: a request then tells what happened once it has tried for<br/>
/// <see cref="PatienceWhileFindingTheService"/>, or once what accepted its connection has given no answer for<br/>
/// <see cref="DbPoolServiceWire.PatienceForAnAnswer"/>. Once the process has had an answer, an exchange that fails, as when the service<br/>
/// restarts, is made again until the service has been unreachable for <see cref="PatienceWithAnUnreachableService"/>: making a request twice<br/>
/// has the effect of making it once.</remarks>
///<remarks>The synchronous <see cref="Exchange{TAnswer}"/> needs no thread-pool thread, as a pool's reservations are synchronous, as<br/>
/// <see cref="IReservedDatabase.OpenConnection"/> is, and a test's first may be made while the other tests keep every thread-pool<br/>
/// thread busy: it connects with <see cref="BlockingConnect"/>, and reads and writes the blocking socket, whose own timeouts end a wait for<br/>
/// the service. A request is no part of a transaction of its caller's, such as the one a test's first reservation may run in: the<br/>
/// connection enlists in none.</remarks>
sealed class DbPoolServiceClient
{
   ///<summary>How long a request waits for the service to be reachable again, once the process has found it, before it gives up: long<br/>
   /// enough for the service to restart.</summary>
   static readonly TimeSpan PatienceWithAnUnreachableService = TimeSpan.FromSeconds(30);

   ///<summary>How long the process's first request may take to find the service: a service that doesn't run is told at once, whatever a<br/>
   /// reservation would wait for a database.</summary>
   static readonly TimeSpan PatienceWhileFindingTheService = TimeSpan.FromSeconds(5);

   static readonly TimeSpan PauseBeforeTryingAgain = TimeSpan.FromMilliseconds(200);

   static readonly IThreadShared<Dictionary<DbPoolServiceAddress, DbPoolServiceClient>> ClientsOfThisProcess = IThreadShared.New(new Dictionary<DbPoolServiceAddress, DbPoolServiceClient>());

   ///<summary>The client of the service <paramref name="service"/> names.</summary>
   internal static DbPoolServiceClient Of(ConfiguredDbPoolService service) => ClientsOfThisProcess.Locked(clients =>
   {
      if(!clients.TryGetValue(service.Address, out var client))
         clients[service.Address] = client = new DbPoolServiceClient(service, INetwork.OperatingSystem);
      return client;
   });

   readonly DbPoolServiceAddress _service;
   readonly INetwork _network;

   ///<summary>Where the address comes from, for a message to name: see <see cref="ConfiguredDbPoolService.WhereItComesFrom"/>.</summary>
   readonly string _whereTheAddressComesFrom;

   readonly IThreadShared<WhatTheProcessKnowsOfTheService> _known = IThreadShared.New(new WhatTheProcessKnowsOfTheService());

   ///<summary>A client of <paramref name="service"/> that connects over <paramref name="network"/>. The pools of the process share the one that<br/>
   /// <see cref="Of"/> returns: a specification that needs a network of its own creates one for itself.</summary>
   internal DbPoolServiceClient(ConfiguredDbPoolService service, INetwork network)
   {
      _service = service.Address;
      _network = network;
      _whereTheAddressComesFrom = service.WhereItComesFrom;
   }

   ///<summary>Makes <paramref name="request"/> of the service and returns its answer, once the service didn't refuse: throws<br/>
   /// <see cref="DbPoolServiceRefusedException"/> when it did, <see cref="DbPoolServiceNotFoundException"/> when the process looked for the<br/>
   /// service for the first time and found none, and <see cref="DbPoolServiceUnreachableException"/> when it couldn't learn whether the service<br/>
   /// runs, or when the service it had found stayed unreachable too long.</summary>
   internal TAnswer Exchange<TAnswer>(RequestAnsweredWith<TAnswer> request, CancellationToken cancellationToken) where TAnswer : AnswerOfTheDbPoolService
   {
      var answered = ExchangeKeepingTheConnection(request, cancellationToken);
      answered.Connection.Dispose();
      return answered.Answer;
   }

   ///<summary><see cref="Exchange{TAnswer}"/>, for a caller that awaits it: no thread waits while the request crosses the network, nor while<br/>
   /// the service makes it wait.</summary>
   internal async Task<TAnswer> ExchangeAsync<TAnswer>(RequestAnsweredWith<TAnswer> request, CancellationToken cancellationToken) where TAnswer : AnswerOfTheDbPoolService
   {
      var answered = await ExchangeKeepingTheConnectionAsync(request, cancellationToken).caf();
      await answered.Connection.DisposeAsync().caf();
      return answered.Answer;
   }

   ///<summary>Opens a pool at the service with <paramref name="request"/>, as <see cref="Exchange{TAnswer}"/> would, and returns the connection<br/>
   /// the request came over: the service holds the pool open until it ends (<see cref="OpenPool"/>). Throws<br/>
   /// <see cref="NotSupportedException"/> when the service didn't confirm the commit durability the request asked for.</summary>
   internal ConnectionToTheService OpenPool(OpenPool request, CancellationToken cancellationToken) =>
      StillOpen(WithTheDurabilityConfirmed(ExchangeKeepingTheConnection(request, cancellationToken), request), cancellationToken);

   ///<summary><see cref="OpenPool"/>, for a caller that awaits it.</summary>
   internal async Task<ConnectionToTheService> OpenPoolAsync(OpenPool request, CancellationToken cancellationToken) =>
      StillOpen(WithTheDurabilityConfirmed(await ExchangeKeepingTheConnectionAsync(request, cancellationToken).caf(), request), cancellationToken);

   ///<summary>The connection <paramref name="opened"/> came over, once the service confirmed that the pool's databases commit as<br/>
   /// <paramref name="request"/> asked. A service through 0.34.0-alpha ignores the durability, and confirms none: it lends every pool's<br/>
   /// databases as their server commits, which is all a pool asking for <see cref="CommitDurability.Fastest"/> may get, and nothing else.</summary>
   ConnectionToTheService WithTheDurabilityConfirmed(AnswerAndItsConnection<PoolOpened> opened, OpenPool request)
   {
      if(request.Durability == CommitDurability.Fastest || opened.Answer.Durability == request.Durability) return opened.Connection;
      opened.Connection.Dispose();
      throw new NotSupportedException($"The DbPool service at {_service} didn't confirm that the pool's databases commit {request.Durability}, as the pool asked: it is of a version before 0.35.0-alpha, which lends every pool's databases as their server commits. Upgrade the service, or create the pool with CommitDurability.Fastest.");
   }

   ///<summary><paramref name="connection"/>, unless <paramref name="cancellationToken"/> was cancelled as the answer came: the cancellation may have<br/>
   /// ended the connection, and the service then takes the pool back.</summary>
   static ConnectionToTheService StillOpen(ConnectionToTheService connection, CancellationToken cancellationToken)
   {
      if(cancellationToken.IsCancellationRequested) connection.Dispose();
      cancellationToken.ThrowIfCancellationRequested();
      return connection;
   }

   AnswerAndItsConnection<TAnswer> ExchangeKeepingTheConnection<TAnswer>(RequestAnsweredWith<TAnswer> request, CancellationToken cancellationToken) where TAnswer : AnswerOfTheDbPoolService
   {
      var attempts = new Attempts(this);
      while(true)
      {
         cancellationToken.ThrowIfCancellationRequested();
         try
         {
            return Answered(ExchangeOnce(request, attempts.Start(), cancellationToken));
         }
         catch(ExchangeFailedException failed) when(!cancellationToken.IsCancellationRequested)
         {
            attempts.Failed(failed);
            Thread.Sleep(PauseBeforeTryingAgain);
         }
      }
   }

   async Task<AnswerAndItsConnection<TAnswer>> ExchangeKeepingTheConnectionAsync<TAnswer>(RequestAnsweredWith<TAnswer> request, CancellationToken cancellationToken) where TAnswer : AnswerOfTheDbPoolService
   {
      var attempts = new Attempts(this);
      while(true)
      {
         cancellationToken.ThrowIfCancellationRequested();
         try
         {
            return Answered(await ExchangeOnceAsync(request, attempts.Start(), cancellationToken).caf());
         }
         catch(ExchangeFailedException failed) when(!cancellationToken.IsCancellationRequested)
         {
            attempts.Failed(failed);
            await Task.Delay(PauseBeforeTryingAgain, cancellationToken).caf();
         }
      }
   }

   ///<summary><paramref name="answered"/>, once the service didn't refuse: a refused request holds nothing open, so its connection is ended.</summary>
   AnswerAndItsConnection<TAnswer> Answered<TAnswer>(AnswerAndItsConnection<TAnswer> answered) where TAnswer : AnswerOfTheDbPoolService
   {
      _known.Locked(it => it.ServiceWasFound = true);
      if(answered.Answer.WhyRefused != null) answered.Connection.Dispose();
      answered.Answer.AssertNotRefused();
      return answered;
   }

   AnswerAndItsConnection<TAnswer> ExchangeOnce<TAnswer>(RequestAnsweredWith<TAnswer> request, TimeSpan patienceForTheConnect, CancellationToken cancellationToken) where TAnswer : AnswerOfTheDbPoolService
   {
      var connection = Connected(patienceForTheConnect, cancellationToken);
      try
      {
         return new AnswerAndItsConnection<TAnswer>(ExchangeOver(connection, request, cancellationToken), connection);
      }
      catch
      {
         connection.Dispose();
         throw;
      }
   }

   TAnswer ExchangeOver<TAnswer>(ConnectionToTheService connection, RequestAnsweredWith<TAnswer> request, CancellationToken cancellationToken) where TAnswer : AnswerOfTheDbPoolService
   {
      using var cancellation = cancellationToken.Register(connection.Dispose); //Ends a blocking read or write, which no cancellation token reaches.
      try
      {
         var wire = new DbPoolServiceWire(connection.Stream);
         wire.Write(request);
         return wire.ReadAnswer<TAnswer>();
      }
      catch(Exception exchangeEnded) when(exchangeEnded is IOException or ObjectDisposedException)
      {
         cancellationToken.ThrowIfCancellationRequested();
         throw TheAnswerWasLost(exchangeEnded);
      }
      catch(UnreadableDbPoolServiceMessageException unreadable)
      {
         throw TheAnswerWasUnreadable(unreadable);
      }
   }

   async Task<AnswerAndItsConnection<TAnswer>> ExchangeOnceAsync<TAnswer>(RequestAnsweredWith<TAnswer> request, TimeSpan patienceForTheConnect, CancellationToken cancellationToken) where TAnswer : AnswerOfTheDbPoolService
   {
      //The connect is a blocking one: it waits on a thread of its own, so that the caller's thread is free meanwhile.
      var connection = await Task.RunOnDedicatedThreadAsync(() => Connected(patienceForTheConnect, cancellationToken)).caf();
      try
      {
         return new AnswerAndItsConnection<TAnswer>(await ExchangeOverAsync(connection, request, cancellationToken).caf(), connection);
      }
      catch
      {
         await connection.DisposeAsync().caf();
         throw;
      }
   }

   async Task<TAnswer> ExchangeOverAsync<TAnswer>(ConnectionToTheService connection, RequestAnsweredWith<TAnswer> request, CancellationToken cancellationToken) where TAnswer : AnswerOfTheDbPoolService
   {
      using var patienceForTheAnswer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      patienceForTheAnswer.CancelAfter(DbPoolServiceWire.PatienceForAnAnswer);
      try
      {
         var wire = new DbPoolServiceWire(connection.Stream);
         await wire.WriteAsync(request, patienceForTheAnswer.Token).caf();
         return await wire.ReadAnswerAsync<TAnswer>(patienceForTheAnswer.Token).caf();
      }
      catch(OperationCanceledException timedOut)
      {
         cancellationToken.ThrowIfCancellationRequested();
         throw TheAnswerWasLost(timedOut);
      }
      catch(IOException exchangeEnded)
      {
         cancellationToken.ThrowIfCancellationRequested();
         throw TheAnswerWasLost(exchangeEnded);
      }
      catch(UnreadableDbPoolServiceMessageException unreadable)
      {
         throw TheAnswerWasUnreadable(unreadable);
      }
   }

   ///<summary>A connection to the service over a blocking socket, whose reads and writes give up after<br/>
   /// <see cref="DbPoolServiceWire.PatienceForAnAnswer"/>: the operating system's own timeouts, which need no thread-pool thread to fire.</summary>
   ConnectionToTheService Connected(TimeSpan patience, CancellationToken cancellationToken)
   {
      Socket socket;
      try
      {
         socket = BlockingConnect.To(_network, _service.EndPoint, patience, cancellationToken);
      }
      catch(ConnectFailedException failed)
      {
         throw failed.FoundNoService
                  ? new ExchangeFailedException(ExchangeFailedException.Failure.FoundNoService, $"connecting to {ServiceAddress}, {_whereTheAddressComesFrom}, failed. {failed.Message}", failed)
                  : new ExchangeFailedException(ExchangeFailedException.Failure.TheConnect, $"connecting to {ServiceAddress}, {_whereTheAddressComesFrom}, didn't succeed within {patience.TotalSeconds:0.#} seconds. {failed.Message}", failed);
      }

      socket.NoDelay = true;
      socket.ReceiveTimeout = socket.SendTimeout = (int)DbPoolServiceWire.PatienceForAnAnswer.TotalMilliseconds;
      return new ConnectionToTheService(socket);
   }

   ExchangeFailedException TheAnswerWasLost(Exception cause) =>
      new(ExchangeFailedException.Failure.TheAnswerWasLost,
          IsATimeout(cause)
             ? $"the connection to {ServiceAddress}, {_whereTheAddressComesFrom}, was made and the request sent, but no answer came within {DbPoolServiceWire.PatienceForAnAnswer.TotalSeconds} seconds."
             : $"the connection to {ServiceAddress}, {_whereTheAddressComesFrom}, ended before an answer came: {cause.Message}",
          cause);

   static bool IsATimeout(Exception cause) => cause is OperationCanceledException || cause.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut };

   ExchangeFailedException TheAnswerWasUnreadable(UnreadableDbPoolServiceMessageException unreadable) =>
      new(ExchangeFailedException.Failure.FoundNoService,
          $"what answers at {ServiceAddress}, {_whereTheAddressComesFrom}, answered as no DbPool service of this version: {unreadable.Message} It may be a DbPool service older than this client, which speaks another protocol, or another program.",
          unreadable);

   ///<summary>The address of the service as <see cref="DbPoolServiceAddress.Parse"/> reads it, such as <c>192.168.0.11:7531</c>, for a message to<br/>
   /// name.</summary>
   internal string ServiceAddress => _service.ToString();

   ///<summary>How to start a DbPool service, for when none runs, which this process can't know: first the one installed on this machine, when the<br/>
   /// service's address is of this machine and a service is installed here (<see cref="InstalledDbPoolService"/>).</summary>
   string HowToStartAServiceIfNoneRuns
   {
      get
      {
         var installedHere = _service.IsOfThisMachine && InstalledDbPoolService.HowToStartTheOneOnThisMachine() is {} howToStartTheInstalledOne ? $"{howToStartTheInstalledOne} " : "";
         return $"The PostgreSQL, MySQL and SQL Server pools reserve their databases from a DbPool service. {installedHere}If no DbPool service runs, start one on this machine, as the .NET tool Compze.DbPool.Service does with 'compze-dbpool-service run'. "
              + $"If one runs elsewhere, name its machine and port, such as '192.168.0.11:7531', in the test project's build property {DbPoolServiceProjectSetting.Name}.";
      }
   }

   ///<summary>What the process knows of the service: whether it has had an answer from it, after which a request waits for a service that<br/>
   /// restarts.</summary>
   sealed class WhatTheProcessKnowsOfTheService
   {
      internal bool ServiceWasFound { get; set; }
   }

   ///<summary>The attempts of one request, and how long they may go on: until the process has found the service, for<br/>
   /// <see cref="PatienceWhileFindingTheService"/> from the request's start; once it has, until the service has been unreachable for<br/>
   /// <see cref="PatienceWithAnUnreachableService"/>, from the start of the first attempt that failed.</summary>
   sealed class Attempts
   {
      readonly DbPoolServiceClient _client;
      readonly bool _isASearchForTheService;
      readonly long _requestStartedAt = Stopwatch.GetTimestamp();
      long _attemptStartedAt;
      long? _unreachableSince;

      ///<summary>How long the connect of the attempt under way may wait.</summary>
      TimeSpan _patienceOfTheAttempt;

      ///<summary>The failure that made the service unreachable, once the process had found it.</summary>
      ExchangeFailedException? _firstFailure;

      ///<summary>The last failure that shows how the exchange fails: see <see cref="WhatShowsHowItFails"/>.</summary>
      ExchangeFailedException? _lastFailure;

      internal Attempts(DbPoolServiceClient client)
      {
         _client = client;
         _isASearchForTheService = !client._known.Locked(it => it.ServiceWasFound);
      }

      ///<summary>Starts an attempt: returns how long its connect may wait for the service to answer, what is left of the request's patience.</summary>
      internal TimeSpan Start()
      {
         _attemptStartedAt = Stopwatch.GetTimestamp();
         return _patienceOfTheAttempt = _isASearchForTheService ? Left(PatienceWhileFindingTheService, _requestStartedAt)
                                        : _unreachableSince is {} since ? Left(PatienceWithAnUnreachableService, since)
                                        : PatienceWithAnUnreachableService;
      }

      static TimeSpan Left(TimeSpan patience, long since) => patience - Stopwatch.GetElapsedTime(since) is var left && left > TimeSpan.Zero ? left : TimeSpan.Zero;

      ///<summary><paramref name="failed"/>, unless its connect had too little time to be answered, or refused, as the last attempt's may have: then<br/>
      /// the failure of the attempt before it, if any.</summary>
      ExchangeFailedException WhatShowsHowItFails(ExchangeFailedException failed) =>
         failed.WhatFailed == ExchangeFailedException.Failure.TheConnect && _patienceOfTheAttempt < BlockingConnect.LongEnoughForAnAnswer ? _lastFailure ?? failed : failed;

      ///<summary>Notes that the attempt failed with <paramref name="failed"/>: throws <see cref="DbPoolServiceNotFoundException"/> or<br/>
      /// <see cref="DbPoolServiceUnreachableException"/> when no attempt may follow it.</summary>
      internal void Failed(ExchangeFailedException failed)
      {
         var lastFailure = _lastFailure = WhatShowsHowItFails(failed);
         if(_isASearchForTheService)
         {
            if(lastFailure.WhatFailed == ExchangeFailedException.Failure.FoundNoService || Left(PatienceWhileFindingTheService, _requestStartedAt) <= PauseBeforeTryingAgain)
               throw SearchFailed(lastFailure);
         } else
         {
            var unreachableSince = _unreachableSince ??= _attemptStartedAt;
            var firstFailure = _firstFailure ??= failed;
            if(Left(PatienceWithAnUnreachableService, unreachableSince) <= PauseBeforeTryingAgain)
               throw new DbPoolServiceUnreachableException(WhyTheServiceWasLost(lastFailure, firstFailure, Stopwatch.GetElapsedTime(unreachableSince)), lastFailure);
         }

         Console.Error.WriteLine($"Compze.DbPool: an exchange with the DbPool service failed: {failed.Message} Trying again.");
      }

      ///<summary>What a request throws as <paramref name="failed"/> ends the search for the service: <see cref="DbPoolServiceNotFoundException"/> only<br/>
      /// when it means that no service was found. How to start one isn't told when something accepted the connection and gave no answer: it may<br/>
      /// be the service, too busy to answer.</summary>
      Exception SearchFailed(ExchangeFailedException failed) => failed.WhatFailed switch
      {
         ExchangeFailedException.Failure.FoundNoService   => new DbPoolServiceNotFoundException($"No DbPool service was found: {failed.Message} {_client.HowToStartAServiceIfNoneRuns}", failed),
         ExchangeFailedException.Failure.TheConnect       => new DbPoolServiceUnreachableException($"The DbPool service could not be reached: {failed.Message} That doesn't show whether a DbPool service runs there. {_client.HowToStartAServiceIfNoneRuns}", failed),
         ExchangeFailedException.Failure.TheAnswerWasLost => new DbPoolServiceUnreachableException($"No DbPool service answered: {failed.Message}", failed),
         _                                                => throw new UnreachableException($"{failed.WhatFailed} is no {nameof(ExchangeFailedException.Failure)}.")
      };

      ///<summary>Why the service the process had found was lost, <paramref name="since"/> ago: by <paramref name="first"/>, and by<br/>
      /// <paramref name="last"/> too when that failed otherwise. How to start a service isn't told when something accepts the connection now.</summary>
      string WhyTheServiceWasLost(ExchangeFailedException last, ExchangeFailedException first, TimeSpan since)
      {
         var theService = $"The DbPool service at {_client.ServiceAddress}, {_client._whereTheAddressComesFrom},";
         var howItFailed = first.Message == last.Message ? first.Message : $"{first.Message} Then {last.Message}";
         return last.WhatFailed == ExchangeFailedException.Failure.TheAnswerWasLost
                   ? $"{theService} has given no answer for {since.TotalSeconds:0} seconds: {howItFailed}"
                   : $"{theService} has been unreachable for {since.TotalSeconds:0} seconds: {howItFailed} {_client.HowToStartAServiceIfNoneRuns}";
      }
   }

   ///<summary>The service's answer to a request, and the connection that carried both, still open, which whoever takes it ends.</summary>
   sealed class AnswerAndItsConnection<TAnswer> where TAnswer : AnswerOfTheDbPoolService
   {
      internal AnswerAndItsConnection(TAnswer answer, ConnectionToTheService connection)
      {
         Answer = answer;
         Connection = connection;
      }

      internal TAnswer Answer { get; }
      internal ConnectionToTheService Connection { get; }
   }

   ///<summary>One exchange with the service failed: <see cref="Exception.Message"/> says how, as a sentence that follows a message's start.</summary>
   sealed class ExchangeFailedException : Exception
   {
      internal enum Failure
      {
         ///<summary>What the exchange met means that no DbPool service of this version was found: the machine's name doesn't resolve, every address<br/>
         /// refused the connection, or what answered is no answer of this version of the protocol.</summary>
         FoundNoService,

         ///<summary>No connection was made for as long as the connect could wait for one, which doesn't show whether a service runs.</summary>
         TheConnect,

         ///<summary>The connection ended before the whole answer came, or no answer came in time.</summary>
         TheAnswerWasLost
      }

      internal ExchangeFailedException(Failure whatFailed, string message, Exception cause) : base(message, cause) => WhatFailed = whatFailed;

      internal Failure WhatFailed { get; }
   }
}
