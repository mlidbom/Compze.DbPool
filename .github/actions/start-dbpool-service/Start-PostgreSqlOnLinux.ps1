# Starts the PostgreSQL server that GitHub's Linux image has installed, for the job's DbPool service to own, with the settings and
# for later steps the environment variables that Start-PostgreSqlOnWindows.ps1 gives it on Windows, but for what only Windows needs.
#
# For the job's later steps, it sets PGPASSWORD, the password of the superuser postgres, and POSTGRESQL_SERVICE, the name of the
# server's systemd service. PGUSER, which the Windows image sets, and PGHOST, without which PostgreSQL's programs on Linux use a
# socket that only the operating system's user postgres may log in on as that superuser, let the programs reach the server without
# arguments, as on Windows.

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. "$PSScriptRoot/InstalledServerOnLinux.ps1"

# The image installs PostgreSQL from PostgreSQL's packages for Debian and Ubuntu, whose pg_lsclusters lists each server's version,
# name, port, status, owner, data folder and log, and which run each as a systemd service of its own. The service postgresql.service
# starts them all, and succeeds even when one of them doesn't start.
$installed = if (Get-Command pg_lsclusters -ErrorAction Ignore) { pg_lsclusters --no-header | Where-Object { (-split $_)[2] -eq 5432 } }
if (!$installed) { Stop-StepWithoutServer PostgreSQL }
$version, $name, $null, $null, $null, $null, $log = -split $installed
$service = "postgresql@$version-$name.service"

Start-InstalledServer PostgreSQL $service $log {
    # Each test process keeps its idle connections to the databases it returned last (Compze.DbPool.PostgreSql's PgSqlDriverPools),
    # which the default of 100 leaves no room for. PostgreSQL takes it as it starts.
    sudo pg_conftool $version $name set max_connections 2000
    sudo systemctl start $service
    sudo -u postgres psql --no-psqlrc --quiet --command "ALTER USER postgres PASSWORD 'Development!1'"

    $forLaterSteps = [ordered]@{ PGHOST = 'localhost'; PGUSER = 'postgres'; PGPASSWORD = 'Development!1'; POSTGRESQL_SERVICE = $service }
    foreach ($variable in $forLaterSteps.Keys) { [Environment]::SetEnvironmentVariable($variable, $forLaterSteps[$variable]) }
    # As the job's later steps reach it.
    psql --no-psqlrc --tuples-only --no-align --command "SELECT 'PostgreSQL ' || current_setting('server_version') || ' runs, with room for ' || current_setting('max_connections') || ' connections.'"
    foreach ($variable in $forLaterSteps.Keys) { "$variable=$($forLaterSteps[$variable])" >> $env:GITHUB_ENV }
}
