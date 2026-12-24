# Writes the configuration of the job's DbPool service, which owns $Servers, separated by whitespace: MsSql, MySql or PgSql.
#
# It reaches each server by the master connection string in the environment variable that DbPool's own commands read, such as
# COMPZE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING, or else on localhost with the development password.
param([Parameter(Mandatory)][string]$Servers)

$ErrorActionPreference = 'Stop'

function Get-MasterConnectionString([string]$Variable, [string]$OnLocalhost) {
    $named = [Environment]::GetEnvironmentVariable($Variable)
    if ($named) { $named } else { $OnLocalhost }
}

$folder = "$env:RUNNER_TEMP/dbpool-service"
$configuration = [ordered]@{ ListenOn = '127.0.0.1'; Port = 7531 }
switch (-split $Servers) {
    'PgSql' { $configuration.PostgreSql = Get-MasterConnectionString COMPZE_PGSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING 'Host=localhost;Database=postgres;Username=postgres;Password=Development!1;' }
    'MySql' { $configuration.MySql = Get-MasterConnectionString COMPZE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING 'Server=localhost;Database=mysql;Uid=root;Pwd=Development!1;' }
    'MsSql' {
        $configuration.MicrosoftSql = Get-MasterConnectionString COMPZE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING 'Data Source=localhost;Initial Catalog=master;User Id=sa;Password=Development!1;TrustServerCertificate=True;'
        if ($env:RUNNER_OS -eq 'Windows') {
            # The LocalDB that the job's own account owns (Start-SqlServerLocalDb.ps1), so the service lends the tests Windows logins:
            # a password login costs SQL Server 2025 about 144 ms of processor time, a Windows login about 2.4 ms (the service's README).
            $configuration.MicrosoftSqlWindowsAuthenticationOnThisMachine = $true
            # LocalDB creates a database whose files CREATE DATABASE doesn't name in its account's profile folder, on C:, the runner's
            # operating-system disk, whose writes took 4 to 23 ms on average against under 1 ms on D:, where the job's temporary folder
            # is. In Compze's CI, creating eight databases there took up to 21 s as the tests started, and in three jobs of 2026-12-09
            # no database was ready within the service's 30 s.
            $configuration.MicrosoftSqlDatabaseFolder = (New-Item -ItemType Directory -Force "$folder/sql-server-databases").FullName
        }
    }
}

New-Item -ItemType Directory -Force $folder | Out-Null
$configuration | ConvertTo-Json | Set-Content "$folder/configuration.json"
