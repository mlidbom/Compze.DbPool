namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>No connection to the DbPool service was made. <see cref="Exception.Message"/> says, in whole sentences, what was observed: of the lookup<br/>
/// of the machine's name, or of the connects to each of its addresses.</summary>
sealed class ConnectFailedException : Exception
{
   internal ConnectFailedException(string whatWasObserved, bool foundNoService, IReadOnlyList<Exception> causes)
      : base(whatWasObserved, causes.Count > 1 ? new AggregateException(causes) : causes.SingleOrDefault()) =>
      FoundNoService = foundNoService;

   ///<summary>Whether what was observed means that no service was found: the machine's name doesn't resolve, or every address refused the connection.<br/>
   /// Any other failure doesn't show whether the service runs.</summary>
   internal bool FoundNoService { get; }
}
