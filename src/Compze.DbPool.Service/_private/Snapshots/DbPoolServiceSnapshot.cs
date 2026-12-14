using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Compze.DbPool.Service._private.Snapshots;

///<summary>What a running <see cref="DbPoolService"/> is doing at a moment: what it runs, its configuration, and each SQL instance it owns,<br/>
/// with the databases there, who holds those it lent, the pools open, and how it lent them in the last minute. The service's<br/>
/// <c>status</c> command prints it, and its web page shows it: <see cref="DbPoolService.SnapshotAsync"/> takes one.</summary>
///<remarks>It travels over the service's protocol to the <c>status</c> command, whatever machine that runs on, in<br/>
/// <see cref="SnapshotTaken"/>, and <c>status --json</c> prints it as it is (<see cref="WriteAsJson"/>): its properties are public for<br/>
/// that JSON, and none holds a credential.</remarks>
sealed class DbPoolServiceSnapshot
{
   ///<summary>Indented, for a person to read as well as a program; its enums by name, as the protocol writes them; and no character escaped<br/>
   /// that JSON doesn't require, such as the <c>+</c> of a <see cref="Version"/>: the JSON goes to a console or a program, never into HTML.</summary>
   static readonly JsonSerializerOptions HowTheJsonIsWritten = new()
   {
      WriteIndented = true,
      Converters = { new JsonStringEnumConverter() },
      Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
   };

   ///<summary>When the snapshot was taken, in UTC.</summary>
   public required DateTime TakenAt { get; init; }

   ///<summary>The version of the service's package, as its assembly's informational version tells it, such as <c>0.27.0-alpha+a1b2c3d</c>.</summary>
   public required string Version { get; init; }

   ///<summary>The name of the machine the service runs on.</summary>
   public required string MachineName { get; init; }

   ///<summary>When the service started, in UTC.</summary>
   public required DateTime RunningSince { get; init; }

   ///<summary>Where the pools reach the service, as a test project's build property <c>CompzeDbPoolService</c> names it: see<br/>
   /// <see cref="DbPoolService.Address"/>.</summary>
   public required string Address { get; init; }

   ///<summary>Where a browser opens the service's web pages, at their overview, or null when its configuration names no<br/>
   /// <see cref="DbPoolServiceConfiguration.WebPagePort"/>.</summary>
   public required string? WebPage { get; init; }

   public required ConfigurationSnapshot Configuration { get; init; }

   ///<summary>Each SQL instance the service's configuration names, in the order of <see cref="ServiceClient._internal.SqlEngine"/>, and of the<br/>
   /// configuration within an engine.</summary>
   public required IReadOnlyList<SqlInstanceSnapshot> Instances { get; init; }

   ///<summary>How long the service had run when the snapshot was taken.</summary>
   internal TimeSpan HasRunFor => TakenAt - RunningSince;

   ///<summary>Writes the snapshot as JSON, as <c>status --json</c> prints it: each public property under its name, times in UTC as ISO 8601,<br/>
   /// durations as <c>[d.]hh:mm:ss[.fffffff]</c>, and enums by name.</summary>
   internal void WriteAsJson(TextWriter writer) => writer.WriteLine(JsonSerializer.Serialize(this, HowTheJsonIsWritten));
}
