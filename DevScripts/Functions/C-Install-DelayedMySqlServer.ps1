# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Install-DelayedMySqlServer {
    <#
    .SYNOPSIS
    Installs a second MySQL server on this machine, whose commits don't wait for the disk, for fast tests, beside the MySQL server as installed

    .DESCRIPTION
    A MySQL server sets how its commits wait for the disk for every database on it, and refuses either setting for a session.
    The MySQL server installed on a machine keeps MySQL's defaults, whose commits wait for the disk, as production's do: it may
    hold more than test databases. So a DbPool service lends the pools that ask for commits that don't wait,
    CommitDurability.Delayed, from a second MySQL server set up for speed, which this installs:

    - From the MySQL already installed for the Windows service -BesideService, MySQL97 unless given: no new software.
    - Its own folder, %ProgramData%\MySQL\<ServiceName>, with its data folder and configuration file, and its own port, 3307
      unless given. No X Protocol listener.
    - Commits that don't wait for the disk: innodb_flush_log_at_trx_commit = 2 and sync_binlog = 0, persisted. A commit then
      returns once it is in the server's memory, and reaches the disk within a second or so: a crash of the machine loses the
      last commits, of test databases, which a DbPool service empties anyway. Binary logs kept for a day.
    - Room for 2,000 connections, as DbPool's test servers have.
    - The development login of the server beside it: root, with the development password, Development!1, from each host the
      root of that server may log in from.
    - A Windows service, <ServiceName>, MySQL97Delayed unless given, that starts with Windows, as NetworkService, as the MySQL
      beside it runs; and a firewall rule letting other machines reach its port, where one lets them reach the port of the
      MySQL beside it.

    It replaces each second MySQL server of -Replacing it finds, which an earlier version of this command installed: its Windows
    service, its firewall rule and its folder go, databases included. They are test databases: a DbPool service that owned the
    server it replaces loses its lock as that server stops, and takes the new one's once it answers at the port, finding none of
    its pool's databases there, so it creates them anew.

    Registering the service, removing one it replaces, and the firewall rule, need elevation: without it, the command does those
    steps in a process of their own, elevated through a UAC prompt, and the rest unelevated. A second run changes nothing, and so
    does a run with everything in place, which needs no elevation.

    It ends by listing each setting as the server reports it, and fails for one other than wanted.

    A DbPool service lends from it once its configuration names it beside the MySQL server as installed:
    "MySql": ["<the server as installed>", "<this one>"]. From 0.36.0-alpha on, the service lends it the pools that ask for
    CommitDurability.Fastest, the default, wherever the configuration names it; before, the first configured lent them.

    .PARAMETER ServiceName
    The name of the Windows service, and of the server's folder under %ProgramData%\MySQL.

    .PARAMETER Port
    The port the server listens at.

    .PARAMETER BesideService
    The Windows service of the MySQL whose installation the server runs from, and whose root logins it copies.

    .PARAMETER Replacing
    The Windows services of the second MySQL servers this one replaces, where it finds them: MySQL97Durable, whose commits waited
    for the disk, which this command installed until 2026-12-14, when the server as installed was the one set up for speed.

    .EXAMPLE
    C-Install-DelayedMySqlServer

    .EXAMPLE
    ssh threadripper 'Import-Module C:/Dev/AgentTMP/runs/Compze.DbPool/<branch>/DevScripts/Compze.DbPool.psm1 -DisableNameChecking -ErrorAction Stop; C-Install-DelayedMySqlServer'
    Over ssh the command runs elevated already. Use the prepared DbPool checkout from the running-on-threadripper skill in place
    of <branch>.
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'A development command whose whole purpose is the server it installs')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidUsingPlainTextForPassword', '', Justification = 'The development password, which the docs publish')]
    param(
        [string]$ServiceName = 'MySQL97Delayed',
        [int]$Port = 3307,
        [string]$BesideService = 'MySQL97',
        [string[]]$Replacing = @('MySQL97Durable')
    )
    $ErrorActionPreference = 'Stop'
    $server = Get-TheDelayedMySqlServer $ServiceName $Port $BesideService $Replacing

    New-Item -ItemType Directory -Force -Path $server.Folder | Out-Null
    $configurationChanged = Set-TheConfigurationOfTheDelayedMySqlServer $server
    Initialize-TheDataFolderOfTheDelayedMySqlServer $server

    if (Get-WhatTheDelayedMySqlServerLacksThatTakesElevation $server $configurationChanged) {
        if (Test-ThisPromptIsElevated) { Install-WhatTheDelayedMySqlServerLacksAndStartIt $server $configurationChanged }
        else { Invoke-TheElevatedStepsBehindAUacPrompt $server $configurationChanged }
    }
    Wait-UntilTheDelayedMySqlServerTakesConnections $server
    $settings = @(Set-TheLoginsAndSettingsOfTheDelayedMySqlServer $server)
    $settings | Format-Table Server, Setting, Value, Wanted -AutoSize | Out-Host
    $differing = @($settings | Where-Object { $_.Value -ne $_.Wanted })
    if ($differing) { throw "Not every setting of $($server.ServiceName) holds:`n$(($differing | ForEach-Object { "$($_.Setting) is $($_.Value), not $($_.Wanted)." }) -join "`n")" }
}

# The server to install, from the Windows service of the MySQL beside it: where its programs are, where its own folder, data
# folder and configuration file go, and the Windows services of the servers it replaces.
function Get-TheDelayedMySqlServer([string]$serviceName, [int]$port, [string]$besideService, [string[]]$replacing) {
    $beside = Get-CimInstance Win32_Service -Filter "Name = '$besideService'"
    if (-not $beside) { throw "There is no Windows service $besideService, whose MySQL the server would run from: name it with -BesideService." }
    if ($beside.PathName -notmatch '^"(?<mysqld>[^"]*mysqld\.exe)"') { throw "$besideService runs $($beside.PathName), not a mysqld.exe this command knows." }
    $mysqld = $Matches['mysqld']
    $bin = Split-Path -Parent $mysqld
    $folder = Join-Path $env:ProgramData "MySQL\$serviceName"
    [pscustomobject]@{
        ServiceName        = $serviceName
        Port               = $port
        BesideService      = $besideService
        BesidePort         = Get-ThePortOf $beside.PathName
        Replacing          = @($replacing)
        Mysqld             = $mysqld
        Mysql              = Join-Path $bin 'mysql.exe'
        BaseFolder         = Split-Path -Parent $bin
        Folder             = $folder
        DataFolder         = Join-Path $folder 'Data'
        ConfigurationFile  = Join-Path $folder 'my.ini'
        BinaryPathName     = "`"$mysqld`" --defaults-file=`"$(Join-Path $folder 'my.ini')`" $serviceName"
        Account            = 'NT AUTHORITY\NetworkService'
    }
}

