namespace Compze.DbPool.ServiceClient._internal;

partial class DriverPoolsOfLentDatabases<TConnection>
{
   ///<summary>The driver's pools of one database, by their connection strings: one for each set of settings its connections opened with.</summary>
   sealed class DriverPoolsOfADatabase
   {
      readonly Dictionary<string, SessionsOfADriverPool> _byConnectionString = [];

      internal IEnumerable<string> ConnectionStrings => _byConnectionString.Keys;

      internal SessionsOfADriverPool DriverPoolFor(string connectionString)
      {
         if(!_byConnectionString.TryGetValue(connectionString, out var pool))
            _byConnectionString[connectionString] = pool = new SessionsOfADriverPool();
         return pool;
      }

      ///<summary>A copy of the sessions each driver pool may keep, of those that may keep any.</summary>
      internal IReadOnlyList<(string ConnectionString, IReadOnlySet<string> Kept)> SessionsKept() =>
         [.._byConnectionString.Where(it => it.Value.Known.Count != 0).Select(it => (it.Key, (IReadOnlySet<string>)it.Value.Known.ToHashSet()))];

      ///<summary>A copy of the sessions of each driver pool that has any used since the last reset.</summary>
      internal IReadOnlyList<(string ConnectionString, SessionsOfADriverPool Sessions)> SessionsToReset() =>
         [.._byConnectionString.Where(it => it.Value.AnyWasUsedSinceTheLastReset).Select(it => (it.Key, it.Value.Copy()))];
   }
}
