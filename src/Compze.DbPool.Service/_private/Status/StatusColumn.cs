namespace Compze.DbPool.Service._private.Status;

///<summary>A column of a <see cref="StatusTable"/>: its header, whether it holds numbers, which line up on the right, and, for a count, the<br/>
/// table that lists what it counts, a row each.</summary>
sealed class StatusColumn
{
   internal StatusColumn(string header, bool isANumber = false, StatusTable? listedIn = null)
   {
      Header = header;
      IsANumber = isANumber;
      ListedIn = listedIn;
   }

   internal string Header { get; }
   internal bool IsANumber { get; }

   ///<summary>The table that lists what this column counts, a row each, such as <see cref="StatusReport.DatabasesLent"/> for the count of the<br/>
   /// databases lent on each SQL instance; or null. The web pages link such a count to the page that shows that table.</summary>
   internal StatusTable? ListedIn { get; }
}
