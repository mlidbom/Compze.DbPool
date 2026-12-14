# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Set-TestDatabaseServerSettings {
    <#
    .SYNOPSIS
    Gives the SQL Server, PostgreSQL and MySQL of a machine the settings of a test database server, and shows them as they now hold

    .DESCRIPTION
    The servers a DbPool service lends test databases from want settings a production server doesn't have. Each survives a
    restart of its server, and all but PostgreSQL's max_connections take effect at once:

    - Commits that wait for the disk, as each server is installed, since the servers hold more than test databases: a
      DbPool service sets PostgreSQL's per session and SQL Server's per database, as a pool asks, and lends the MySQL pools
      that ask for commits that don't wait from a second MySQL server, which C-Install-DelayedMySqlServer installs. The
      command sets back what it set from 2026-12-08 to 2026-12-14, when it had every commit not wait:
        SQL Server: DELAYED_DURABILITY = DISABLED on model, which each new database takes it from, and on each database
                    already there but those of DbPool's pools, <pool name>_<number>, which the service sets as it lends them.
        PostgreSQL: synchronous_commit back to its default, on: ALTER SYSTEM RESET.
        MySQL:      innodb_flush_log_at_trx_commit and sync_binlog back to their defaults, 1 and 1: RESET PERSIST.
    - Room for the idle connections each test process keeps: max_connections = 2000 on PostgreSQL and MySQL. PostgreSQL
      takes it only at its next restart: the command says so, and leaves the restart to you, for when no tests run.
    - PostgreSQL's lc_messages = 'C': on Windows, each new session otherwise walks every locale Windows knows.
    - PostgreSQL's autovacuum_naptime = 600 seconds: autovacuum otherwise starts a worker process for each database every
      minute, about 145 process starts a minute for the pool's 118 databases on an idle machine, each one scanned by
      Defender. Databases the DbPool resets need no vacuum that often.
    - Windows logins for the tests on the machine: you, as an account of the SQL Server's machine, get a Windows login that is
      a sysadmin, and the DbPool service installed on the machine lends a pool of a process on Windows there a connection
      with Windows authentication (MicrosoftSqlWindowsAuthenticationOnThisMachine): SQL Server 2025 checks a password with
      PBKDF2 at each login, which took two-thirds of threadripper's SQL Server's processor time in Compze's suite on
      2026-12-08. The service restarts for it at a moment no pool is connected, once, unless it has the setting already.
      Pools on other machines keep the password login: Windows authentication between two machines with no domain fails.

    Compze.DbPool.Service's README explains each.

    On this machine it logs in to SQL Server with your Windows login; on another, with sa. PostgreSQL and MySQL take postgres
    and root. Each of those has the development password, Development!1.
    It runs the servers' own command-line clients: sqlcmd, psql and mysql.

    It ends by listing each setting as the server now reports it, and fails for a server that doesn't answer or reports a
    setting other than the one it was given, after doing what it can on the others.

    .PARAMETER Computer
    The machine whose servers to set, by name or IPv4 address, such as threadripper. Without it, this machine, or the machine
    of -Session.

    .PARAMETER Session
    An open PowerShell remoting session on another machine, to configure the DbPool service installed there: without it, the
    command sets that machine's servers, and fails for its service. The caller opens and closes the session.

    .PARAMETER PatienceWithClients
    How long to wait for the DbPool service's last client to go before giving up its restart, changing nothing there.

    .EXAMPLE
    C-Set-TestDatabaseServerSettings

    .EXAMPLE
    ssh threadripper 'Import-Module C:/Dev/AgentTMP/runs/Compze.DbPool/<branch>/DevScripts/Compze.DbPool.psm1 -DisableNameChecking -ErrorAction Stop; C-Set-TestDatabaseServerSettings'
    Use the prepared DbPool checkout from the running-on-threadripper skill in place of <branch>.
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'A development command whose whole purpose is the settings it is asked for')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidUsingPlainTextForPassword', '', Justification = 'The development password, which the docs publish')]
    param(
        [string]$Computer,
        [System.Management.Automation.Runspaces.PSSession]$Session,
        [TimeSpan]$PatienceWithClients = [TimeSpan]::FromMinutes(90)
    )
    $ErrorActionPreference = 'Stop'
    if ($Session -and -not $Computer) { $Computer = $Session.ComputerName }
    $machine = Get-TheTestDatabaseServerMachine $Computer

    $failures = [Collections.Generic.List[string]]::new()
    $settings = foreach ($engine in @('SqlServer', 'PostgreSql', 'MySql')) {
        try { & "Set-TestSettingsOf$engine" $machine }
        catch { $failures.Add("$engine on $($machine.Address): $($_.Exception.Message)") }
    }
    $settings = @($settings) + @(
        try {
            if ($machine.IsThisMachine) { Set-WindowsAuthenticationInTheInstalledDbPoolService $PatienceWithClients }
            elseif ($Session) { Invoke-InstalledDbPoolServiceCommandThrough $Session $PSCommandPath 'Set-WindowsAuthenticationInTheInstalledDbPoolService' @{ PatienceWithClients = $PatienceWithClients } }
            else { throw 'turning on its Windows authentication takes a remoting session on its machine: -Session.' }
        }
        catch { $failures.Add("The DbPool service installed on $($machine.Address): $($_.Exception.Message)") })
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
    # A database of a DbPool pool is named <pool name>_<a number of 6 to 18 digits>: the nested CASE tests the digits only after
    # finding an underscore where they would start, as RIGHT fails for a negative length.
    # The Windows login is yours, as the account of your name on the server's machine, which runs the tests there.
    $sql = @"
