namespace Compze.DbPool.Service._private.Status;

///<summary>A fact of a <see cref="StatusReport"/>, such as the service's version: what it is, and its value.</summary>
sealed class StatusFact
{
   internal StatusFact(string what, string value)
   {
      What = what;
      Value = value;
   }

   internal string What { get; }
   internal string Value { get; }
}
