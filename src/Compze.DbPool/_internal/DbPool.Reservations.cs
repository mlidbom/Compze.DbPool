using System.Data;

namespace Compze.DbPool._internal;

partial class DbPool<TConnection>
{
   ///<summary>The <see cref="Reservation"/>s of a <see cref="DbPool{TConnection}"/>, by reservation name, and those it joined, with the calls that use<br/>
   /// them under way and the connections it opened that are open.</summary>
   sealed class Reservations
   {
      readonly Dictionary<string, NamedReservation> _byName = [];
      readonly Dictionary<SharedReservation, JoinedReservation> _joined = [];
      readonly HashSet<ConnectionHandedOut> _open = [];
      int _callsUnderWay;

      ///<summary>The reservation for <paramref name="reservationName"/>, new if the pool has none for it yet.</summary>
      internal NamedReservation Named(string reservationName)
      {
         if(!_byName.TryGetValue(reservationName, out var reservation))
            _byName[reservationName] = reservation = new NamedReservation(reservationName);
         return reservation;
      }

      ///<summary>The reservation that joins <paramref name="sharedReservation"/>, new if the pool hasn't joined it yet.</summary>
      internal JoinedReservation Joining(SharedReservation sharedReservation)
      {
         if(!_joined.TryGetValue(sharedReservation, out var reservation))
            _joined[sharedReservation] = reservation = new JoinedReservation(sharedReservation);
         return reservation;
      }

      ///<summary>Counts a call that borrows a database or opens a connection, which the pool's disposal waits for, until <see cref="CallEnded"/>.</summary>
      internal void CallBegan() => _callsUnderWay++;

      internal void CallEnded() => _callsUnderWay--;

      ///<summary>Whether no call is borrowing a database or opening a connection: the pool's disposal waits until none is.</summary>
      internal bool NoCallIsUnderWay => _callsUnderWay == 0;

      ///<summary>Notes that <paramref name="connection"/> is now in <paramref name="state"/>: whether it is open.</summary>
      internal void Note(ConnectionHandedOut connection, ConnectionState state)
      {
         if(state == ConnectionState.Open) _open.Add(connection);
         else if(state is ConnectionState.Closed or ConnectionState.Broken) _open.Remove(connection);
      }

      ///<summary>The connections still open, which the pool's disposal closes: it tracks them no more.</summary>
      internal List<ConnectionHandedOut> TakeTheConnectionsStillOpen()
      {
         var open = _open.ToList();
         _open.Clear();
         return open;
      }
   }
}
