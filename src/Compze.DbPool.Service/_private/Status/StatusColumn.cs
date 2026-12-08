namespace Compze.DbPool.Service._private.Status;

///<summary>A column of a <see cref="StatusTable"/>: its header, and whether it holds numbers, which line up on the right.</summary>
sealed class StatusColumn
{
   internal StatusColumn(string header, bool isANumber = false)
   {
      Header = header;
      IsANumber = isANumber;
   }

   internal string Header { get; }
   internal bool IsANumber { get; }
}
