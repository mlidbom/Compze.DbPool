namespace Compze.DbPool;

///<summary>A reservation of a database that the pool holding it shares with the pool of another process, which joins it: so that processes<br/>
/// that a test starts use the database the test reserved, as when one process takes over from another what it left in the database.<br/>
/// Its text, <see cref="ToString"/>, passes it to the other process, which reads it with <see cref="Parse"/>.</summary>
///<remarks>The pool that joins it must be of the same database and DbPool service, and disposed before the pool that shared it. A process<br/>
/// that joined may also end without disposing its pool, as when a test kills it: wait until it has exited, then dispose the pool that shared<br/>
/// the reservation. That one's <see cref="IDisposable.Dispose"/> waits a few seconds for a pool that joined and is still open, and then<br/>
/// throws.</remarks>
///<remarks>For a pool of another process. Pools of one process share the driver's pools, and so its sessions: a pool of the process that<br/>
/// joins, disposed while the sharing pool's connections are open, would leave the sessions of those to the sharing pool unreset.</remarks>
public sealed class SharedReservation : IEquatable<SharedReservation>
{
   internal SharedReservation(Guid poolId, string reservationName)
   {
      PoolId = poolId;
      ReservationName = reservationName;
   }

   ///<summary>The identity, at the DbPool service, of the pool that holds the reservation.</summary>
   internal Guid PoolId { get; }

   ///<summary>The name that pool reserved the database for.</summary>
   internal string ReservationName { get; }

   ///<summary>The reservation <paramref name="text"/> tells, which <see cref="ToString"/> wrote.</summary>
   public static SharedReservation Parse(string text)
   {
      ArgumentNullException.ThrowIfNull(text);
      var separator = text.IndexOf(' ', StringComparison.Ordinal);
      if(separator < 0 || !Guid.TryParseExact(text[..separator], "D", out var poolId))
         throw new FormatException($"'{text}' is no shared reservation: SharedReservation.ToString() writes one.");
      return new SharedReservation(poolId, text[(separator + 1)..]);
   }

   ///<summary>The text <see cref="Parse"/> reads: the pool's identity, a space, and the reservation name.</summary>
   public override string ToString() => $"{PoolId:D} {ReservationName}";

   public bool Equals(SharedReservation? other) => other is not null && PoolId == other.PoolId && ReservationName == other.ReservationName;
   public override bool Equals(object? obj) => Equals(obj as SharedReservation);
   public override int GetHashCode() => HashCode.Combine(PoolId, ReservationName);
}
