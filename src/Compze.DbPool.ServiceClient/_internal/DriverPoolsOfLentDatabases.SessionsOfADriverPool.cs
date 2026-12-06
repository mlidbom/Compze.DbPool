namespace Compze.DbPool.ServiceClient._internal;

partial class DriverPoolsOfLentDatabases<TConnection>
{
   ///<summary>The sessions the driver's pool for one connection string may keep, by what <see cref="Driver{TConnection}.SessionOf"/> names them: each the process<br/>
   /// saw since the pool was last cleared, and those of them used since the last reset.</summary>
   sealed class SessionsOfADriverPool
   {
      HashSet<string> _known;
      readonly HashSet<string> _usedSinceTheLastReset;

      SessionsOfADriverPool(HashSet<string> known, HashSet<string> usedSinceTheLastReset)
      {
         _known = known;
         _usedSinceTheLastReset = usedSinceTheLastReset;
      }

      internal SessionsOfADriverPool() : this([], []) {}

      ///<summary>The sessions the driver's pool may keep: each a connection opened since the pool was last cleared, less those the last reset<br/>
      /// found the driver had closed.</summary>
      internal IReadOnlySet<string> Known => _known;

      ///<summary>The sessions of <see cref="Known"/> that a connection opened since the last reset: those to reset before the database is returned.</summary>
      internal IReadOnlySet<string> UsedSinceTheLastReset => _usedSinceTheLastReset;

      internal bool AnyWasUsedSinceTheLastReset => _usedSinceTheLastReset.Count != 0;

      internal void Used(string session)
      {
         _known.Add(session);
         _usedSinceTheLastReset.Add(session);
      }

      ///<summary>The sessions were reset, and those of <paramref name="knownAfterwards"/> are in the pool.</summary>
      internal void Reset(IReadOnlySet<string> knownAfterwards)
      {
         _known = [..knownAfterwards];
         _usedSinceTheLastReset.Clear();
      }

      internal SessionsOfADriverPool Copy() => new([.._known], [.._usedSinceTheLastReset]);
   }
}
