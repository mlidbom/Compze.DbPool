namespace Compze.DbPool.Service._private.Engines;

///<summary>The SQL that empties a SQL Server database of every object a test can create, and turns read-committed snapshot isolation on.</summary>
static class MsSqlDropAllObjects
{
   const string DropAllObjectsStatement = """


                                          DECLARE @statements nvarchar(max)

                                          select @statements = COALESCE(@statements + '
                                          ', '') + statement
                                          FROM (SELECT CASE                                             
                                                  WHEN type = 'AF'                           THEN 'DROP AGGREGATE ' + QUOTENAME(schema_name(schema_id)) + '.' + QUOTENAME(name)
                                                  WHEN type = 'R'                            THEN 'DROP RULE ' + QUOTENAME(schema_name(schema_id)) + '.' + QUOTENAME(name)
                                                  WHEN type = 'SN'                           THEN 'DROP SYNONYM ' + QUOTENAME(schema_name(schema_id)) + '.' + QUOTENAME(name)
                                                  WHEN type = 'U'                            THEN 'DROP TABLE ' + QUOTENAME(schema_name(schema_id)) + '.' + QUOTENAME(name)
                                                  WHEN type = 'V'                            THEN 'DROP VIEW ' + QUOTENAME(schema_name(schema_id)) + '.' + QUOTENAME(name)
                                                  WHEN type IN('C', 'F', 'UQ')               THEN 'ALTER TABLE ' + QUOTENAME(object_schema_name(parent_object_id)) + '.' + QUOTENAME(object_name(parent_object_id)) + ' DROP CONSTRAINT ' + QUOTENAME(name)
                                                  WHEN type IN('FN', 'FS', 'FT', 'IF', 'TF') THEN 'DROP FUNCTION ' + QUOTENAME(schema_name(schema_id)) + '.' + QUOTENAME(name)
                                                  WHEN type IN('P', 'PC')                    THEN 'DROP PROCEDURE ' + QUOTENAME(schema_name(schema_id)) + '.' + QUOTENAME(name)
                                                  WHEN type IN('TA', 'TR')                   THEN 'DROP TRIGGER ' + QUOTENAME(schema_name(schema_id)) + '.' + QUOTENAME(name)
                                              END statement,
                                              type FROM sys.objects) as dropStatements
                                              WHERE statement IS NOT NULL
                                              ORDER BY CASE 
                                          			WHEN type IN('F') THEN 1
                                          			WHEN type IN('C', 'TA', 'TR') THEN 2 
                                          			WHEN type IN('UQ') THEN 3
                                          			ELSE 4
                                          		END

                                          execute sp_executesql @statements

                                          """;

   ///<summary>Turns read-committed snapshot isolation on only when a borrower turned it off: the service creates each database with it on.<br/>
   /// Changing it needs the database to itself, so the change ends every other session in it, such as the idle connections that a<br/>
   /// process keeps to a database it returned: they would keep the change waiting. With it on already, nothing waits for them.</summary>
   const string SetReadCommittedSnapshotOnStatement = """

                                                      IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE database_id = DB_ID() AND is_read_committed_snapshot_on = 1)
                                                      BEGIN
                                                         DECLARE @turnItOn nvarchar(max) = N'ALTER DATABASE ' + QUOTENAME(DB_NAME()) + N' SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE';
                                                         EXEC sp_executesql @turnItOn;
                                                      END
                                                      """;

   internal const string AndSetReadCommittedSnapshotIsolationLevel = DropAllObjectsStatement + SetReadCommittedSnapshotOnStatement;
}
