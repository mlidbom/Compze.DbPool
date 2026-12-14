namespace Compze.DbPool.ServiceClient._internal;

///<summary>The kinds of SQL server a DbPool service lends databases on: it owns at most one instance of each, but for MySQL, of which it may<br/>
/// own one for each way a MySQL server can commit: see <see cref="CommitDurability"/>.</summary>
enum SqlEngine
{
   PostgreSql,
   MySql,
   MicrosoftSql
}
