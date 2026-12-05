# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Stop-DbPoolService {
    <#
    .SYNOPSIS
    Stops the DbPool service C-Start-DbPoolService started from this checkout

    .DESCRIPTION
    Ends the service's process, and with it the locks it held on the SQL instances. Its databases stay on the instances, for
    the next service of its pool to reset and lend. Its helpers are in C-Start-DbPoolService.ps1.
    .PARAMETER DropItsDatabases
    Drops the databases of the service's pool too, as C-Remove-DbPoolDatabases does: for a service started with -PoolName,
    such as for a measurement, whose pool no service will lend again.
    .EXAMPLE
    C-Stop-DbPoolService -DropItsDatabases
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'Stops the development process C-Start-DbPoolService started')]
    param(
        [switch]$DropItsDatabases
    )

    $service = Get-DbPoolServiceOfThisCheckout
    if (Test-Path $service.ProcessIdFile) {
        $processId = Get-Content $service.ProcessIdFile
        Get-CimInstance Win32_Process -Filter "ParentProcessId = $processId" -ErrorAction SilentlyContinue | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        Stop-Process -Id $processId -Force -ErrorAction SilentlyContinue
        Remove-Item $service.ProcessIdFile
    }
    if ($DropItsDatabases) {
        if (-not (Test-Path $service.PoolNameFile)) { throw "This checkout's DbPool service last ran for the pool of the installed services, whose databases stay: only one started with -PoolName has its databases dropped." }
        C-Remove-DbPoolDatabases -PoolName (Get-Content $service.PoolNameFile)
    }
}