SET NOCOUNT ON;
BEGIN TRY ALTER DATABASE model SET DELAYED_DURABILITY = DISABLED WITH NO_WAIT; END TRY BEGIN CATCH END CATCH;
DECLARE @others TABLE (name sysname);
INSERT @others
SELECT name FROM sys.databases
WHERE database_id > 4 AND state_desc = 'ONLINE' AND delayed_durability_desc <> 'DISABLED'
  AND CASE WHEN CHARINDEX('_', REVERSE(name)) NOT BETWEEN 7 AND 19 THEN 0
           WHEN RIGHT(name, CHARINDEX('_', REVERSE(name)) - 1) LIKE '%[^0-9]%' THEN 0
           ELSE 1 END = 0;
DECLARE @database sysname, @alter nvarchar(max);
DECLARE databases CURSOR LOCAL FAST_FORWARD FOR SELECT name FROM @others;
OPEN databases;
FETCH NEXT FROM databases INTO @database;
WHILE @@FETCH_STATUS = 0
BEGIN
   SET @alter = N'ALTER DATABASE ' + QUOTENAME(@database) + N' SET DELAYED_DURABILITY = DISABLED WITH NO_WAIT';
   BEGIN TRY EXEC sp_executesql @alter; END TRY BEGIN CATCH END CATCH;
   FETCH NEXT FROM databases INTO @database;
END
SELECT 'model DELAYED_DURABILITY', delayed_durability_desc FROM sys.databases WHERE name = 'model';
SELECT 'databases but DbPool''s without DELAYED_DURABILITY = DISABLED', CAST(COUNT(*) AS varchar(10)) + COALESCE(': ' + STRING_AGG(name, ', '), '')
FROM sys.databases WHERE name IN (SELECT name FROM @others) AND delayed_durability_desc <> 'DISABLED';
DECLARE @account sysname = CAST(SERVERPROPERTY('MachineName') AS sysname) + N'\' + N'$($env:USERNAME -replace "'", "''")';
DECLARE @createTheLogin nvarchar(max) = N'CREATE LOGIN ' + QUOTENAME(@account) + N' FROM WINDOWS';
DECLARE @makeItASysadmin nvarchar(max) = N'ALTER SERVER ROLE sysadmin ADD MEMBER ' + QUOTENAME(@account);
IF SUSER_ID(@account) IS NULL EXEC sp_executesql @createTheLogin;
IF IS_SRVROLEMEMBER('sysadmin', @account) IS NULL OR IS_SRVROLEMEMBER('sysadmin', @account) <> 1 EXEC sp_executesql @makeItASysadmin;
SELECT 'Windows login of the tests', @account + CASE WHEN IS_SRVROLEMEMBER('sysadmin', @account) = 1 THEN ', sysadmin' ELSE ', no sysadmin' END;
"@
    $env:SQLCMDPASSWORD = $script:DevelopmentPasswordOfTheTestDatabaseServers
    try { $rows = & $sqlcmd -S $machine.Address @login -l 10 -C -b -h -1 -W -s '|' -Q $sql }
    finally { Remove-Item Env:SQLCMDPASSWORD }
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed: $($rows -join ' ')" }
    $reported = ConvertFrom-ReportedSettings $rows
    $name = "SQL Server at $($machine.Address)"
    New-TestDatabaseServerSetting $name 'model DELAYED_DURABILITY' $reported['model DELAYED_DURABILITY'] 'DISABLED'
    $others = "databases but DbPool's without DELAYED_DURABILITY = DISABLED"
    New-TestDatabaseServerSetting $name $others $reported[$others] '0'
    $windowsLogin = $reported['Windows login of the tests']
    New-TestDatabaseServerSetting $name 'Windows login of the tests' $windowsLogin (($windowsLogin -replace ', .*$', '') + ', sysadmin')
}

