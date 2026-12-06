namespace Compze.DbPool.ServiceClient._internal;

partial class DriverPoolsOfLentDatabases<TConnection>
{
   ///<summary>The databases whose driver pools the process connects through: those lent to its pools now, and those it returned and keeps its<br/>
   /// idle connections to, by the connection string their borrowers got.</summary>
   sealed class DatabasesConnectedTo
   {
      readonly Dictionary<string, DriverPoolsOfADatabase> _byConnectionString = [];

      ///<summary>The returned databases whose idle connections the process keeps open, the one it returned last at the end.</summary>
      readonly List<KeptDatabase> _keptConnectedTo = [];

      internal DriverPoolsOfADatabase Of(string databasesConnectionString)
      {
         if(!_byConnectionString.TryGetValue(databasesConnectionString, out var database))
            _byConnectionString[databasesConnectionString] = database = new DriverPoolsOfADatabase();
         return database;
      }

      ///<summary>The names of the returned databases whose idle connections the process keeps open, the one it returned last at the end.</summary>
      internal IReadOnlyList<string> NamesOfTheDatabasesKept() => [.._keptConnectedTo.Select(it => it.Name)];

      ///<summary>The database was lent to a pool of the process: returns the sessions the process kept of each of its driver pools, when it was<br/>
      /// among the databases kept.</summary>
      internal IReadOnlyList<(string ConnectionString, IReadOnlySet<string> Kept)> Lent(string databasesConnectionString)
      {
         var wasKept = StopKeeping(databasesConnectionString);
         var database = Of(databasesConnectionString);
         return wasKept ? database.SessionsKept() : [];
      }

      ///<summary>Keeps the database <paramref name="databaseName"/> returned last, pushing out those returned before the last<br/>
      /// <paramref name="kept"/>: returns the connection strings of their driver pools, to clear, and the sessions to reset in each driver pool<br/>
      /// of the returned database, if it is kept.</summary>
      internal (IReadOnlyList<string> DriverPoolsToClear, IReadOnlyList<(string ConnectionString, SessionsOfADriverPool Sessions)> ToReset) Returning(
         string databaseName, string databasesConnectionString, int kept)
      {
         StopKeeping(databasesConnectionString);
         _keptConnectedTo.Add(new KeptDatabase(databaseName, databasesConnectionString));
         var numberPushedOut = Math.Max(0, _keptConnectedTo.Count - kept);
         var pushedOut = _keptConnectedTo.GetRange(0, numberPushedOut).Select(it => it.ConnectionString).ToList();
         _keptConnectedTo.RemoveRange(0, numberPushedOut);
         var driverPoolsToClear = pushedOut.SelectMany(it => Forget(it).ConnectionStrings).ToList();
         var toReset = pushedOut.Contains(databasesConnectionString) ? [] : Of(databasesConnectionString).SessionsToReset();
         return (driverPoolsToClear, toReset);
      }

      ///<summary>Forgets the database returned retired, which the process keeps no idle connection to: returns the connection strings of its<br/>
      /// driver pools, to clear.</summary>
      internal IReadOnlyList<string> Retired(string databasesConnectionString)
      {
         StopKeeping(databasesConnectionString);
         return [..Forget(databasesConnectionString).ConnectionStrings];
      }

      ///<summary>Takes the database out of those kept: returns whether it was among them.</summary>
      bool StopKeeping(string databasesConnectionString) => _keptConnectedTo.RemoveAll(it => it.ConnectionString == databasesConnectionString) != 0;

      DriverPoolsOfADatabase Forget(string databasesConnectionString)
      {
         var database = Of(databasesConnectionString);
         _byConnectionString.Remove(databasesConnectionString);
         return database;
      }

      ///<summary>A returned database whose idle connections the process keeps: its name, which the DbPool service knows it by, and the<br/>
      /// connection string its borrowers got.</summary>
      sealed class KeptDatabase
      {
         internal KeptDatabase(string name, string connectionString)
         {
            Name = name;
            ConnectionString = connectionString;
         }

         internal string Name { get; }
         internal string ConnectionString { get; }
      }
   }
}
