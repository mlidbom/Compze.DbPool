using System.Data.Common;

namespace Compze.DbPool._internal;

///<summary>Where one <see cref="IDbPool"/> borrows its databases: it lends the pool a database for each reservation name, empty but for the<br/>
/// tables of the <see cref="DatabaseSchema"/> the pool declared for it, and takes them all back when the pool is disposed. Each pool has one<br/>
/// of its own. Disposing it releases what it holds in this process, and takes nothing back.</summary>
interface IDatabaseLender<TConnection> : IDisposable where TConnection : DbConnection
{
   ///<summary>Lends the pool a reserved database for <paramref name="reservationName"/>, set up with <paramref name="schema"/> and otherwise<br/>
   /// empty. The pool calls it once for each name, and again for the name only after a call for it threw.</summary>
   LentDatabase<TConnection> Lend(string reservationName, DatabaseSchema schema, CancellationToken cancellationToken);

   ///<summary><see cref="Lend"/>, for a caller that awaits it: a lender whose lending waits on the network holds no thread meanwhile.</summary>
   Task<LentDatabase<TConnection>> LendAsync(string reservationName, DatabaseSchema schema, CancellationToken cancellationToken);

   ///<summary>Lends the pool the database another process's pool shares through <paramref name="sharedReservation"/>, which stays that pool's.</summary>
   LentDatabase<TConnection> Join(SharedReservation sharedReservation, CancellationToken cancellationToken);

   ///<summary><see cref="Join"/>, for a caller that awaits it.</summary>
   Task<LentDatabase<TConnection>> JoinAsync(SharedReservation sharedReservation, CancellationToken cancellationToken);

   ///<summary>The reservation of the database lent for <paramref name="reservationName"/>, for another process's pool to join.</summary>
   SharedReservation Sharing(string reservationName);

   ///<summary>Has the server reset each session the driver keeps of the connections to the databases lent, then takes back every database lent,<br/>
   /// for other pools to reserve. Throws <see cref="DatabaseHeldPastItsReservationException"/> when the pool held any of them past the end of<br/>
   /// its reservation, once it has taken them back.</summary>
   void TakeBackEverythingLent();
}
