# Fails, saying why, unless the action offers each of $Servers, separated by whitespace, on the runner's operating system: before
# it starts any.
param([string]$Servers)

$ErrorActionPreference = 'Stop'

$offered = switch ($env:RUNNER_OS) {
    'Linux' { 'MsSql', 'MySql', 'PgSql' }
    'Windows' { 'MsSql', 'PgSql' }
}
$known = 'MsSql', 'MySql', 'PgSql'
$named = @(-split $Servers | Where-Object { $_ })

$problems = @(
    if (!$offered) { "it runs on Linux and Windows, not on $env:RUNNER_OS." }
    elseif (!$named) { "its input servers names no database server: name any of $($offered -join ', '), separated by spaces." }
    foreach ($server in $named) {
        if ($server -notin $known) { "'$server' in its input servers is no database server it knows: $($known -join ', ')." }
        elseif ($offered -and $server -notin $offered) {
            "it offers no $server on $env:RUNNER_OS, only $($offered -join ' and '), which GitHub's image has installed for it to start."
        }
    }
)
if ($problems) {
    foreach ($problem in $problems) { Write-Host "::error::The action start-dbpool-service can't start: $problem" }
    exit 1
}
