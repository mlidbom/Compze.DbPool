# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Remove-DbPoolDatabases {
    <#
    .SYNOPSIS
    Drops every database of DbPool pools that no service will lend again, such as those of a service run for a measurement

    .DESCRIPTION
    A DbPool service started with C-Start-DbPoolService -PoolName, beside the installed one, leaves its pool's databases on the
    SQL instances when it stops, for the next service of the pool to reset and lend. This drops them, on each SQL instance the
    master connection strings name, as C-Start-DbPoolService finds them: the databases named with the pool name and a number,
    in any case. It says first, in one line, which instances they are. On each instance it takes the pool's lock first, as a
    service of the pool does, and refuses while one runs;
    it keeps a database a connection still uses, and says so. It refuses the pool of the installed services, compze_dbpool.
    It runs the program of the service's specifications' child processes, from this checkout's build of Compze.DbPool.slnx.

    .PARAMETER PoolName
    The names of the pools: letters a-z, digits and underscores, starting with a letter.

    .EXAMPLE
    C-Remove-DbPoolDatabases -PoolName lending_times, held_pools
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'A development command whose whole purpose is the drop it is asked for')]
    param(
        [Parameter(Mandatory)] [string[]]$PoolName
    )
    $ErrorActionPreference = 'Stop'
    $program = (Get-DbPoolServiceOfThisCheckout).ProgramNamingItsPool
    if (-not (Test-Path $program)) { throw "There is no build of the DbPool service's program for pools of their own at $($program): run dotnet build Compze.DbPool.slnx first." }
    $configurationFile = Join-Path ([IO.Path]::GetTempPath()) "Compze.DbPool.Service\drop-databases-$PID.json"
    New-Item -ItemType Directory -Force (Split-Path $configurationFile) | Out-Null
    $instances = Get-SqlInstancesOfAServiceOfThisCheckout
    Set-DbPoolServiceConfigurationFile $configurationFile -Instances $instances -ListenOn '127.0.0.1' -Port 0
    Write-Host "Drops the databases of the pools $($PoolName -join ', ') on $(Format-SqlInstances $instances)."
    try {
        foreach ($pool in $PoolName) {
            dotnet $program $pool drop-databases --configuration $configurationFile
            if ($LASTEXITCODE -ne 0) { Write-Error "Dropping the databases of the pool '$pool' failed: see above." }
        }
    } finally {
        Remove-Item $configurationFile -ErrorAction SilentlyContinue
    }
}
