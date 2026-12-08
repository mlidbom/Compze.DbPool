#!/usr/bin/env bash
# Starts the service built from this checkout for the job's SQL layer. SQL Server's master connection string is
# COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING's, which the job sets. On Windows, the service lends Windows logins to
# the tests on its machine, as the services of Magnus's machines do.
set -eu

# A JSON string's characters that a connection string can hold: the backslash of a named instance, such as (localdb)\MSSQLLocalDB.
json_string() { local escaped=${1//\\/\\\\}; printf '"%s"' "${escaped//\"/\\\"}"; }

case "$1" in
  PgSql) instance='"PostgreSql": "Host=localhost;Database=postgres;Username=postgres;Password=Development!1;"' ;;
  MySql) instance='"MySql": "Server=localhost;Database=mysql;Uid=root;Pwd=Development!1;"' ;;
  MsSql)
    instance="\"MicrosoftSql\": $(json_string "$COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING")"
    if [ "$RUNNER_OS" = Windows ]; then instance="$instance, \"MicrosoftSqlWindowsAuthenticationOnThisMachine\": true"; fi ;;
  *) echo "Unknown SQL layer: $1" >&2; exit 1 ;;
esac
printf '{ %s, "ListenOn": "127.0.0.1", "Port": 7531 }\n' "$instance" > "$RUNNER_TEMP/dbpool-service.json"
nohup dotnet src/Compze.DbPool.Service/bin/Debug/net11.0/Compze.DbPool.Service.dll run --configuration "$RUNNER_TEMP/dbpool-service.json" >> "$RUNNER_TEMP/dbpool-service.log" 2>&1 &
for attempt in $(seq 1 120); do
  if (echo > /dev/tcp/127.0.0.1/7531) 2>/dev/null; then exit 0; fi
  sleep 0.5
done
echo "The DbPool service took no connections within 60 seconds. Its log:"
cat "$RUNNER_TEMP/dbpool-service.log"
exit 1
