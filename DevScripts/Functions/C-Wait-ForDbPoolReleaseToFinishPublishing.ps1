function C-Wait-ForDbPoolReleaseToFinishPublishing {
    <#
    .SYNOPSIS
    Waits for DbPool's tag release to reach the shared feed and create its GitHub release.
    .DESCRIPTION
    Returns as soon as both jobs succeed, even if nuget-org is still running.
    Throws with the run URL if a required job fails, is skipped, or takes longer than 15 minutes.

    As it waits, it writes to the information stream, which *> captures, never to the output stream: which run it follows,
    with its URL; each of the ci-passed, pack, shared-feed and github-release jobs' state as it changes; and how the wait
    ended, with how long it took.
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
    $requiredJobs = 'ci-passed', 'pack', 'shared-feed', 'shared-feed / publish', 'github-release'
    $elapsed = [Diagnostics.Stopwatch]::StartNew()

    function GetPublishRun {
        $run = gh run view $RunId --repo $repository --json workflowName,url,status,jobs,headBranch,createdAt | ConvertFrom-Json
        if ($run.workflowName -cne 'Publish') { throw "$($run.url) is a '$($run.workflowName)' run. Expected Publish." }
        $run
    }
    function WriteProgress([string]$Line) { Write-Host "$($elapsed.Elapsed.ToString('mm\:ss')) $Line" }
    function StateOf($Job) {
        # GitHub's word for the job's state, such as 'queued', 'in progress', 'success' or 'failure'.
        if (!$Job) { 'not started' } elseif ($Job.status -eq 'completed') { $Job.conclusion -replace '_', ' ' } else { $Job.status -replace '_', ' ' }
    }
    function ReportChangedStates($Run) {
        # GitHub lists the reusable workflow's job as "shared-feed / publish", or just "shared-feed" when skipped.
        foreach ($jobName in 'ci-passed', 'pack', 'shared-feed', 'github-release') {
            $state = StateOf ($Run.jobs | Where-Object { $_.name -ceq $jobName -or ($jobName -ceq 'shared-feed' -and $_.name -ceq 'shared-feed / publish') })
            if ($reportedStates[$jobName] -cne $state) {
                WriteProgress "${jobName}: $state"
                $reportedStates[$jobName] = $state
            }
        }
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
        $reportedStates = @{}
        while ($true) {
            ReportChangedStates $run
            foreach ($job in $run.jobs) {
                if ($job.name -cin $requiredJobs -and $job.status -eq 'completed' -and $job.conclusion -ne 'success') {
                    throw "$($job.name) ended with '$($job.conclusion)' in $($run.url)."
                }
            }
            $succeeded = @($run.jobs | Where-Object conclusion -EQ 'success' | ForEach-Object name)
            $pending = @('shared-feed / publish', 'github-release' | Where-Object { $_ -cnotin $succeeded })
            if (!$pending) {
                $notWaitedFor = @($run.jobs | Where-Object name -CNotIn $requiredJobs | ForEach-Object { "$($_.name) ($(StateOf $_))" })
                WriteProgress "Published after waiting $($elapsed.Elapsed.ToString('mm\:ss')): ci-passed, pack, shared-feed and github-release succeeded.$(if ($notWaitedFor) { " Not waited for: $($notWaitedFor -join ', ')." })"
                return
            }
            if ($run.status -eq 'completed') { throw "$($run.url) completed without success for $($pending -join ', ')." }
            if ($elapsed.Elapsed.TotalMinutes -ge 15) { throw "Timed out after 15 minutes waiting for $($pending -join ', ') in $($run.url)." }
            Start-Sleep -Seconds 10
            $run = GetPublishRun
        }
    } catch {
        # A terminating error escapes a caller's *> redirection, reaching only the console, so the reason is written here too.
        WriteProgress "Failed after waiting $($elapsed.Elapsed.ToString('mm\:ss')): $($_.Exception.Message)"
        throw
    }
}
