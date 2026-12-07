# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Test-DbPoolServiceLending {
    <#
    .SYNOPSIS
    Checks that pools of this checkout's DbPool, and of an earlier release's, reserve and return databases of each engine at a
    DbPool service: as after upgrading an installed service, an older client and a new one against it

    .DESCRIPTION
    Runs test/Compze.Tests.DbPoolLendingTimes briefly against the service at -Service, on each engine of -Engines: this
    checkout's build of it, then the build of it of each release -EarlierReleases names, which it checks out of the release's
    tag into a worktree under $env:TEMP, builds, and removes again. Each run reserves databases one pool after another, and
    with a few pools at once for a few seconds, each reservation creating a table, so that the service resets the database
    before it lends it again. Throws naming each client and engine that failed, with the end of its output.
    Build this checkout first: dotnet build Compze.DbPool.slnx.

    .PARAMETER Service
    The DbPool service to check, as host:port, such as 127.0.0.1:7531 for this machine's installed one, or 192.168.0.11:7531
    for threadripper's.

    .PARAMETER Engines
    The engines to check, each of PgSql, MySql and MsSql: those the service owns an instance of.

    .PARAMETER EarlierReleases
    The versions of earlier releases whose clients to check too, such as 0.24.1-alpha: by their tags, v<version>.

    .EXAMPLE
    C-Test-DbPoolServiceLending -Service 127.0.0.1:7531 -Engines PgSql, MsSql -EarlierReleases 0.24.1-alpha

    .EXAMPLE
    C-Test-DbPoolServiceLending -Service 192.168.0.11:7531 -EarlierReleases 0.24.1-alpha
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Service,
        [ValidateSet('PgSql', 'MySql', 'MsSql')] [string[]] $Engines = @('PgSql', 'MySql', 'MsSql'),
        [string[]] $EarlierReleases = @()
    )

    $ErrorActionPreference = 'Stop'
    $failures = [Collections.Generic.List[string]]::new()
    Test-TheClientsOf -Checkout $script:RepositoryRoot -Client 'this checkout' -Service $Service -Engines $Engines -Failures $failures
    foreach ($release in $EarlierReleases) {
        $checkout = Join-Path ([IO.Path]::GetTempPath()) "dbpool-client-$release"
        git -C $script:RepositoryRoot worktree add --detach --force $checkout "v$release" 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "There is no tag v$release to check the client of release $release out of." }
        try {
            $build = dotnet build (Join-Path $checkout 'test/Compze.Tests.DbPoolLendingTimes') -v:q -nologo 2>&1
            if ($LASTEXITCODE -ne 0) { throw "Building the client of release $release failed: $($build | Select-Object -Last 10 | Out-String)" }
            Test-TheClientsOf -Checkout $checkout -Client "release $release" -Service $Service -Engines $Engines -Failures $failures
        }
        finally {
            git -C $script:RepositoryRoot worktree remove --force $checkout 2>&1 | Out-Null
        }
    }
    if ($failures.Count -ne 0) { throw "Clients failed to reserve from the DbPool service at $($Service):`n$($failures -join "`n`n")" }
}

# Runs the lending program of $Checkout against $Service on each of $Engines, adding a description of each failed run to $Failures.
function Test-TheClientsOf([string] $Checkout, [string] $Client, [string] $Service, [string[]] $Engines, [Collections.Generic.List[string]] $Failures) {
    $program = Join-Path $Checkout 'test/Compze.Tests.DbPoolLendingTimes/bin/Debug/net11.0/Compze.Tests.DbPoolLendingTimes.dll'
    if (-not (Test-Path $program)) { throw "There is no build of $Client's lending program at $($program): run dotnet build Compze.DbPool.slnx first." }
    foreach ($engine in $Engines) {
        $output = dotnet $program $engine --rounds 5 --concurrent-pools 4 --seconds 5 --service $Service 2>&1
        if ($LASTEXITCODE -ne 0) { $Failures.Add("The client of $Client on $($engine), exit code $($LASTEXITCODE):`n$($output | Select-Object -Last 10 | Out-String)") }
    }
}
