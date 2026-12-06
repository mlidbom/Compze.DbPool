namespace Compze.DbPool._internal;

partial class DbPool<TConnection>
{
   ///<summary>
   /// The database a <see cref="DbPool{TConnection}"/> holds for a reservation: one it reserves for a reservation name, a
   /// <see cref="NamedReservation"/>, or one it joined, another process's pool having shared it, a <see cref="JoinedReservation"/>. The first
   /// call that uses it borrows it from the pool's lender, outside the pool's lock, while the other calls for it wait for it to be ready.
   ///</summary>
   ///<remarks>Read and changed only under the pool's lock, except by the call preparing it: while <see cref="IsBeingPrepared"/>, no
   /// other thread changes it.</remarks>
   abstract class Reservation
   {
      LentDatabase<TConnection>? _lentDatabase;

      ///<summary>The database the lender lent: only a call that prepared the reservation, or waited until it was prepared, reads it.</summary>
      internal LentDatabase<TConnection> LentDatabase => _lentDatabase
                                                      ?? throw new InvalidOperationException("The reservation has no database: only a call that prepared it, or waited until it was prepared, reads it.");

      ///<summary>Whether a call is borrowing <see cref="LentDatabase"/> outside the pool's lock.</summary>
      internal bool IsBeingPrepared { get; private set; }

      ///<summary>Whether a call has borrowed <see cref="LentDatabase"/>, or is borrowing it.</summary>
      protected bool IsPreparedOrBeingPrepared => _lentDatabase is not null || IsBeingPrepared;

      ///<summary>The name of the database on its server, for the pool's messages, or null until it is lent.</summary>
      protected string? NameOfTheLentDatabase => _lentDatabase?.Name;

      ///<summary>Borrows the database from <paramref name="lender"/>.</summary>
      internal abstract LentDatabase<TConnection> Borrow(IDatabaseLender<TConnection> lender, CancellationToken cancellationToken);

      ///<summary><see cref="Borrow"/>, awaiting the lender.</summary>
      internal abstract Task<LentDatabase<TConnection>> BorrowAsync(IDatabaseLender<TConnection> lender, CancellationToken cancellationToken);

      ///<summary>The reservation, for another process's pool to join.</summary>
      internal abstract SharedReservation Shared(IDatabaseLender<TConnection> lender);

      ///<summary>Makes the calling call the one that prepares the reservation, unless the database is lent already: returns whether it is.</summary>
      internal bool TryBeginPreparation()
      {
         if(IsBeingPrepared) throw new InvalidOperationException("The reservation is being prepared already: a call begins its preparation only while no other call prepares it.");
         if(_lentDatabase != null) return false;
         IsBeingPrepared = true;
         return true;
      }

      ///<summary>Ends the preparation <see cref="TryBeginPreparation"/> began: <paramref name="lentDatabase"/> is what it borrowed, null when<br/>
      /// it failed.</summary>
      internal void EndPreparation(LentDatabase<TConnection>? lentDatabase)
      {
         if(!IsBeingPrepared) throw new InvalidOperationException("The reservation isn't being prepared: only the call that began its preparation ends it.");
         _lentDatabase = lentDatabase;
         IsBeingPrepared = false;
      }

      ///<summary>The reservation as the pool's messages name it.</summary>
      public abstract override string ToString();
   }
}
