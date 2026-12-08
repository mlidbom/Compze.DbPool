# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Set-TestDatabaseServerSettings {
    <#
    .SYNOPSIS
    Gives the SQL Server, PostgreSQL and MySQL of a machine the settings of a test database server, and shows them as they now hold

    .DESCRIPTION
    The servers a DbPool service lends test databases from want settings a production server doesn't have. Each survives a
    restart of its server, and all but PostgreSQL's max_connections take effect at once:

    - Commits that don't wait for the disk:
        SQL Server: DELAYED_DURABILITY = FORCED on model, which each new database takes it from, and on each database
                    already there.
        PostgreSQL: synchronous_commit = off.
        MySQL:      innodb_flush_log_at_trx_commit = 2 and sync_binlog = 0.
      A commit then returns once it is in the server's memory, and reaches the disk within a second or so. Only that
      changes: isolation, locks, deadlocks, what other sessions see and in which order, and errors stay the same. A crash of
      the machine, or on PostgreSQL and SQL Server of the server, loses the last commits, of databases the DbPool empties
      anyway. On threadripper, MySQL's took Compze's suite from 236 s to 147 s on 2026-12-08, and cut the transfer times of
      the drive it shares with the checkouts to a third. CI's servers keep production's settings.
    - Room for the idle connections each test process keeps: max_connections = 2000 on PostgreSQL and MySQL. PostgreSQL
      takes it only at its next restart: the command says so, and leaves the restart to you, for when no tests run.
    - PostgreSQL's lc_messages = 'C': on Windows, each new session otherwise walks every locale Windows knows.

    Compze.DbPool.Service's README explains each.

    On this machine it logs in to SQL Server with your Windows login; on another, with sa. PostgreSQL and MySQL take postgres
    and root. Each of those has the development password, Development!1, as Compze's C-Set-TestDatabaseServers expects.
    It runs the servers' own command-line clients: sqlcmd, psql and mysql.

    It ends by listing each setting as the server now reports it, and fails for a server that doesn't answer or reports a
    setting other than the one it was given, after doing what it can on the others.

    .PARAMETER Computer
    The machine whose servers to set, by name or IPv4 address, such as threadripper. Without it, this machine.

    .EXAMPLE
    C-Set-TestDatabaseServerSettings

    .EXAMPLE
    C-Set-TestDatabaseServerSettings -Computer threadripper
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'A development command whose whole purpose is the settings it is asked for')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidUsingPlainTextForPassword', '', Justification = 'The development password, which the docs publish')]
    param(
        [string]$Computer
    )
    $ErrorActionPreference = 'Stop'
    $machine = Get-TheTestDatabaseServerMachine $Computer

    $failures = [Collections.Generic.List[string]]::new()
    $settings = foreach ($engine in @('SqlServer', 'PostgreSql', 'MySql')) {
        try { & "Set-TestSettingsOf$engine" $machine }
        catch { $failures.Add("$engine on $($machine.Address): $($_.Exception.Message)") }
    }
    $settings | Format-Table Server, Setting, Value, Wanted -AutoSize | Out-Host
    $differing = @($settings | Where-Object { $_.Value -ne $_.Wanted -and -not $_.TakenAtRestart })
    foreach ($setting in $differing) { $failures.Add("$($setting.Server) reports $($setting.Setting) = $($setting.Value), not $($setting.Wanted).") }
    foreach ($setting in @($settings | Where-Object TakenAtRestart)) {
        Write-Warning "$($setting.Server) takes $($setting.Setting) = $($setting.Wanted) at its next restart: restart it when no tests run."
    }
    if ($failures.Count) { throw "Not every test database server setting holds:`n$($failures -join "`n")" }
}

$script:DevelopmentPasswordOfTheTestDatabaseServers = 'Development!1'

# The machine as the clients reach it: this one at localhost, another at its IPv4 address, which is what its PostgreSQL lets in.
# Not a PowerShell class: with one, the command hung before starting any client when Claude Code's PowerShell tool ran it in a
# later call, which imports the module again, as a class's methods keep to the runspace that first compiled them (2026-12-08).
function Get-TheTestDatabaseServerMachine([string]$computer) {
    if (-not $computer) { return [pscustomobject]@{ Address = 'localhost'; IsThisMachine = $true } }
    $ipv4 = [Net.Dns]::GetHostAddresses($computer) | Where-Object AddressFamily -eq 'InterNetwork' | Select-Object -First 1
    if (-not $ipv4) { throw "$computer has no IPv4 address." }
    [pscustomobject]@{ Address = $ipv4.IPAddressToString; IsThisMachine = $false }
}

function Get-TheClientProgram([string]$program, [string]$installedUnder) {
    $onThePath = Get-Command $program -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($onThePath) { return $onThePath.Source }
    $installed = Get-ChildItem -Path $installedUnder -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
    if ($installed) { return $installed.FullName }
    throw "there is no $program on the PATH nor at $installedUnder."
}

function New-TestDatabaseServerSetting([string]$server, [string]$setting, [string]$value, [string]$wanted, [bool]$takenAtRestart = $false) {
    [pscustomobject]@{ Server = $server; Setting = $setting; Value = $value; Wanted = $wanted; TakenAtRestart = $takenAtRestart }
}

function Set-TestSettingsOfSqlServer($machine) {
    $sqlcmd = Get-TheClientProgram 'sqlcmd' 'C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\*\Tools\Binn\SQLCMD.EXE'
    $login = @(if ($machine.IsThisMachine) { '-E' } else { '-U', 'sa' })
    # WITH NO_WAIT: a database that can't take the change at once is left as it is, and reported, rather than waited for.
    $sql = @'
SET NOCOUNT ON;
BEGIN TRY ALTER DATABASE model SET DELAYED_DURABILITY = FORCED WITH NO_WAIT; END TRY BEGIN CATCH END CATCH;
DECLARE @database sysname, @alter nvarchar(max);
DECLARE databases CURSOR LOCAL FAST_FORWARD FOR
   SELECT name FROM sys.databases WHERE database_id > 4 AND state_desc = 'ONLINE' AND delayed_durability_desc <> 'FORCED';
OPEN databases;
FETCH NEXT FROM databases INTO @database;
WHILE @@FETCH_STATUS = 0
BEGIN
   SET @alter = N'ALTER DATABASE ' + QUOTENAME(@database) + N' SET DELAYED_DURABILITY = FORCED WITH NO_WAIT';
   BEGIN TRY EXEC sp_executesql @alter; END TRY BEGIN CATCH END CATCH;
   FETCH NEXT FROM databases INTO @database;
END
SELECT 'model DELAYED_DURABILITY', delayed_durability_desc FROM sys.databases WHERE name = 'model';
SELECT 'databases without DELAYED_DURABILITY = FORCED', CAST(COUNT(*) AS varchar(10)) + COALESCE(': ' + STRING_AGG(name, ', '), '')
FROM sys.databases WHERE database_id > 4 AND state_desc = 'ONLINE' AND delayed_durability_desc <> 'FORCED';
'@
    $env:SQLCMDPASSWORD = $script:DevelopmentPasswordOfTheTestDatabaseServers
    try { $rows = & $sqlcmd -S $machine.Address @login -l 10 -C -b -h -1 -W -s '|' -Q $sql }
    finally { Remove-Item Env:SQLCMDPASSWORD }
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed: $($rows -join ' ')" }
    $reported = ConvertFrom-ReportedSettings $rows
    $name = "SQL Server at $($machine.Address)"
    New-TestDatabaseServerSetting $name 'model DELAYED_DURABILITY' $reported['model DELAYED_DURABILITY'] 'FORCED'
    New-TestDatabaseServerSetting $name 'databases without DELAYED_DURABILITY = FORCED' $reported['databases without DELAYED_DURABILITY = FORCED'] '0'
}

function Set-TestSettingsOfPostgreSql($machine) {
    $psql = Get-TheClientProgram 'psql' 'C:\Program Files\PostgreSQL\*\bin\psql.exe'
    $wanted = [ordered]@{ synchronous_commit = 'off'; lc_messages = 'C'; max_connections = '2000' }
    # Each -c is a statement of its own: ALTER SYSTEM refuses to run in the transaction that one string of several would be.
    Invoke-PsqlOn $machine $psql (@($wanted.GetEnumerator() | ForEach-Object { '-c', "ALTER SYSTEM SET $($_.Key) = '$($_.Value)'" }) + @('-c', 'SELECT pg_reload_conf()')) | Out-Null
    # Read back in a session of its own, which starts with the reloaded configuration.
    $rows = Invoke-PsqlOn $machine $psql @('-c', "SELECT name, setting, pending_restart FROM pg_settings WHERE name IN ($(($wanted.Keys | ForEach-Object { "'$_'" }) -join ', '))")
    $name = "PostgreSQL at $($machine.Address)"
    foreach ($row in @($rows | Where-Object { "$_" -match '^\w+\|.*\|[tf]$' })) {
        $setting, $value, $pendingRestart = "$row" -split '\|'
        New-TestDatabaseServerSetting $name $setting $value $wanted[$setting] ($pendingRestart -eq 't')
    }
}

function Invoke-PsqlOn($machine, [string]$psql, [string[]]$statements) {
    $env:PGPASSWORD = $script:DevelopmentPasswordOfTheTestDatabaseServers
    $env:PGCONNECT_TIMEOUT = '10'
    try { $rows = & $psql -h $machine.Address -U postgres -d postgres -At -F '|' -v ON_ERROR_STOP=1 @statements 2>&1 }
    finally { Remove-Item Env:PGPASSWORD, Env:PGCONNECT_TIMEOUT }
    if ($LASTEXITCODE -ne 0) { throw "psql failed: $($rows -join ' ')" }
    $rows
}

function Set-TestSettingsOfMySql($machine) {
    $mysql = Get-TheClientProgram 'mysql' 'C:\Program Files\MySQL\MySQL Server *\bin\mysql.exe'
    $wanted = [ordered]@{ innodb_flush_log_at_trx_commit = '2'; sync_binlog = '0'; max_connections = '2000' }
    $names = ($wanted.Keys | ForEach-Object { "'$_'" }) -join ', '
    # The value in force and the one persisted for the next start, which differ only if something set the first since.
    $sql = (($wanted.GetEnumerator() | ForEach-Object { "SET PERSIST $($_.Key) = $($_.Value);" }) -join ' ') + @"
 SELECT now.VARIABLE_NAME, IF(now.VARIABLE_VALUE = persisted.VARIABLE_VALUE, now.VARIABLE_VALUE,
                              CONCAT(now.VARIABLE_VALUE, ', persisted: ', COALESCE(persisted.VARIABLE_VALUE, 'nothing')))
 FROM performance_schema.global_variables now
 LEFT JOIN performance_schema.persisted_variables persisted ON persisted.VARIABLE_NAME = now.VARIABLE_NAME
 WHERE now.VARIABLE_NAME IN ($names);
"@
    $env:MYSQL_PWD = $script:DevelopmentPasswordOfTheTestDatabaseServers
    try { $rows = & $mysql -h $machine.Address -u root --connect-timeout=10 --batch --skip-column-names -e $sql 2>&1 }
    finally { Remove-Item Env:MYSQL_PWD }
    if ($LASTEXITCODE -ne 0) { throw "mysql failed: $($rows -join ' ')" }
    $name = "MySQL at $($machine.Address)"
    foreach ($row in @($rows | Where-Object { "$_" -match "^\w+`t" })) {
        $setting, $value = "$row" -split "`t"
        New-TestDatabaseServerSetting $name $setting $value $wanted[$setting]
    }
}

function ConvertFrom-ReportedSettings([string[]]$rows) {
    $reported = @{}
    foreach ($row in $rows) {
        $setting, $value = $row -split '\|', 2
        $reported[$setting] = $value
    }
    $reported
}
