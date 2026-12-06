namespace Compze.DbPool._internal;

partial class DbPool<TConnection>
{
   ///<summary>The database another process's pool reserved, and shares through a <see cref="SharedReservation"/>, that a<br/>
   /// <see cref="DbPool{TConnection}"/> joined: the database stays the other pool's, which declares its schema.</summary>
   sealed class JoinedReservation : Reservation
   {
      readonly SharedReservation _sharedReservation;

      internal JoinedReservation(SharedReservation sharedReservation) => _sharedReservation = sharedReservation;

      ///<summary>Has <paramref name="lender"/> lend the pool the shared database too.</summary>
      internal override LentDatabase<TConnection> Borrow(IDatabaseLender<TConnection> lender, CancellationToken cancellationToken) =>
         lender.Join(_sharedReservation, cancellationToken);

      internal override Task<LentDatabase<TConnection>> BorrowAsync(IDatabaseLender<TConnection> lender, CancellationToken cancellationToken) =>
         lender.JoinAsync(_sharedReservation, cancellationToken);

      ///<summary>The reservation the pool joined, which another process's pool may join too.</summary>
      internal override SharedReservation Shared(IDatabaseLender<TConnection> lender) => _sharedReservation;

      public override string ToString() => $"the reservation '{_sharedReservation.ReservationName}' of another process's pool, joined";
   }
}