# The port of the MySQL whose service runs $pathName, from its configuration file: 3306, MySQL's default, when it names none.
function Get-ThePortOf([string]$pathName) {
    if ($pathName -match '--defaults-file="(?<file>[^"]+)"' -and (Test-Path $Matches['file'])) {
        $inTheServerSection = $false
        foreach ($line in Get-Content $Matches['file']) {
            if ($line -match '^\s*\[(?<section>[^\]]+)\]') { $inTheServerSection = $Matches['section'] -eq 'mysqld' }
            elseif ($inTheServerSection -and $line -match '^\s*port\s*=\s*(?<port>\d+)') { return [int]$Matches['port'] }
        }
    }
    3306
}

# Writes the server's configuration file, unless it holds that already: returns whether it changed, which a running server takes
# at its restart. The settings of its commits and connections are persisted in the server itself, by Set-TheLoginsAndSettingsOfTheDelayedMySqlServer.
function Set-TheConfigurationOfTheDelayedMySqlServer($server) {
    $configuration = @"
# The MySQL server whose commits don't wait for the disk, for fast tests, beside the server of $($server.BesideService), which
# C-Install-DelayedMySqlServer of Compze.DbPool's development commands installed. A DbPool service lends its databases to the
# pools that ask for CommitDurability.Delayed. Its commits' settings and its limit of connections are persisted in the server:
# SET PERSIST.
[mysqld]
port=$($server.Port)
mysqlx=OFF
basedir="$($server.BaseFolder -replace '\\', '/')"
datadir="$($server.DataFolder -replace '\\', '/')"
log-error="$((Join-Path $server.Folder "$($server.ServiceName).err") -replace '\\', '/')"
binlog_expire_logs_seconds=86400
lower_case_table_names=1
"@
    if ((Test-Path $server.ConfigurationFile) -and (Get-Content -Raw $server.ConfigurationFile) -eq $configuration) { return $false }
    Set-Content -Path $server.ConfigurationFile -Value $configuration -NoNewline -Encoding ascii
    $true
}

