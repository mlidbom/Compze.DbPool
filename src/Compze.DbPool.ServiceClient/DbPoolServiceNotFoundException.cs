namespace Compze.DbPool.ServiceClient;

///<summary>The PostgreSQL, MySQL or SQL Server pools of this process found no DbPool service to reserve their databases from, the first<br/>
/// time the process looked for it: every address of the service's machine refused the connection, the name of the machine doesn't resolve, or<br/>
/// what answered is no DbPool service of this version. The message says which, and how to start a service if none runs.</summary>
///<remarks>A consumer can catch it to tell its users how to start the service it uses, and to stop trying for the rest of its run. Each<br/>
/// reservation of a process that hasn't found the service yet looks for it again.</remarks>
///<remarks>It isn't thrown for what doesn't show whether the service runs: when nothing answers, as when the service's machine is switched off or a<br/>
/// firewall drops the connection, when what accepted the connection gives no answer, or when the connection fails otherwise, as when no port<br/>
/// is free on this machine. Such a reservation tries for 5 seconds, or waits 45 for an answer, and then fails with another exception, whose<br/>
/// message says what happened. So does one that loses the service once the process has found it, as when the service restarts, after 30<br/>
/// seconds.</remarks>
public sealed class DbPoolServiceNotFoundException : Exception
{
   internal DbPoolServiceNotFoundException(string message, Exception? cause = null) : base(message, cause) {}
}
