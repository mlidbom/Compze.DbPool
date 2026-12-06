using System.Data;
using System.Data.Common;
using Compze.Threading.ResourceAccess;

namespace Compze.DbPool._internal;

partial class DbPool<TConnection>
{
   ///<summary>A connection the pool opened, which it tracks while it is open, through its <see cref="DbConnection.StateChange"/>: so that the<br/>
   /// pool's disposal closes it if it still is, rather than return a database a session of this process still uses.</summary>
   sealed class ConnectionHandedOut
   {
      readonly DbConnection _connection;

      ///<summary>The connection as its pool's messages name it: by its reservation, and its settings, if any.</summary>
      readonly string _description;

      readonly StateChangeEventHandler _tracking;

      ConnectionHandedOut(DbConnection connection, string description, IAwaitableThreadShared<Reservations> reservations)
      {
         _connection = connection;
         _description = description;
         _tracking = (_, change) => reservations.Update(it => it.Note(this, change.CurrentState));
         _connection.StateChange += _tracking;
      }

      ///<summary>Tracks <paramref name="connection"/>, about to open to the database of <paramref name="reservation"/> with <paramref name="settings"/>,<br/>
      /// in <paramref name="reservations"/> whenever it is open.</summary>
      internal static void Track(DbConnection connection, Reservation reservation, ConnectionSettings settings, IAwaitableThreadShared<Reservations> reservations) =>
         _ = new ConnectionHandedOut(connection, settings.IsNone ? reservation.ToString() : $"{reservation}, with the settings {settings}", reservations);

      ///<summary>Closes it, as the pool is disposed while it is still open, and tracks it no more.</summary>
      internal void CloseAsItWasLeftOpen()
      {
         _connection.StateChange -= _tracking;
         _connection.Close();
      }

      public override string ToString() => _description;
   }
}
