# Finds which of $Servers, separated by whitespace, the action starts itself, says so of each, and names them in the output
# servers-to-start, for the action's later steps.
#
# On Linux, it leaves a server that the job provides as it is, and starts the one that GitHub's image has installed when the job
# provides none. On Windows, where GitHub's service containers can't run, it starts each.
#
# Fails, saying why, before the action starts any, when one of them is neither there nor in GitHub's image.
param([string]$Servers)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/DatabaseServers.ps1"

$onLinux = $env:RUNNER_OS -eq 'Linux'
$inGitHubsImage = switch ($env:RUNNER_OS) {
    'Linux' { 'MySql', 'PgSql' }
    'Windows' { 'MsSql', 'PgSql' }
}
$named = @(-split $Servers | Where-Object { $_ })

$problems = @()
$findings = @()
$toStart = @()
if (!$inGitHubsImage) { $problems += "it runs on Linux and Windows, not on $env:RUNNER_OS." }
elseif (!$named) { $problems += "its input servers names no database server: name any of $($databaseServers.Keys -join ', '), separated by spaces." }
else {
    foreach ($server in $named) {
        $known = $databaseServers[$server]
        if (!$known) {
            $problems += "'$server' in its input servers is no database server it knows: $($databaseServers.Keys -join ', ')."
        } elseif ($onLinux -and ($ofTheJob = Get-ServerTheJobProvides $server)) {
            $findings += "$($known.Title): the action uses the job's, $ofTheJob."
        } elseif ($server -in $inGitHubsImage) {
            $findings += "$($known.Title): the action starts the one that GitHub's image has installed."
            $toStart += $server
        } elseif ($onLinux) {
            $problems += "the job must provide $($known.Title), such as in a service container, as GitHub's Linux image has none for the action to start. " +
                         "Nothing answers at port $($known.Port) of localhost, and $($known.MasterConnectionStringVariable) names no other."
        } else {
            $problems += "it offers no $server on $env:RUNNER_OS, only $($inGitHubsImage -join ' and '), which GitHub's image has installed for it to start."
        }
    }
}
if ($problems) {
    foreach ($problem in $problems) { Write-Host "::error::The action start-dbpool-service can't start: $problem" }
    exit 1
}
$findings | Write-Host
"servers-to-start=$toStart" >> $env:GITHUB_OUTPUT
