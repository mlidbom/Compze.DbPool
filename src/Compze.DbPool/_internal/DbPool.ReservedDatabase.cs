using System.Data.Common;
using Compze.Threading.Tasks;

namespace Compze.DbPool._internal;

partial class DbPool<TConnection>
{
   ///<summary>The one implementation of <see cref="IReservedDatabase{TConnection}"/>: a <see cref="Reservation"/> of its pool, whose connections<br/>
   /// open with <see cref="_settings"/>. Equal to each other of the same reservation and settings, as of each call of<br/>
   /// <see cref="DatabaseFor(string)"/> for one name: so that a consumer that shares what it keeps of a database's connections, by the database, shares it.</summary>
   sealed class ReservedDatabase : IReservedDatabaseOfAPool<TConnection>, IEquatable<ReservedDatabase>
   {
      readonly DbPool<TConnection> _pool;
      readonly Reservation _reservation;
      readonly ConnectionSettings _settings;

      internal ReservedDatabase(DbPool<TConnection> pool, Reservation reservation, ConnectionSettings settings)
      {
         _pool = pool;
         _reservation = reservation;
         _settings = settings;
      }

      public IReservedDatabase<TConnection> WithConnectionSettings(ConnectionSettings settings) => new ReservedDatabase(_pool, _reservation, _settings.Then(settings));

      public TConnection OpenConnection() => _pool.OpenConnection(_reservation, _settings, CancellationToken.None);

      public Task<TConnection> OpenConnectionAsync(CancellationToken cancellationToken = default) => _pool.OpenConnectionAsync(_reservation, _settings, cancellationToken);

      DbConnection IReservedDatabase.OpenConnection() => OpenConnection();

      async Task<DbConnection> IReservedDatabase.OpenConnectionAsync(CancellationToken cancellationToken) => await OpenConnectionAsync(cancellationToken).caf();

      public SharedReservation SharedWithAnotherProcess() => _pool.SharedWithAnotherProcess(_reservation, CancellationToken.None);

      public Task<SharedReservation> SharedWithAnotherProcessAsync(CancellationToken cancellationToken = default) => _pool.SharedWithAnotherProcessAsync(_reservation, cancellationToken);

      public bool Equals(ReservedDatabase? other) => other is not null && _reservation == other._reservation && _settings.Equals(other._settings);
      public override bool Equals(object? obj) => Equals(obj as ReservedDatabase);
      public override int GetHashCode() => HashCode.Combine(_reservation, _settings);

      public override string ToString() => _reservation.ToString();
   }
}
