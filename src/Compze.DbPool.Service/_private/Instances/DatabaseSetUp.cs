using Compze.DbPool.Service._private.Engines;

namespace Compze.DbPool.Service._private.Instances;

///<summary>How a database the service lends is set up: the <see cref="Schema"/> it was set up with, and its catalog as read right after, which<br/>
/// it must have again when it is returned, for the service to empty it and keep its tables; and the commit durability the database itself is<br/>
/// set to. Each database has a catalog of its own: SQL Server names a constraint the statements don't name differently in each database.</summary>
sealed class DatabaseSetUp
{
   ///<summary>No tables, and no commit durability of its own known: a database being created, or found as the service took the lock, until the<br/>
   /// service has made it <see cref="Empty"/>.</summary>
   internal static readonly DatabaseSetUp NotYetMadeEmpty = new(Schema.None, durability: null, catalogAfterwards: null);

   ///<summary>No tables, itself committing with <paramref name="durability"/>: a database the service created or reset, which sets it to<br/>
   /// <see cref="ServedSqlInstance.DurabilityOfAnEmptyDatabase"/>.</summary>
   internal static DatabaseSetUp Empty(CommitDurability? durability) => new(Schema.None, durability, catalogAfterwards: null);

   internal DatabaseSetUp(Schema schema, CommitDurability? durability, DatabaseCatalog? catalogAfterwards)
   {
      Schema = schema;
      Durability = durability;
      CatalogAfterwards = catalogAfterwards;
   }

   internal Schema Schema { get; }

   ///<summary>The commit durability the database itself is set to, null where it holds none of its own: see<br/>
   /// <see cref="ServedSqlInstance.GetRequiredDatabaseDurability"/>. The service sets it back as it empties the database, whatever its borrower<br/>
   /// set it to.</summary>
   internal CommitDurability? Durability { get; }

   ///<summary>The catalog read right after the set-up: null for no tables, whose catalog the service never compares.</summary>
   internal DatabaseCatalog? CatalogAfterwards { get; }

   ///<summary>Whether a reservation that asks for <paramref name="schema"/>, in a database itself set to <paramref name="durability"/>, gets one<br/>
   /// set up so.</summary>
   internal bool IsAsAskedFor(Schema schema, CommitDurability? durability) => Schema.IsTheSameAs(schema) && Durability == durability;

   ///<summary>This set-up, in a database set to <paramref name="durability"/>.</summary>
   internal DatabaseSetUp CommittingWith(CommitDurability? durability) => new(Schema, durability, CatalogAfterwards);

   public override string ToString() => Durability is {} durability ? $"{Schema}, committing {durability}" : $"{Schema}";
}
