# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Set-InstalledDbPoolServiceConfiguration {
    <#
    .SYNOPSIS
    Sets how many databases the DbPool service installed on this machine, or on the machine of a remoting session, may have on
    each SQL instance, or the port of its web page, and restarts it at a moment no test is connected to it

    .DESCRIPTION
    Finds the service compze-dbpool-service installed, as the Windows service Compze.DbPool.Service or as the scheduled task
    of that name, and waits until no client is connected to it: a restarted service knows nothing of the reservations made
    before, and resets every database it finds, even one a test still holds. It then stops the service, sets
    MaximumNumberOfDatabases, WebPagePort or both in the configuration file the service reads as it starts, starts it again, and
    waits until it listens. The rest of the file, comments included, stays as it was.

    The service lends at most that many databases of its pool on each instance, 100 unless its configuration says otherwise.
    Magnus's two machines have 300 since 2026-12-08, to see whether test runs that ran out at 100 then pass; CI keeps 100.
    Each database the pool creates stays, for the pool to lend again.

    Changing the Windows service needs an elevated prompt, or an elevated remoting session.

    .PARAMETER MaximumNumberOfDatabases
    How many databases of its pool the service may have on each SQL instance.

    .PARAMETER WebPagePort
    The port of the service's web page, http://<ListenOn>:<WebPagePort>/, which shows what it is doing. Magnus's two machines
    use 7532 since 2026-12-08. Another machine reaches it only through a firewall that lets it in, as it does the port the
    service lends at.

    .PARAMETER PatienceWithClients
    How long to wait for the last client to go before giving up, changing nothing.

    .PARAMETER Session
    An open PowerShell remoting session on another machine, to change the service installed there instead of this machine's.
    The caller opens it, and removes it. On Magnus's machines, New-SessionOnThreadripper, in ~/.claude/src/Threadripper.psm1,
    opens the one to threadripper: remoting there by its name is refused.

    .EXAMPLE
    C-Set-InstalledDbPoolServiceConfiguration -MaximumNumberOfDatabases 300

    .EXAMPLE
    C-Set-InstalledDbPoolServiceConfiguration -MaximumNumberOfDatabases 300 -Session (New-SessionOnThreadripper)

    .EXAMPLE
    C-Set-InstalledDbPoolServiceConfiguration -WebPagePort 7532
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'A development command whose whole purpose is the change it is asked for')]
    param(
        [ValidateRange(1, [int]::MaxValue)] [Nullable[int]] $MaximumNumberOfDatabases,
        [ValidateRange(1, 65535)] [Nullable[int]] $WebPagePort,
        [TimeSpan] $PatienceWithClients = [TimeSpan]::FromMinutes(90),
        [System.Management.Automation.Runspaces.PSSession] $Session
    )
    $ErrorActionPreference = 'Stop'
    if ($null -eq $MaximumNumberOfDatabases -and $null -eq $WebPagePort) { throw 'Name what to set: -MaximumNumberOfDatabases, -WebPagePort, or both.' }

    if ($Session) {
        $given = @{ PatienceWithClients = $PatienceWithClients }
        if ($null -ne $MaximumNumberOfDatabases) { $given.MaximumNumberOfDatabases = $MaximumNumberOfDatabases }
        if ($null -ne $WebPagePort) { $given.WebPagePort = $WebPagePort }
        Invoke-InstalledDbPoolServiceCommandThrough $Session $PSCommandPath 'C-Set-InstalledDbPoolServiceConfiguration' $given
        return
    }

    Restart-InstalledDbPoolServiceWithNoClientConnected $PatienceWithClients {
        param($installed)
        if ($null -ne $MaximumNumberOfDatabases) { Set-NumberInTheDbPoolServiceConfiguration $installed.ConfigurationFile 'MaximumNumberOfDatabases' $MaximumNumberOfDatabases }
        if ($null -ne $WebPagePort) { Set-NumberInTheDbPoolServiceConfiguration $installed.ConfigurationFile 'WebPagePort' $WebPagePort }
    }
}

# Sets the property $Name of the configuration file to $Value, keeping the rest of the file as it is, comments included: a
# number already there is replaced, and a property not there yet goes first, ending in a comma, which the service accepts
# before the next property and as the last one.
function Set-NumberInTheDbPoolServiceConfiguration([string]$File, [string]$Name, [int]$Value) {
    $text = [IO.File]::ReadAllText($File)
    $existing = [regex]::new("(`"$Name`"\s*:\s*)\d+", 'IgnoreCase')
    $text = if ($existing.IsMatch($text)) { $existing.Replace($text, "`${1}$Value", 1) }
            else { ([regex]'\{').Replace($text, "{`r`n  `"$Name`": $Value,", 1) }
    [IO.File]::WriteAllText($File, $text, [Text.UTF8Encoding]::new($false))
}