# Creates the server's system tables in its data folder, with a root login of no password, unless the folder holds them already.
function Initialize-TheDataFolderOfTheDelayedMySqlServer($server) {
    if ((Test-Path $server.DataFolder) -and (Get-ChildItem $server.DataFolder -Force | Select-Object -First 1)) { return }
    $output = & $server.Mysqld "--defaults-file=$($server.ConfigurationFile)" --initialize-insecure --console 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Initializing the data folder $($server.DataFolder) failed: $($output -join "`n")" }
}

function Test-ThisPromptIsElevated {
    ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# What the server lacks that only an elevated prompt can give it: the servers it replaces gone, its account's rights in its folder,
# its Windows service as it should be, running, and restarted for a configuration that changed, and the firewall rule for its port,
# where the MySQL beside it has one.
function Get-WhatTheDelayedMySqlServerLacksThatTakesElevation($server, [bool]$configurationChanged) {
    foreach ($replaced in @(Get-TheServersTheDelayedMySqlServerReplaces $server)) { "$($replaced.ServiceName), the server it replaces, removed" }
    if (-not (Test-TheAccountHasFullControlOf $server.Account $server.Folder)) { "full control of $($server.Folder) for $($server.Account)" }
    $service = Get-CimInstance Win32_Service -Filter "Name = '$($server.ServiceName)'"
    if (-not $service) { "the Windows service $($server.ServiceName)" }
    elseif ($service.PathName -ne $server.BinaryPathName -or $service.StartMode -ne 'Auto' -or $service.StartName -ne $server.Account) {
        "the Windows service $($server.ServiceName) set up as it should be: it runs $($service.PathName), starts $($service.StartMode), as $($service.StartName)"
    }
    elseif ($service.State -ne 'Running') { "the Windows service $($server.ServiceName) started" }
    elseif ($configurationChanged) { "the Windows service $($server.ServiceName) restarted, for its changed configuration" }
    if ((Test-TheFirewallLetsInPort $server.BesidePort) -and -not (Test-TheFirewallLetsInPort $server.Port)) { "a firewall rule letting other machines reach port $($server.Port), as port $($server.BesidePort) has" }
}

# The servers of $server.Replacing still on the machine: each with its Windows service, if it is still registered, and the folder an
# earlier version of this command gave it, %ProgramData%\MySQL\<its service>, if it is still there.
function Get-TheServersTheDelayedMySqlServerReplaces($server) {
    foreach ($serviceName in $server.Replacing) {
        $service = Get-CimInstance Win32_Service -Filter "Name = '$serviceName'"
        $folder = Join-Path $env:ProgramData "MySQL\$serviceName"
        if ($service -and $service.PathName -notmatch [regex]::Escape("--defaults-file=`"$(Join-Path $folder 'my.ini')`"")) {
            throw "The Windows service $serviceName, which the server would replace, runs $($service.PathName), not a server of the folder $folder, as an earlier version of this command installed it: remove it yourself, or leave it out of -Replacing."
        }
        if ($service -or (Test-Path $folder)) { [pscustomobject]@{ ServiceName = $serviceName; IsRegistered = [bool]$service; Folder = $folder } }
    }
}

function Test-TheAccountHasFullControlOf([string]$account, [string]$folder) {
    $sid = ([Security.Principal.NTAccount]$account).Translate([Security.Principal.SecurityIdentifier])
    $fullControl = [Security.AccessControl.FileSystemRights]::FullControl
    $inherited = [Security.AccessControl.InheritanceFlags]'ContainerInherit, ObjectInherit'
    [bool](@((Get-Acl $folder).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier])) | Where-Object {
        $_.AccessControlType -eq 'Allow' -and $_.IdentityReference -eq $sid -and
        ($_.FileSystemRights -band $fullControl) -eq $fullControl -and ($_.InheritanceFlags -band $inherited) -eq $inherited
    })
}

function Test-TheFirewallLetsInPort([int]$port) {
    # The rules in effect, from the active store, with their port filters: Get-NetFirewallPortFilter alone, without elevation, misses
    # rules it can't read and fails for them, and it missed one this command had just added (2026-12-14). The persistent store took
    # 23 s to read so, the active store under a second.
    [bool](Get-NetFirewallRule -Direction Inbound -Action Allow -Enabled True -PolicyStore ActiveStore -ErrorAction SilentlyContinue |
           Get-NetFirewallPortFilter -ErrorAction SilentlyContinue | Where-Object { $_.Protocol -eq 'TCP' -and $_.LocalPort -contains "$port" })
}

# Runs Install-WhatTheDelayedMySqlServerLacksAndStartIt in a process of its own, elevated through a UAC prompt, with no window, and
# waits for it: throws what it failed with, or that the prompt was declined.
function Invoke-TheElevatedStepsBehindAUacPrompt($server, [bool]$configurationChanged) {
    $failure = Join-Path ([IO.Path]::GetTempPath()) "C-Install-DelayedMySqlServer-$PID.failure.txt"
    Remove-Item $failure -ErrorAction SilentlyContinue
    $replacing = ($server.Replacing | ForEach-Object { "'$_'" }) -join ', '
    $script = @"
`$ErrorActionPreference = 'Stop'
try {
    `$module = Import-Module '$(Join-Path $script:RepositoryRoot 'DevScripts\Compze.DbPool.psm1')' -DisableNameChecking -PassThru
    & `$module {
        param([string]`$serviceName, [int]`$port, [string]`$besideService, [string[]]`$replacing, [bool]`$configurationChanged)
        Install-WhatTheDelayedMySqlServerLacksAndStartIt (Get-TheDelayedMySqlServer `$serviceName `$port `$besideService `$replacing) `$configurationChanged
    } '$($server.ServiceName)' $($server.Port) '$($server.BesideService)' @($replacing) `$$configurationChanged
}
catch {
    `$_ | Out-String | Set-Content -Path '$failure'
    exit 1
}
"@
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
    $elevated = Start-Process -FilePath (Get-Process -Id $PID).Path -Verb RunAs -WindowStyle Hidden -Wait -PassThru -ArgumentList '-NoProfile', '-EncodedCommand', $encoded
    if ($elevated.ExitCode -ne 0) { throw "The elevated steps of installing $($server.ServiceName) failed: $(Get-Content -Raw $failure -ErrorAction SilentlyContinue)" }
}

# Gives the server what Get-WhatTheDelayedMySqlServerLacksThatTakesElevation found it lacks, and starts it, or restarts it for a
# configuration that changed: in an elevated process.
function Install-WhatTheDelayedMySqlServerLacksAndStartIt($server, [bool]$configurationChanged) {
    foreach ($replaced in @(Get-TheServersTheDelayedMySqlServerReplaces $server)) { Remove-TheServerTheDelayedMySqlServerReplaces $replaced }
    Install-WhatTheDelayedMySqlServerLacks $server
    Start-TheDelayedMySqlServer $server -Restart:$configurationChanged
}

# Stops the server, removes its Windows service and the firewall rules an earlier version of this command gave it, and deletes its
# folder, databases included: in an elevated prompt, as the files its server wrote are NetworkService's.
function Remove-TheServerTheDelayedMySqlServerReplaces($replaced) {
    if ($replaced.IsRegistered) {
        Stop-Service -Name $replaced.ServiceName
        $output = & sc.exe delete $replaced.ServiceName 2>&1
        if ($LASTEXITCODE -ne 0) { throw "Removing the Windows service $($replaced.ServiceName) failed: $($output -join ' ')" }
    }
    Get-NetFirewallRule -Description "$($replaced.ServiceName): *" -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    if (Test-Path $replaced.Folder) { Remove-Item -Recurse -Force -LiteralPath $replaced.Folder }
}

function Install-WhatTheDelayedMySqlServerLacks($server) {
    if (-not (Test-TheAccountHasFullControlOf $server.Account $server.Folder)) {
        $output = & icacls $server.Folder /grant "$($server.Account):(OI)(CI)F" /T /Q 2>&1
        if ($LASTEXITCODE -ne 0) { throw "Giving $($server.Account) full control of $($server.Folder) failed: $($output -join ' ')" }
    }
    $service = Get-CimInstance Win32_Service -Filter "Name = '$($server.ServiceName)'"
    if (-not $service) {
        New-Service -Name $server.ServiceName -BinaryPathName $server.BinaryPathName -DisplayName $server.ServiceName -StartupType Automatic `
                    -Description "The MySQL server whose commits don't wait for the disk, for fast tests, beside $($server.BesideService): C-Install-DelayedMySqlServer of Compze.DbPool." | Out-Null
    }
    $output = & sc.exe config $server.ServiceName binPath= $server.BinaryPathName start= auto obj= $server.Account password= '' 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Setting up the Windows service $($server.ServiceName) failed: $($output -join ' ')" }
    if ((Test-TheFirewallLetsInPort $server.BesidePort) -and -not (Test-TheFirewallLetsInPort $server.Port)) {
        New-NetFirewallRule -DisplayName "Port $($server.Port)" -Description "$($server.ServiceName): C-Install-DelayedMySqlServer of Compze.DbPool." `
                            -Direction Inbound -Protocol TCP -LocalPort $server.Port -Action Allow -Profile Any | Out-Null
    }
}

# Starts the server's Windows service, or restarts it for a configuration that changed: in an elevated prompt.
function Start-TheDelayedMySqlServer($server, [switch]$Restart) {
    $service = Get-Service -Name $server.ServiceName
    if ($Restart -and $service.Status -eq 'Running') { Restart-Service -Name $server.ServiceName }
    elseif ($service.Status -ne 'Running') { Start-Service -Name $server.ServiceName }
}

function Wait-UntilTheDelayedMySqlServerTakesConnections($server) {
    $deadline = [DateTime]::UtcNow.AddMinutes(2)
    while (-not (Test-TheDelayedMySqlServerTakesConnections $server)) {
        if ([DateTime]::UtcNow -gt $deadline) { throw "$($server.ServiceName) took no connection at port $($server.Port) within 2 minutes: see $(Join-Path $server.Folder "$($server.ServiceName).err")." }
        Start-Sleep -Milliseconds 500
    }
}

function Test-TheDelayedMySqlServerTakesConnections($server) {
    $client = [Net.Sockets.TcpClient]::new()
    try { $client.Connect('127.0.0.1', $server.Port); $true }
    catch { $false }
    finally { $client.Dispose() }
}

# Gives root the development password, a root login from each host the root of the MySQL beside it may log in from, and the
# settings of its commits and connections, persisted, then returns each setting as the server reports it.
function Set-TheLoginsAndSettingsOfTheDelayedMySqlServer($server) {
    $password = $script:DevelopmentPasswordOfTheTestDatabaseServers
    if (-not (Test-MySqlLogin $server.Mysql $server.Port $password)) {
        if (-not (Test-MySqlLogin $server.Mysql $server.Port '')) { throw "$($server.ServiceName) takes root's login neither with the development password nor with none." }
        Invoke-MySqlOn $server.Mysql $server.Port '' "ALTER USER 'root'@'localhost' IDENTIFIED BY '$password';" | Out-Null
    }
    $rootHosts = @(Invoke-MySqlOn $server.Mysql $server.BesidePort $password "SELECT host FROM mysql.user WHERE user = 'root';")
    $wanted = [ordered]@{ innodb_flush_log_at_trx_commit = '2'; sync_binlog = '0'; max_connections = '2000' }
    $sql = (@($rootHosts | ForEach-Object { "CREATE USER IF NOT EXISTS 'root'@'$_' IDENTIFIED BY '$password'; GRANT ALL ON *.* TO 'root'@'$_' WITH GRANT OPTION;" }) +
            @($wanted.GetEnumerator() | ForEach-Object { "SET PERSIST $($_.Key) = $($_.Value);" })) -join ' '
    Invoke-MySqlOn $server.Mysql $server.Port $password $sql | Out-Null
    $reported = @(Invoke-MySqlOn $server.Mysql $server.Port $password @"
SELECT 'port', @@port; SELECT 'mysqlx', IF(COUNT(*) = 0, 'OFF', 'ON') FROM information_schema.PLUGINS WHERE PLUGIN_NAME = 'mysqlx' AND PLUGIN_STATUS = 'ACTIVE';
SELECT VARIABLE_NAME, VARIABLE_VALUE FROM performance_schema.global_variables WHERE VARIABLE_NAME IN ($(($wanted.Keys | ForEach-Object { "'$_'" }) -join ', '), 'log_bin');
SELECT 'root logins from', GROUP_CONCAT(host ORDER BY host) FROM mysql.user WHERE user = 'root';
"@)
    $values = @{}
    foreach ($row in $reported) { $setting, $value = "$row" -split "`t", 2; $values[$setting] = $value }
    $service = Get-CimInstance Win32_Service -Filter "Name = '$($server.ServiceName)'"
    $name = "$($server.ServiceName) at port $($server.Port)"
    New-TestDatabaseServerSetting $name 'Windows service' "$($service.State), starts $($service.StartMode), as $($service.StartName)" "Running, starts Auto, as $($server.Account)"
    New-TestDatabaseServerSetting $name 'port' $values['port'] "$($server.Port)"
    New-TestDatabaseServerSetting $name 'X Protocol' $values['mysqlx'] 'OFF'
    foreach ($setting in $wanted.Keys) { New-TestDatabaseServerSetting $name $setting $values[$setting] $wanted[$setting] }
    New-TestDatabaseServerSetting $name 'log_bin' $values['log_bin'] 'ON'
    New-TestDatabaseServerSetting $name 'root logins from' $values['root logins from'] (($rootHosts | Sort-Object) -join ',')
    foreach ($replaced in $server.Replacing) {
        $gone = -not (Get-CimInstance Win32_Service -Filter "Name = '$replaced'")
        New-TestDatabaseServerSetting $name "$replaced, which it replaces" $(if ($gone) { 'gone' } else { 'still registered' }) 'gone'
    }
}

function Test-MySqlLogin([string]$mysql, [int]$port, [string]$password) {
    $env:MYSQL_PWD = $password
    try { & $mysql -h 127.0.0.1 -P $port -u root --connect-timeout=10 --batch --skip-column-names -e 'SELECT 1' 2>&1 | Out-Null; $LASTEXITCODE -eq 0 }
    finally { Remove-Item Env:MYSQL_PWD }
}

function Invoke-MySqlOn([string]$mysql, [int]$port, [string]$password, [string]$sql) {
    $env:MYSQL_PWD = $password
    try { $rows = & $mysql -h 127.0.0.1 -P $port -u root --connect-timeout=10 --batch --skip-column-names -e $sql 2>&1 }
    finally { Remove-Item Env:MYSQL_PWD }
    if ($LASTEXITCODE -ne 0) { throw "mysql at port ${port} failed: $($rows -join ' ')" }
    @($rows | Where-Object { $_ -is [string] })
}
