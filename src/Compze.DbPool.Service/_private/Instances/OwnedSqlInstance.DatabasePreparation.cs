namespace Compze.DbPool.Service._private.Instances;

sealed partial class OwnedSqlInstance
{
   ///<summary>The preparation of a database, under way, for a reservation that found none ready: the service creates or empties the database,<br/>
   /// and sets it up as the reservation asked. The reservation that started it may be lent another database meanwhile, or refused. Then<br/>
   /// another reservation that asks for the same can take it over, rather than have the service prepare one more.</summary>
   sealed class DatabasePreparation
   {
      internal DatabasePreparation(PoolDatabase database, int epoch, ReserveRequest startedFor)
      {
         DatabaseId = database.Id;
         Epoch = epoch;
         Schema = startedFor.Schema;
         Durability = startedFor.DatabaseDurability;
         WaitedForBy = startedFor;
      }

      internal long DatabaseId { get; }

      ///<summary>The <see cref="Ownership.Epoch"/> of the ownership it was started under.</summary>
      internal int Epoch { get; }

      internal Schema Schema { get; }

      ///<summary>The commit durability the database itself is set to: see <see cref="ReserveRequest.DatabaseDurability"/>.</summary>
      internal CommitDurability? Durability { get; }

      ///<summary>The reservation that is lent the database once it is prepared, if it still waits then: the one that started the preparation, or<br/>
      /// the last that took it over.</summary>
      internal ReserveRequest WaitedForBy { get; private set; }

      internal bool GivesWhatIsAskedForBy(ReserveRequest request) => Schema.IsTheSameAs(request.Schema) && Durability == request.DatabaseDurability;

      internal void BeTakenOverBy(ReserveRequest request)
      {
         if(!GivesWhatIsAskedForBy(request)) throw new InvalidOperationException($"{request} asks for {new DatabaseSetUp(request.Schema, request.DatabaseDurability, catalogAfterwards: null)}, not the {new DatabaseSetUp(Schema, Durability, catalogAfterwards: null)} that the preparation it would take over gives.");
         WaitedForBy = request;
      }
   }
}
