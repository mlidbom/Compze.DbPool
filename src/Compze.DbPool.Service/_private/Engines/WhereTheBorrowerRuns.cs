namespace Compze.DbPool.Service._private.Engines;

///<summary>Where the process of a pool runs, as far as the service knows and the login the pool is lent depends on it: a process on Windows on<br/>
/// the service's own machine may log in to the machine's SQL Server as its Windows account, which SQL Server checks at a fraction of what a<br/>
/// password login costs it, when the service's configuration says so: see<br/>
/// <see cref="DbPoolServiceConfiguration.MicrosoftSqlWindowsAuthenticationOnThisMachine"/>.</summary>
enum WhereTheBorrowerRuns
{
   ///<summary>On another machine, or not on Windows, or its client doesn't say, as clients through 0.27.0-alpha don't.</summary>
   ElsewhereOrUnknown,

   ///<summary>On Windows, on the service's own machine.</summary>
   OnWindowsOnThisMachine
}
