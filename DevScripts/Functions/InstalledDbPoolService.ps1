# The DbPool service installed on a machine, for the commands that change it: C-Update-InstalledDbPoolService and
# C-Set-InstalledDbPoolServiceConfiguration. A command given a remoting session sends this file and its own to the other
# machine, which has neither.

# Restarts the installed service at a moment no client is connected to it, and waits until it listens again: a restarted
# service knows nothing of the reservations made before, and resets every database it finds, even one a test still holds.
# $WhileStopped runs, given the installed service, while it is stopped.
function Restart-InstalledDbPoolServiceWithNoClientConnected([TimeSpan]$PatienceWithClients, [scriptblock]$WhileStopped) {
    $installed = Get-InstalledDbPoolService
    $lendingPort = Get-LendingPortOfTheDbPoolService $installed.ConfigurationFile
    $deadline = [DateTime]::UtcNow + $PatienceWithClients
    while (($clients = @(Get-ClientsOfTheDbPoolService $installed.ProcessId $lendingPort)).Count -ne 0) {
        if ([DateTime]::UtcNow -gt $deadline) { throw "Clients were still connected to the DbPool service after $PatienceWithClients, so it is unchanged: $($clients -join '; ')" }
        Start-Sleep -Seconds 15
        $installed = Get-InstalledDbPoolService
    }

    & $installed.Stop
    while ($installed.ProcessId -ne 0 -and (Get-Process -Id $installed.ProcessId -ErrorAction SilentlyContinue)) { Start-Sleep -Milliseconds 500 }
    try { & $WhileStopped $installed }
    finally { & $installed.Start }

    $startedBy = [DateTime]::UtcNow.AddSeconds(60)
    while (-not ($started = Get-InstalledDbPoolService).ProcessId -or -not (Get-PortsTheDbPoolServiceListensOn $started.ProcessId)) {
        if ([DateTime]::UtcNow -gt $startedBy) { throw "The DbPool service listened on no port within 60 seconds of its start. Its log, service.log, is beside its configuration file, $($installed.ConfigurationFile)." }
        Start-Sleep -Seconds 1
    }
}

# Runs $Command on the machine of $Session: there, the file of the command and this file define it, and it is called with
# $Parameters, which must not include the session.
function Invoke-InstalledDbPoolServiceCommandThrough([System.Management.Automation.Runspaces.PSSession]$Session, [string]$CommandFile, [string]$Command, [hashtable]$Parameters) {
    $files = @((Get-Content -Raw (Join-Path $PSScriptRoot 'InstalledDbPoolService.ps1')), (Get-Content -Raw $CommandFile))
    Invoke-Command -Session $Session -ArgumentList $files, $Command, $Parameters -ScriptBlock {
        param([string[]] $Files, [string] $Command, [hashtable] $Parameters)
        foreach ($file in $Files) { . ([scriptblock]::Create($file)) }
        & $Command @Parameters
    }
}

# The installed service: its process, if it runs, the folder of its tool, the configuration file it reads as it starts, and how
# to stop and start it.
function Get-InstalledDbPoolService {
    $windowsService = Get-CimInstance Win32_Service -Filter "Name='Compze.DbPool.Service'"
    if ($windowsService) {
        return [pscustomobject]@{
            ProcessId         = [int]$windowsService.ProcessId
            ToolFolder        = Split-Path (Get-ExecutableOfTheDbPoolService $windowsService.PathName)
            ConfigurationFile = Get-ConfigurationFileOfTheDbPoolService $windowsService.PathName
            Stop              = { Stop-Service Compze.DbPool.Service }
            Start             = { Start-Service Compze.DbPool.Service }
        }
    }
    $task = Get-ScheduledTask -TaskName 'Compze.DbPool.Service' -ErrorAction SilentlyContinue
    if ($task) {
        $process = Get-CimInstance Win32_Process -Filter "Name='compze-dbpool-service.exe'" | Select-Object -First 1
        $commandLine = "$($task.Actions[0].Execute) $($task.Actions[0].Arguments)"
        return [pscustomobject]@{
            ProcessId         = if ($process) { [int]$process.ProcessId } else { 0 }
            ToolFolder        = Split-Path (Get-ExecutableOfTheDbPoolService $commandLine)
            ConfigurationFile = Get-ConfigurationFileOfTheDbPoolService $commandLine
            Stop              = { Stop-ScheduledTask -TaskName 'Compze.DbPool.Service' }
            Start             = { Start-ScheduledTask -TaskName 'Compze.DbPool.Service' }
        }
    }
    throw 'No DbPool service is installed on this machine: neither the Windows service Compze.DbPool.Service nor the scheduled task of that name.'
}

# The path of compze-dbpool-service.exe in the command line that starts it, quoted or not.
function Get-ExecutableOfTheDbPoolService([string]$CommandLine) {
    $executable = [regex]::Match($CommandLine, '[A-Za-z]:\\[^"]*?compze-dbpool-service\.exe').Value
    if (-not $executable) { throw "No compze-dbpool-service.exe in the command line that starts the DbPool service: $CommandLine" }
    return $executable
}

# The file after --configuration in the command line that starts the service, which both ways of installing it write there.
function Get-ConfigurationFileOfTheDbPoolService([string]$CommandLine) {
    $match = [regex]::Match($CommandLine, '--configuration"?\s+"?([A-Za-z]:\\[^"]+?)"?(\s|$)')
    if (-not $match.Success) { throw "No --configuration <file> in the command line that starts the DbPool service: $CommandLine" }
    return $match.Groups[1].Value
}

# The service's TCP sockets over IPv4 and IPv6, from netstat, each as its fields: protocol, local end, remote end, state, process.
function Get-ConnectionsOfTheDbPoolService([int]$ProcessId) {
    netstat -ano | ForEach-Object { , ($_.Trim() -split '\s+') } | Where-Object { $_.Count -eq 5 -and $_[0] -eq 'TCP' -and $_[4] -eq "$ProcessId" }
}

function Get-PortsTheDbPoolServiceListensOn([int]$ProcessId) {
    Get-ConnectionsOfTheDbPoolService $ProcessId | Where-Object { $_[3] -eq 'LISTENING' } | ForEach-Object { ($_[1] -split ':')[-1] }
}

# The connections of pools to the port the service lends at, $LendingPort, from anywhere but the service itself: not those of
# browsers to its web page, which a restart costs nothing.
function Get-ClientsOfTheDbPoolService([int]$ProcessId, [int]$LendingPort) {
    if ($ProcessId -eq 0) { return }
    $connections = @(Get-ConnectionsOfTheDbPoolService $ProcessId)
    $ownEnds = @($connections | ForEach-Object { $_[1] })
    $connections | Where-Object { $_[3] -eq 'ESTABLISHED' -and ($_[1] -split ':')[-1] -eq "$LendingPort" -and $ownEnds -notcontains $_[2] } | ForEach-Object { "$($_[2]) to $($_[1])" }
}

# The port the service lends at, as its configuration file names it: 7531 when it names none.
function Get-LendingPortOfTheDbPoolService([string]$ConfigurationFile) {
    $port = [regex]::Match([IO.File]::ReadAllText($ConfigurationFile), '"Port"\s*:\s*(\d+)', 'IgnoreCase')
    if ($port.Success) { [int]$port.Groups[1].Value } else { 7531 }
}
