using System.Data.Common;

namespace Compze.DbPool._internal;

///<summary>Settings of a driver's connection string that a consumer gives the connections it opens to a database a pool holds, as the<br/>
/// database's package's <c>WithConnectionSettings</c> takes them: each by its keyword, as the driver's connection string builder writes it,<br/>
/// with its value. The pool applies them to the connection string it was lent, which the consumer never sees.</summary>
///<remarks>Connections with other settings have another connection string, so another pool of the driver's, or none, with <c>Pooling</c> off.</remarks>
sealed class ConnectionSettings : IEquatable<ConnectionSettings>
{
   ///<summary>No settings: the connection string the pool was lent, as it is.</summary>
   internal static readonly ConnectionSettings None = new([]);

   readonly IReadOnlyList<KeyValuePair<string, object>> _settings;

   ConnectionSettings(IReadOnlyList<KeyValuePair<string, object>> settings) => _settings = settings;

   ///<summary>Whether these are <see cref="None"/>: the connection string the pool was lent, as it is.</summary>
   internal bool IsNone => _settings.Count == 0;

   ///<summary>The settings <paramref name="builder"/>, of a driver's connection string builder that was empty, has: those its consumer set on<br/>
   /// it. Throws when it sets one of <paramref name="keywordsThePoolDecides"/>, such as the server, the database or the login.</summary>
   internal static ConnectionSettings SetOn(DbConnectionStringBuilder builder, IReadOnlyList<string> keywordsThePoolDecides)
   {
      var set = new DbConnectionStringBuilder { ConnectionString = builder.ConnectionString };
      var decidedByThePool = set.Keys.Cast<string>().Where(keyword => keywordsThePoolDecides.Contains(keyword, StringComparer.OrdinalIgnoreCase)).ToList();
      if(decidedByThePool.Count != 0)
         throw new ArgumentException($"The pool decides {string.Join(", ", decidedByThePool)} of the connections to the databases it lends: settings can't change {(decidedByThePool.Count == 1 ? "it" : "them")}.", nameof(builder));
      return new ConnectionSettings([..set.Keys.Cast<string>().Select(keyword => new KeyValuePair<string, object>(keyword, set[keyword]))]);
   }

   ///<summary>These settings, then <paramref name="more"/>, which win where both set the same keyword.</summary>
   internal ConnectionSettings Then(ConnectionSettings more) => new([.._settings.Where(it => !more.Sets(it.Key)), ..more._settings]);

   bool Sets(string keyword) => _settings.Any(it => string.Equals(it.Key, keyword, StringComparison.OrdinalIgnoreCase));

   ///<summary>Sets each of these settings on <paramref name="builder"/>, of the connection string the pool was lent.</summary>
   internal void ApplyTo(DbConnectionStringBuilder builder)
   {
      foreach(var (keyword, value) in _settings) builder[keyword] = value;
   }

   public bool Equals(ConnectionSettings? other) => other is not null && ToString() == other.ToString();
   public override bool Equals(object? obj) => Equals(obj as ConnectionSettings);
   public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(ToString());

   ///<summary>The settings as a connection string writes them: a message may name them, as they hold no credentials.</summary>
   public override string ToString() => string.Join(";", _settings.Select(it => $"{it.Key}={it.Value}"));
}
