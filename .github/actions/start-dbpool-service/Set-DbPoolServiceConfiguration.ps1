# Writes the configuration of the job's DbPool service, which owns $Servers, separated by whitespace: MsSql, MySql or PgSql.
#
# It reaches each by the master connection string that DatabaseServers.ps1 gives it.
param([Parameter(Mandatory)][string]$Servers)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/DatabaseServers.ps1"

$folder = "$env:RUNNER_TEMP/dbpool-service"
$configuration = [ordered]@{ ListenOn = '127.0.0.1'; Port = 7531 }
switch (-split $Servers) {
    'PgSql' { $configuration.PostgreSql = Get-MasterConnectionString PgSql }
    'MySql' { $configuration.MySql = Get-MasterConnectionString MySql }
    'MsSql' {
        $configuration.MicrosoftSql = Get-MasterConnectionString MsSql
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
