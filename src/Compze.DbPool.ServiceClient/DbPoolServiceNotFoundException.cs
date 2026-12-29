namespace Compze.DbPool.ServiceClient;

///<summary>The PostgreSQL, MySQL or SQL Server pools of this process found no DbPool service to reserve their databases from, the first<br/>
/// time the process looked for it, within a few seconds: the name of the service's machine doesn't resolve, nothing listens at the<br/>
/// service's address, nothing answered there, or what answers there is no DbPool service of this version; or, after the 45 seconds a<br/>
/// pool waits for an answer, what listens there gave the first request no answer. The message says which, and, but for the last, how to<br/>
/// start a service.</summary>
///<remarks>A consumer can catch it to tell its users how to start the service it uses, and to stop trying for the rest of its run. Each<br/>
/// reservation of a process that hasn't found the service yet looks for it again. Once the process has found it, losing it, as when the<br/>
/// service restarts, fails a reservation only after the service has stayed away for 30 seconds, and with another exception.</remarks>
///<remarks>When Windows fails the process's connects as it does when no port is free, with the errors 10055 and 10048, the service may be running,<br/>
/// so this isn't thrown. The process then tries for 5 seconds, and its reservation fails with another exception, which says how the connects<br/>
/// failed. On Linux, this is thrown also when no port is free.</remarks>
public sealed class DbPoolServiceNotFoundException : Exception
{
   internal DbPoolServiceNotFoundException(string message, Exception? cause = null) : base(message, cause) {}
}
