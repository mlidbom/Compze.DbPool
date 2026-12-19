function C-Wait-ForDbPoolReleaseToFinishPublishing {
    <#
    .SYNOPSIS
    Waits for DbPool's tag release to reach the shared feed and create its GitHub release.
    .DESCRIPTION
    Returns as soon as both jobs succeed. It doesn't follow nuget-org, paused while nuget.org keeps the account locked.
    Throws with the run URL if a required job fails, is skipped, or takes longer than 15 minutes.

    It writes which run it follows, with its URL, at the start, and the reason when it fails, to the information stream,
    which *> captures, never to the output stream.
    .PARAMETER RunId
    The publish.yml run to follow. Defaults to the latest tag release.
    .EXAMPLE
    C-Wait-ForDbPoolReleaseToFinishPublishing -RunId 47725353784
    #>
    [CmdletBinding()]
    param([ValidateRange(1, [long]::MaxValue)][long]$RunId)

    $ErrorActionPreference = 'Stop'
    $PSNativeCommandUseErrorActionPreference = $true
    $repository = 'mlidbom/Compze.DbPool'
    $elapsed = [Diagnostics.Stopwatch]::StartNew()

    function GetPublishRun {
        $run = gh run view $RunId --repo $repository --json workflowName,url,status,jobs,headBranch,createdAt | ConvertFrom-Json
        if ($run.workflowName -cne 'Publish') { throw "$($run.url) is a '$($run.workflowName)' run. Expected Publish." }
        $run
    }

    try {
        $whichRun = if ($RunId) { '' } else { ', the latest tag release' }
        if (!$RunId) {
            $latest = gh run list --repo $repository --workflow publish.yml --event push --limit 1 --json databaseId | ConvertFrom-Json
            if (!$latest) { throw "No tag release in $repository." }
            $RunId = $latest[0].databaseId
        }

        $run = GetPublishRun
        Write-Host "Following the Publish run of $($run.headBranch), created $(([DateTimeOffset]$run.createdAt).ToLocalTime().ToString('yyyy-MM-dd HH:mm'))${whichRun}: $($run.url)"
        while ($true) {
            foreach ($job in $run.jobs) {
                if ($job.name -cin 'ci-passed', 'pack', 'shared-feed', 'shared-feed / publish', 'github-release' -and
                    $job.status -eq 'completed' -and $job.conclusion -ne 'success') {
                    throw "$($job.name) ended with '$($job.conclusion)' in $($run.url)."
                }
            }
            $succeeded = @($run.jobs | Where-Object conclusion -EQ 'success' | ForEach-Object name)
            $pending = @('shared-feed / publish', 'github-release' | Where-Object { $_ -cnotin $succeeded })
            if (!$pending) { return }
            if ($run.status -eq 'completed') { throw "$($run.url) completed without success for $($pending -join ', ')." }
            if ($elapsed.Elapsed.TotalMinutes -ge 15) { throw "Timed out after 15 minutes waiting for $($pending -join ', ') in $($run.url)." }
            Start-Sleep -Seconds 10
            $run = GetPublishRun
        }
    } catch {
        # A terminating error escapes a caller's *> redirection, reaching only the console, so the reason is written here too.
        Write-Host "Failed after waiting $($elapsed.Elapsed.ToString('mm\:ss')): $($_.Exception.Message)"
        throw
    }
}
