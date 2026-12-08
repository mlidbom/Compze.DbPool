# The release gate: fails unless a run of the CI workflow (ci.yml) of the commit about to be released has passed. Every CI run
# runs the specifications on every SQL layer, on Linux and on Windows, and skips nothing, so a run that concluded success is a
# pass.
#
# Used by the Publish workflow (publish.yml) as its first job, and by C-Verify-ReleaseCommit.
#
# Exits 0 when a CI run of the commit has passed, 1 otherwise, saying why. Needs gh, with read access to the repository's
# Actions (GH_TOKEN in a workflow).
#
# Usage:
#   & .github/scripts/Assert-CiPassedForCommit.ps1 -Repository mlidbom/Compze.DbPool -CommitSha <the commit's full SHA>

param(
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$CommitSha
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. "$PSScriptRoot/lib/GitHubReads.ps1"

# All of the commit's runs, read in full: GitHub's status filter can omit a run whose conclusion already says success.
$runs = @(InvokeGitHubRead 'api', '--paginate', "repos/$Repository/actions/workflows/ci.yml/runs?head_sha=$CommitSha&per_page=100",
                           '--jq', '.workflow_runs[] | {url: .html_url, status, conclusion}' | ForEach-Object { $_ | ConvertFrom-Json })
$passed = @($runs | Where-Object conclusion -EQ 'success')
if ($passed) {
    Write-Host "CI passed on commit ${CommitSha}: $($passed[0].url)"
    exit 0
}
if (!$runs) {
    Write-Host "No CI run of commit $CommitSha. Run ci.yml on it, wait for it to pass, and release then."
    exit 1
}
Write-Host "No CI run of commit $CommitSha has passed, so this release stops here. Its CI runs:"
foreach ($run in $runs) { Write-Host "  $($run.url): $(if ($run.status -eq 'completed') { $run.conclusion } else { $run.status })" }
exit 1
