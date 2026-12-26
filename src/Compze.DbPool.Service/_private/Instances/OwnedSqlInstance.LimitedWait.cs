namespace Compze.DbPool.Service._private.Instances;

sealed partial class OwnedSqlInstance
{
   ///<summary>The one wait of a <see cref="Request"/> for something that is most likely about to happen, and that would have it answered better<br/>
   /// than now, such as a database its process keeps connections to becoming ready. It lasts no longer than the patience it begins with:<br/>
   /// the request is then answered as things are.</summary>
   sealed class LimitedWait
   {
      ///<summary>Whether the request has waited, or waits.</summary>
      internal bool HasBegun { get; private set; }

      ///<summary>Whether it has lasted as long as it may.</summary>
      internal bool HasEnded { get; private set; }

      ///<summary>Whether the request goes on waiting, for what it hasn't got yet: the first call begins the wait, which <paramref name="instance"/><br/>
      /// ends once <paramref name="patience"/> has passed, and with no patience there is none.</summary>
      internal bool GoesOn(OwnedSqlInstance instance, TimeSpan patience)
      {
         if(HasEnded || patience == TimeSpan.Zero) return false;
         if(!HasBegun) instance.EndInAWhile(this, patience);
         HasBegun = true;
         return true;
      }

      internal void End() => HasEnded = true;
   }
}
