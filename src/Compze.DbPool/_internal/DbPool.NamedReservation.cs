namespace Compze.DbPool._internal;

partial class DbPool<TConnection>
{
   ///<summary>The database a <see cref="DbPool{TConnection}"/> reserves for a reservation name, set up with the schema declared for the name:<br/>
   /// <see cref="IDbPool.DeclareSchema"/>.</summary>
   sealed class NamedReservation : Reservation
   {
      readonly string _reservationName;

      internal NamedReservation(string reservationName) => _reservationName = reservationName;

      ///<summary>The schema the lender sets the database up with as it lends it: what the containers using it declared before.</summary>
      DatabaseSchema Schema { get; set; } = DatabaseSchema.None;

      ///<summary>Adds <paramref name="statements"/> to the <see cref="Schema"/>. Once a call prepares the database, its schema can't change:<br/>
      /// statements it lacks then throw.</summary>
      internal void Declare(IReadOnlyList<string> statements)
      {
         var lacking = Schema.Lacking(statements);
         if(lacking.Count == 0) return;
         if(IsPreparedOrBeingPrepared)
            throw new InvalidOperationException($"""
                                                 The database reserved for '{_reservationName}' was set up with its schema as it was reserved, which lacks {lacking.Count} statements declared since, the first of them:
                                                 {lacking[0]}
                                                 A container that joins a database after it is reserved, such as an endpoint of a host started later, needs a pool that leaves schema creation to the borrower (Compze.Sql.Testing's TestDatabaseSchemas.CreatedByUsers).
                                                 """);
         Schema = Schema.With(lacking);
      }

      ///<summary>Has <paramref name="lender"/> lend a database for the reservation name, set up with the <see cref="Schema"/>.</summary>
      internal override LentDatabase<TConnection> Borrow(IDatabaseLender<TConnection> lender, CancellationToken cancellationToken) =>
         lender.Lend(_reservationName, Schema, cancellationToken);

      internal override Task<LentDatabase<TConnection>> BorrowAsync(IDatabaseLender<TConnection> lender, CancellationToken cancellationToken) =>
         lender.LendAsync(_reservationName, Schema, cancellationToken);

      internal override SharedReservation Shared(IDatabaseLender<TConnection> lender) => lender.Sharing(_reservationName);

      public override string ToString() => $"the database reserved for '{_reservationName}'{(NameOfTheLentDatabase is {} name ? $", {name}" : "")}";
   }
}
