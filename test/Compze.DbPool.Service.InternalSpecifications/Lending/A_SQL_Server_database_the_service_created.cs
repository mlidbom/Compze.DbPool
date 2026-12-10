using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Lending;

///<summary>A SQL Server database the service created to lend.</summary>
public class A_SQL_Server_database_the_service_created : DbPoolServiceSpecification
{
   const string OnlySqlServer = "Only SQL Server's databases are specified here.";

   protected string ConnectionString { get; private set; } = "";

   protected override async Task InitializeAsyncInternal()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.MsSql, OnlySqlServer);
      await base.InitializeAsyncInternal();
      ConnectionString = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "created");
   }

   ///<summary>SQL Server Express, and so LocalDB, creates a database with AUTO_CLOSE on, whatever the model database has, and other editions<br/>
   /// with it off: only on those two does a database the service failed to set shut down as its last connection closes, so only there does<br/>
   /// this tell.</summary>
   public class by_default : A_SQL_Server_database_the_service_created
   {
      bool _autoCloseIsOn;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _autoCloseIsOn = await Instance.AutoCloseIsOnInAsync(ConnectionString);
      }

      [PCT] public void stays_open_when_its_last_connection_closes() => _autoCloseIsOn.Must().BeFalse();
   }

   ///<summary>A service whose configuration names a folder for its SQL Server databases' files: see<br/>
   /// <see cref="DbPoolServiceConfiguration.MicrosoftSqlDatabaseFolder"/>. The folder is one below the instance's default folder, so that a<br/>
   /// database created in the default folder is told apart.</summary>
   public class by_a_service_configured_with_a_folder_for_its_databases : A_SQL_Server_database_the_service_created
   {
      string? _folder;
      IReadOnlyList<string> _files = [];

      protected override string? MicrosoftSqlDatabaseFolder => _folder;

      protected override async Task InitializeAsyncInternal()
      {
         Assert.SkipUnless(Instance.Layer == SqlLayer.MsSql, OnlySqlServer);
         _folder = await Instance.FolderBelowTheDefaultDatabaseFolderAsync("compze_dbpool_specifications");
         await base.InitializeAsyncInternal();
         _files = await Instance.FilesOfTheDatabaseAsync(ConnectionString);
      }

      [PCT] public void has_its_data_file_and_its_log_in_that_folder() =>
         new { Folder = _folder, Files = _files }.Must().Satisfy(it => it.Files.Count == 2 && it.Files.All(file => string.Equals(FolderOf(file), it.Folder, StringComparison.OrdinalIgnoreCase)));

      ///<summary>The folder of the file <paramref name="file"/>, a full path on Windows or on Linux, as SQL Server's catalog gives it.</summary>
      static string FolderOf(string file) => file[..file.LastIndexOfAny(['/', '\\'])];
   }
}
