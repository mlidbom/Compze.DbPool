#!/usr/bin/env bash
# Starts or stops the job's DbPool service, which the action start-dbpool-service has installed and configured, or prints its log.
# The action starts the service with it, and offers it to the job's later steps as its output service-script: for a script that
# needs a fresh service again and again, as Compze's flake hunt does, since a script can't call an action.
#
# Usage: dbpool-service.sh start | stop | log
#   start  Starts the service in the background, until stop or the end of the job, and returns once it owns each of its servers.
#          Fails, with the service's log, if it doesn't within a minute, or if the service already runs.
#   stop   Stops the service, if it runs, and returns once it has ended.
#   log    Prints the service's log, of every start in the job.
set -euo pipefail

folder="$RUNNER_TEMP/dbpool-service"
# The tool's own program, not dotnet tool run, which would run the service in a child process of its own, out of stop's reach.
program="$folder/tool/compze-dbpool-service"
process_id="$folder/process.id"
address="$folder/address"
log="$folder/service.log"

start() {
  if is_running; then fail "The DbPool service already runs: stop it before starting it again."; fi
  # An earlier start's: stop ends the service before it can delete the file.
  rm -f "$address"
  # With it, MySqlConnector deadlocks the service as it stops while a MySQL statement is under way (the service's README).
  unset DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS
  nohup "$program" run --configuration "$folder/configuration.json" --address-file "$address" < /dev/null >> "$log" 2>&1 &
  echo $! > "$process_id"

  local deadline=$((SECONDS + 60))
  until owns_its_servers; do
    if ! is_running; then fail_to_start "The DbPool service ended as it started."; fi
    if [ "$SECONDS" -ge "$deadline" ]; then fail_to_start "The DbPool service didn't own its database servers within a minute."; fi
    sleep 0.5
  done
  echo "The DbPool service runs at $(cat "$address")."
}

stop() {
  if is_running; then kill "$(cat "$process_id")"; fi
  local deadline=$((SECONDS + 30))
  while is_running; do
    if [ "$SECONDS" -ge "$deadline" ]; then fail "The DbPool service still ran 30 seconds after it was stopped."; fi
    sleep 0.1
  done
  rm -f "$process_id"
}

is_running() { [ -f "$process_id" ] && kill -0 "$(cat "$process_id")" 2> /dev/null; }

# Whether the service runs and owns each of its servers. It starts without those it can't reach, and goes on trying to: a job whose
# server doesn't run would otherwise learn it only as its tests fail.
owns_its_servers() {
  local snapshot
  [ -f "$address" ] && snapshot=$("$program" status --json --service "$(cat "$address")") && ! grep -q '"WhyNotOwned": "' <<< "$snapshot"
}

fail_to_start() {
  echo "----- The DbPool service's log -----"
  cat "$log"
  stop
  fail "$1"
}

fail() {
  echo "::error::$1"
  exit 1
}

case "${1:-}" in
  start) start ;;
  stop) stop ;;
  log) cat "$log" ;;
  *) fail "Usage: dbpool-service.sh start | stop | log" ;;
esac
