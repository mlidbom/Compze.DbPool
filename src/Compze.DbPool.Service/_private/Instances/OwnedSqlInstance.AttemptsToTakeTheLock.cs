namespace Compze.DbPool.Service._private.Instances;

sealed partial class OwnedSqlInstance
{
   ///<summary>When an <see cref="OwnedSqlInstance"/> that doesn't own its instance tries to take the lock: one attempt at a time, each begun at<br/>
   /// least <see cref="FromOneToTheNext"/> after the one before. And why it doesn't own the instance meanwhile, for its log, its refusals and<br/>
   /// its snapshots to tell.</summary>
   sealed class AttemptsToTakeTheLock
   {
      internal static readonly TimeSpan FromOneToTheNext = TimeSpan.FromSeconds(2);

      ///<summary>How long an attempt lasts before <see cref="WhyNotOwned"/> tells of it.</summary>
      static readonly TimeSpan WorthTelling = TimeSpan.FromSeconds(1);

      DateTime _nextNotBefore = DateTime.MinValue;
      DateTime? _underWaySince;

      ///<summary>Why the last attempt failed, or why the service gave the lock up since: null before either.</summary>
      string? _reason;

      ///<summary>How long the attempt under way has lasted: zero when none is.</summary>
      internal TimeSpan LastedSoFar => DateTime.UtcNow - _underWaySince ?? TimeSpan.Zero;

      internal bool NextIsDue => _underWaySince is null && DateTime.UtcNow >= _nextNotBefore;

      internal void Begin()
      {
         if(!NextIsDue) throw new InvalidOperationException("An attempt to take the lock is under way, or the last began a moment ago.");
         _underWaySince = DateTime.UtcNow;
         _nextNotBefore = DateTime.UtcNow + FromOneToTheNext;
      }

      internal void End() => _underWaySince = null;

      ///<summary>Keeps <paramref name="reason"/> as why the service doesn't own the instance: returns whether it is another than before.</summary>
      internal bool IsNews(string reason)
      {
         var isNews = reason != _reason;
         _reason = reason;
         return isNews;
      }

      ///<summary>Why the service doesn't own the instance: the reason of the last attempt, if any, and how long the one under way has lasted.</summary>
      internal string WhyNotOwned()
      {
         if(LastedSoFar < WorthTelling) return _reason ?? "it has just begun to connect to it";
         var waits = $"it has waited {(int)LastedSoFar.TotalSeconds} seconds for the server to let it in";
         return _reason is null ? waits : $"{_reason}. It tries again, and {waits}";
      }
   }
}
