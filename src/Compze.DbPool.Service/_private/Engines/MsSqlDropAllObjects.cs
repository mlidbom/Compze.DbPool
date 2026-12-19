namespace Compze.DbPool.Service._private.Engines;

///<summary>The objects a borrower can leave in a SQL Server database and how to remove them.</summary>
static class MsSqlDropAllObjects
{
   ///<summary>The four system schemas and the schemas of the fixed database roles belong to a new database too.</summary>
   const string BorrowersSchemas = """
                                  FROM sys.schemas
                                  WHERE name NOT IN (N'dbo', N'guest', N'INFORMATION_SCHEMA', N'sys')
                                    AND name NOT IN (SELECT name FROM sys.database_principals WHERE is_fixed_role = 1)
                                  """;

   const string BorrowersXmlCollections = "FROM sys.xml_schema_collections WHERE schema_id <> SCHEMA_ID(N'sys')";

   internal const string ObjectsOutsideSysObjects = $"""
      SELECT 'schema', name, NULL {BorrowersSchemas}
      UNION ALL SELECT 'type', SCHEMA_NAME(schema_id), name FROM sys.types WHERE is_user_defined = 1
      UNION ALL SELECT 'xml schema collection', SCHEMA_NAME(schema_id), name {BorrowersXmlCollections}
      UNION ALL SELECT kind, name, NULL FROM ({OtherDatabaseObjects}) AS other
      """;

   ///<summary>Database objects outside <c>sys.objects</c> for which the service replaces the database. The same query tells a pool<br/>
   /// that declared its schema what its borrower changed.</summary>
   const string OtherDatabaseObjects = """
      SELECT 'database trigger' AS kind, name FROM sys.triggers WHERE parent_class = 0 AND is_ms_shipped = 0
      UNION ALL SELECT 'assembly', name FROM sys.assemblies WHERE is_user_defined = 1
      UNION ALL SELECT 'partition function', name FROM sys.partition_functions
      UNION ALL SELECT 'partition scheme', name FROM sys.partition_schemes
      UNION ALL SELECT 'full-text catalog', name FROM sys.fulltext_catalogs
      UNION ALL SELECT 'full-text stoplist', name FROM sys.fulltext_stoplists
      UNION ALL SELECT 'principal', name FROM sys.database_principals WHERE principal_id > 4 AND is_fixed_role = 0
      UNION ALL SELECT 'certificate', name FROM sys.certificates
      UNION ALL SELECT 'asymmetric key', name FROM sys.asymmetric_keys
      UNION ALL SELECT 'symmetric key', name FROM sys.symmetric_keys
      UNION ALL SELECT 'database scoped credential', name FROM sys.database_scoped_credentials
      UNION ALL SELECT 'external data source', name FROM sys.external_data_sources
      UNION ALL SELECT 'external file format', name FROM sys.external_file_formats
      """;

   ///<summary>Only drop objects whose dependencies the order in <see cref="DropStatements"/> covers. Constraints and DML triggers<br/>
   /// go with their tables, except foreign keys which must go first. A stand-alone default has no parent. Schema binding can<br/>
   /// require an arbitrary order, and temporal tables can keep one another from being dropped.</summary>
   const string NeedsANewDatabase = $"""
      EXISTS (SELECT 1 FROM sys.objects WHERE is_ms_shipped = 0
              AND (type NOT IN ('U', 'PK', 'UQ', 'C', 'D', 'F', 'TR', 'V', 'P', 'FN', 'IF', 'TF', 'SN', 'SO', 'TT')
                   OR (type = 'D' AND parent_object_id = 0)))
      OR EXISTS (SELECT 1 FROM sys.sql_modules WHERE is_schema_bound = 1)
      OR EXISTS (SELECT 1 FROM sys.tables WHERE temporal_type <> 0)
      OR EXISTS ({OtherDatabaseObjects})
      """;

   const string DropStatements = $"""
      SELECT 1 AS step, N'ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(parent_object_id)) + N'.' + QUOTENAME(OBJECT_NAME(parent_object_id))
                        + N' DROP CONSTRAINT ' + QUOTENAME(name) AS statement
      FROM sys.foreign_keys WHERE is_ms_shipped = 0
      UNION ALL
      SELECT CASE WHEN type = 'U' THEN 2 ELSE 3 END,
                N'DROP ' + CASE type WHEN 'U' THEN N'TABLE' WHEN 'V' THEN N'VIEW' WHEN 'P' THEN N'PROCEDURE'
                                     WHEN 'SN' THEN N'SYNONYM' ELSE N'FUNCTION' END
                + N' ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name)
      FROM sys.objects WHERE is_ms_shipped = 0 AND type IN ('U', 'V', 'P', 'SN', 'FN', 'IF', 'TF')
      UNION ALL
      SELECT 4, N'DROP SEQUENCE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) FROM sys.sequences WHERE is_ms_shipped = 0
      UNION ALL
      SELECT CASE WHEN is_table_type = 1 THEN 5 ELSE 6 END, N'DROP TYPE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name)
      FROM sys.types WHERE is_user_defined = 1
      UNION ALL
      SELECT 7, N'DROP XML SCHEMA COLLECTION ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) {BorrowersXmlCollections}
      UNION ALL
      SELECT 8, N'DROP SCHEMA ' + QUOTENAME(name) {BorrowersSchemas}
      """;

   ///<summary>Returns a bit, true when the database was emptied. Restoring read-committed snapshot isolation ends idle sessions,<br/>
   /// so do it only if the borrower turned it off.</summary>
   internal const string TryResetInPlace = $"""
      IF {NeedsANewDatabase}
      BEGIN
         SELECT CAST(0 AS bit);
         RETURN;
      END;

      DECLARE @drops nvarchar(max);
      SELECT @drops = STRING_AGG(CAST(statement AS nvarchar(max)), N';') WITHIN GROUP (ORDER BY step)
      FROM ({DropStatements}) AS drops;
      IF @drops IS NOT NULL EXEC sys.sp_executesql @drops;

      IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE database_id = DB_ID() AND is_read_committed_snapshot_on = 1)
      BEGIN
         DECLARE @turnItOn nvarchar(max) = N'ALTER DATABASE ' + QUOTENAME(DB_NAME()) + N' SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE';
         EXEC sys.sp_executesql @turnItOn;
      END;
      SELECT CAST(1 AS bit);
      """;
}
