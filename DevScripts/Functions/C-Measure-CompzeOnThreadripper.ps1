# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Measure-CompzeOnThreadripper {
    <#
    .SYNOPSIS
    What Compze's whole suite on one SQL layer costs its database server with each of several Compze checkouts, such as one on the
    DbPool of main and one on a DbPool built from this checkout: measured on threadripper, alone, the checkouts interleaved

    .DESCRIPTION
    Runs, on threadripper, in threadripper's turn alone, for each round and each combination, Compze's
    C-Test -All -NoBuild -Combinations <combination> in each checkout one after another, each under Compze's
    C-Measure-DatabaseServerConnections -CountServerWork. That counts, for a server on the machine it runs on, the sessions it
    started and the processor time of its processes, short-lived PostgreSQL backends included, and the most clients at once.
    Each measurement's table goes to the log: the run's log, whose path it prints at the end, has them all.

    Interleaving is what makes the checkouts comparable: on threadripper the same run took from 138 to 201 seconds within an
    hour, while two checkouts measured one after another differed by a few percent at most from round to round.

    The checkouts are Compze worktrees here, each with a commit that run-on-threadripper.ps1 has built there already, as
    C-Build through it does. Their folders there are beside one another, C:\Dev\AgentTMP\Compze\<name>. For a DbPool not yet
    released, pack it at a version of its own, such as 0.23.0-alpha.keep64, copy the packages into the nupkgs folder of the
    checkout there, which git leaves alone, and commit CompzePackagesFromOtherRepositories.props naming that version.

    Threadripper's turn holds back the runs started on threadripper, not the test runs of other machines against its
    database servers: look at each window with the machine stall recorder's test-runs, here and there, and repeat a round
    that another run overlapped. The measurement table's other servers show such a run too.

    .PARAMETER Checkouts
    The Compze worktrees here, by their folder names, in the order each round measures them. A name may end in #<variant>, such
    as after#wait100, to measure one checkout under several variants that -BeforeEachMeasurement sets up. The run itself goes in
    the first one's folder there: a first run in a folder there whose measurement tool was never built there failed to load
    Microsoft.Data.SqlClient.SNI.dll ("The filename or extension is too long"), so put one measured before first.

    .PARAMETER Combinations
    The combinations of Compze's pluggable components to run the suite on, one at a time.

    .PARAMETER Rounds
    How many times to measure each checkout on each combination.

    .PARAMETER BeforeEachMeasurement
    PowerShell run on threadripper before each measurement, in the folder of the checkout measured, with $name, $variant (empty
    without one), $combination and $round set: such as starting a DbPool service of the variant's own for the checkout's tests,
    built for 127.0.0.1:<port>, as a measurement of a change to the service needs. Not measured.

    .PARAMETER AfterAllMeasurements
    PowerShell run on threadripper once the measurements have ended, however they ended: such as stopping the service that
    -BeforeEachMeasurement started. The run on threadripper ends only once every process it started has: a service left
    running keeps it, and threadripper's turn, until it is cancelled.

    .PARAMETER CompzeWorktrees
    The folder of the Compze worktrees here.

    .EXAMPLE
    C-Measure-CompzeOnThreadripper -Checkouts dbpool-keep-before, dbpool-keep-64 -Rounds 2

    .EXAMPLE
    C-Measure-CompzeOnThreadripper -Checkouts before, after#wait0, after#wait100 -BeforeEachMeasurement '<start a service waiting $variant>'
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string[]] $Checkouts,
        [string[]] $Combinations = @('PgSql:Microsoft:NamedPipes', 'MySql:Microsoft:NamedPipes'),
        [ValidateRange(1, 10)] [int] $Rounds = 1,
        [string] $BeforeEachMeasurement = '',
        [string] $AfterAllMeasurements = '',
        [string] $CompzeWorktrees = 'C:\Dev\Compze.worktrees'
    )

    $combinationList = ($Combinations | ForEach-Object { "'$_'" }) -join ', '
    $checkoutList = ($Checkouts | ForEach-Object { "'$_'" }) -join ', '
    $command = @"
`$folderOfTheCheckouts = Split-Path (Get-Location).Path
try {
foreach (`$round in 1..$Rounds) { foreach (`$combination in $combinationList) { foreach (`$measured in $checkoutList) {
   `$name, `$variant = `$measured -split '#', 2
   `$variant = [string]`$variant
   `$checkout = Join-Path `$folderOfTheCheckouts `$name
   Set-Location `$checkout
   Import-Module (Join-Path `$checkout 'DevScripts/Compze.psm1') -Force -DisableNameChecking
   try {
$BeforeEachMeasurement
      Set-Location `$checkout
      Write-Host "=== MEASURING `$measured `$combination, round `$round"
      C-Measure-DatabaseServerConnections -CountServerWork -Command "C-Test -All -NoBuild -Combinations `$combination"
   }
   catch { Write-Host "FAILED: `$measured `$combination, round `${round}: `$_" }
} } }
}
finally {
$AfterAllMeasurements
}
"@
    & pwsh -NoProfile -File (Join-Path $env:USERPROFILE '.claude/src/run-on-threadripper.ps1') -Checkout (Join-Path $CompzeWorktrees ($Checkouts[0] -split '#')[0]) -Command $command -Alone
    if ($LASTEXITCODE -ne 0) { throw "The measurement on threadripper failed (exit $LASTEXITCODE)." }
}
