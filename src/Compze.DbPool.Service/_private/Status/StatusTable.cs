namespace Compze.DbPool.Service._private.Status;

///<summary>A table of a <see cref="StatusReport"/>: its title, its columns, a row of text for each thing it lists, and notes that follow it,<br/>
/// such as why an instance isn't owned. <see cref="WhenEmpty"/> stands in for the rows when there are none.</summary>
sealed class StatusTable
{
   internal StatusTable(string title, IReadOnlyList<StatusColumn> columns, IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<string> notes, string whenEmpty)
   {
      if(rows.FirstOrDefault(it => it.Count != columns.Count) is {} misfit)
         throw new ArgumentException($"The table '{title}' has {columns.Count} columns, and a row of {misfit.Count}: {string.Join(" | ", misfit)}", nameof(rows));
      Title = title;
      Columns = columns;
      Rows = rows;
      Notes = notes;
      WhenEmpty = whenEmpty;
   }

   internal string Title { get; }
   internal IReadOnlyList<StatusColumn> Columns { get; }

   ///<summary>Each row's text, a value for each of the <see cref="Columns"/>.</summary>
   internal IReadOnlyList<IReadOnlyList<string>> Rows { get; }

   internal IReadOnlyList<string> Notes { get; }

   ///<summary>What is shown in place of the rows when there are none, such as <c>None.</c></summary>
   internal string WhenEmpty { get; }

   ///<summary>Writes the table as text, its columns lined up with spaces: its title, then its header and rows indented, or<br/>
   /// <see cref="WhenEmpty"/>, then its notes.</summary>
   internal void WriteAsText(TextWriter writer)
   {
      writer.WriteLine(Title);
      if(Rows.Count == 0) writer.WriteLine($"  {WhenEmpty}");
      else
      {
         var widths = Columns.Select((column, at) => Rows.Select(row => row[at].Length).Append(column.Header.Length).Max()).ToList();
         writer.WriteLine(LineOf(Columns.Select(it => it.Header).ToList(), widths));
         foreach(var row in Rows) writer.WriteLine(LineOf(row, widths));
      }

      foreach(var note in Notes) writer.WriteLine($"  {note}");
   }

   string LineOf(IReadOnlyList<string> values, IReadOnlyList<int> widths) =>
      $"  {string.Join("  ", values.Select((value, at) => Columns[at].IsANumber ? value.PadLeft(widths[at]) : value.PadRight(widths[at]))).TrimEnd()}";
}