# Turns on MicrosoftSqlWindowsAuthenticationOnThisMachine in the configuration of the DbPool service installed on this machine,
# unless it is on already, restarting the service at a moment no pool is connected to it, and returns it as a setting of the
# command's table. It refuses a service of a version that refuses the setting, as it would refuse to start, and one whose
# configuration names no SQL Server, which it would refuse too.
function Set-WindowsAuthenticationInTheInstalledDbPoolService([TimeSpan]$PatienceWithClients) {
    $setting = 'MicrosoftSqlWindowsAuthenticationOnThisMachine'
    $installed = Get-InstalledDbPoolService
    $configuration = [IO.File]::ReadAllText($installed.ConfigurationFile)
    if ($configuration -notmatch "`"$setting`"\s*:\s*true") {
        if ($configuration -notmatch '"MicrosoftSql"\s*:') { throw "its configuration, $($installed.ConfigurationFile), names no SQL Server, MicrosoftSql, to turn $setting on for." }
        $version = Get-VersionOfTheInstalledDbPoolService $installed
        if ([version]($version -replace '-.*$', '') -lt [version]'0.28.0') { throw "it is of version $version, which refuses ${setting}: update it to 0.28.0-alpha or later first, with C-Update-InstalledDbPoolService." }
        Restart-InstalledDbPoolServiceWithNoClientConnected $PatienceWithClients {
            param($installed)
            Set-ValueInTheDbPoolServiceConfiguration $installed.ConfigurationFile $setting 'true'
        }
    }
    New-TestDatabaseServerSetting "DbPool service on $env:COMPUTERNAME" $setting 'true' 'true'
}

function Set-TestSettingsOfPostgreSql($machine) {
    $psql = Get-TheClientProgram 'psql' 'C:\Program Files\PostgreSQL\*\bin\psql.exe'
    $set = [ordered]@{ lc_messages = 'C'; max_connections = '2000'; autovacuum_naptime = '600' }
    $setBackToTheirDefaults = [ordered]@{ synchronous_commit = 'on' }
    # Each -c is a statement of its own: ALTER SYSTEM refuses to run in the transaction that one string of several would be.
    $statements = @($set.GetEnumerator() | ForEach-Object { '-c', "ALTER SYSTEM SET $($_.Key) = '$($_.Value)'" }) +
                  @($setBackToTheirDefaults.Keys | ForEach-Object { '-c', "ALTER SYSTEM RESET $_" }) + @('-c', 'SELECT pg_reload_conf()')
    Invoke-PsqlOn $machine $psql $statements | Out-Null
    # Read back in a session of its own, which starts with the reloaded configuration.
    $wanted = $set + $setBackToTheirDefaults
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
    $set = [ordered]@{ max_connections = '2000' }
    $setBackToTheirDefaults = [ordered]@{ innodb_flush_log_at_trx_commit = '1'; sync_binlog = '1' }
    $wanted = $set + $setBackToTheirDefaults
    $names = ($wanted.Keys | ForEach-Object { "'$_'" }) -join ', '
    # The value in force, and the one persisted for the next start where it differs: one set back to its default has none persisted.
    $sql = (@($set.GetEnumerator() | ForEach-Object { "SET PERSIST $($_.Key) = $($_.Value);" }) +
            @($setBackToTheirDefaults.Keys | ForEach-Object { "RESET PERSIST IF EXISTS $_; SET GLOBAL $_ = DEFAULT;" }) -join ' ') + @"
 SELECT now.VARIABLE_NAME, IF(persisted.VARIABLE_VALUE IS NULL OR now.VARIABLE_VALUE = persisted.VARIABLE_VALUE, now.VARIABLE_VALUE,
                              CONCAT(now.VARIABLE_VALUE, ', persisted: ', persisted.VARIABLE_VALUE))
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
