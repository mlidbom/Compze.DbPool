# The database servers the job's DbPool service can own, by what the action's input servers calls each, and where the action finds
# each: for the action's scripts to dot-source.

$databaseServers = [ordered]@{
    MsSql = @{
        Title = 'SQL Server'
        Port = 1433
        MasterConnectionStringVariable = 'COMPZE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING'
        MasterConnectionStringOnLocalhost = 'Data Source=localhost;Initial Catalog=master;User Id=sa;Password=Development!1;TrustServerCertificate=True;'
    }
    MySql = @{
        Title = 'MySQL'
        Port = 3306
        MasterConnectionStringVariable = 'COMPZE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING'
        MasterConnectionStringOnLocalhost = 'Server=localhost;Database=mysql;Uid=root;Pwd=Development!1;'
    }
    PgSql = @{
        Title = 'PostgreSQL'
        Port = 5432
        MasterConnectionStringVariable = 'COMPZE_PGSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING'
        MasterConnectionStringOnLocalhost = 'Host=localhost;Database=postgres;Username=postgres;Password=Development!1;'
    }
}

# The master connection string the service owns $Server with: the one in the environment variable that DbPool's own commands read, or
# else one with the development password, on localhost.
function Get-MasterConnectionString([string]$Server) {
    $named = Get-MasterConnectionStringTheJobNames $Server
    if ($named) { $named } else { $databaseServers[$Server].MasterConnectionStringOnLocalhost }
}

# Which $Server the job itself provides, as a log line can say it, or nothing when it provides none.
function Get-ServerTheJobProvides([string]$Server) {
    $port = $databaseServers[$Server].Port
    if (Get-MasterConnectionStringTheJobNames $Server) { "the one that $($databaseServers[$Server].MasterConnectionStringVariable) names" }
    elseif (Test-Connection localhost -IPv4 -TcpPort $port -Quiet) { "the one that answers at port $port of localhost" }
}

function Get-MasterConnectionStringTheJobNames([string]$Server) {
    [Environment]::GetEnvironmentVariable($databaseServers[$Server].MasterConnectionStringVariable)
}
