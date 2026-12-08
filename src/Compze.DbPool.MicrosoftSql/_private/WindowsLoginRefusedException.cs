using System.Security.Principal;
using Microsoft.Data.SqlClient;

namespace Compze.DbPool.MicrosoftSql._private;

///<summary>SQL Server refused this process's Windows account the connection to a database that a DbPool service lent it with Windows<br/>
/// authentication: the account has no login on the server, or none with rights in the database. A service lends a process on Windows on its<br/>
/// own machine such a connection when its configuration says so, as Windows logins cost SQL Server far less to check than password logins.</summary>
sealed class WindowsLoginRefusedException : Exception
{
   ///<param name="lentConnectionString">The connection string the service lent, which logs in with Windows authentication.</param>
   ///<param name="refused">SqlClient's exception, which says only that the login failed.</param>
   internal WindowsLoginRefusedException(SqlConnectionStringBuilder lentConnectionString, SqlException refused) : base(
      $"""
       SQL Server at {lentConnectionString.DataSource} refused this process's Windows account, {TheWindowsAccountOfThisProcess}, the database {lentConnectionString.InitialCatalog}: {refused.Message}
       The DbPool service lent this process a connection with Windows authentication, as its configuration's MicrosoftSqlWindowsAuthenticationOnThisMachine has it do for a process on Windows on its machine. So the account needs a login on that SQL Server with rights in the pool's databases, such as a sysadmin's. Or turn the setting off, and the service lends the login of its master connection string.
       """,
      refused) {}

   ///<summary>The Windows account this process runs as, as SQL Server names its login, such as <c>THREADRIPPER\magnu</c> or<br/>
   /// <c>NT AUTHORITY\SYSTEM</c>: only a process on Windows is lent a Windows login.</summary>
   static string TheWindowsAccountOfThisProcess => OperatingSystem.IsWindows() ? WindowsIdentity.GetCurrent().Name : $@"{Environment.UserDomainName}\{Environment.UserName}";
}
