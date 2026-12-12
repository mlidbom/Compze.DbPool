# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Update-InstalledDbPoolService {
    <#
    .SYNOPSIS
    Updates the DbPool service installed on this machine, or on the machine of a remoting session, to a version, at a moment
    no test is connected to it

    .DESCRIPTION
    Finds the service compze-dbpool-service installed, as the Windows service Compze.DbPool.Service or as the scheduled task
    of that name, and waits until no client is connected to it: a restarted service knows nothing of the reservations made
    before, and resets every database it finds, even one a test still holds. It then stops the service, updates the tool
    where it is installed, brings a scheduled task's registration up to what install-logon-task registers now, starts the
    service again, and waits until it listens.

    A client is a connection to a port the service listens on from anywhere but the service itself: tests of this machine
    and of others. Updating the Windows service needs an elevated prompt, or an elevated remoting session.

    .PARAMETER Version
    The version of the NuGet package Compze.DbPool.Service to update to, such as 0.3.4-alpha: a later one, or an earlier one, to
    put back a release that turned out broken.

    .PARAMETER PatienceWithClients
    How long to wait for the last client to go before giving up, changing nothing.

    .PARAMETER Session
    An open PowerShell remoting session on another machine, to update the service installed there instead of this machine's.
    The caller opens and closes the session.

    .EXAMPLE
    C-Update-InstalledDbPoolService -Version 0.3.4-alpha

    .EXAMPLE
    ssh threadripper 'Import-Module C:/Dev/AgentTMP/runs/Compze.DbPool/<branch>/DevScripts/Compze.DbPool.psm1 -DisableNameChecking -ErrorAction Stop; C-Update-InstalledDbPoolService -Version 0.3.4-alpha'
    Use the prepared DbPool checkout from the running-on-threadripper skill in place of <branch>.
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'A development command whose whole purpose is the update it is asked for')]
    param(
        [Parameter(Mandatory)] [string] $Version,
        [TimeSpan] $PatienceWithClients = [TimeSpan]::FromMinutes(90),
        [System.Management.Automation.Runspaces.PSSession] $Session
    )
    $ErrorActionPreference = 'Stop'

    if ($Session) {
        Invoke-InstalledDbPoolServiceCommandThrough $Session $PSCommandPath 'C-Update-InstalledDbPoolService' @{ Version = $Version; PatienceWithClients = $PatienceWithClients }
        return
    }

    Restart-InstalledDbPoolServiceWithNoClientConnected $PatienceWithClients {
        param($installed)
        Push-Location $HOME
        try {
            # An array passed as a variable reaches dotnet as one argument each: splatting a one-element array, as @('-g'), passed 'g'.
            [string[]]$whereItIsInstalled = if ($installed.ToolFolder -eq (Join-Path $HOME '.dotnet\tools')) { '-g' } else { '--tool-path', $installed.ToolFolder }
            $arguments = @('tool', 'update') + $whereItIsInstalled + @('Compze.DbPool.Service', '--version', $Version, '--allow-downgrade')
            $output = dotnet $arguments 2>&1
            if ($LASTEXITCODE -ne 0) { Write-Error "Updating the tool failed, so the service runs the version it ran before: $output" }
        } finally {
            Pop-Location
        }
        & $installed.UpdateTheRegistration
    }
}
