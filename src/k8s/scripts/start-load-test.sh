#!/bin/bash

# Starts a load-test against all URIs in loadtest-uris.txt.
# For every URI a background worker is started that requests the URI in an endless loop
# with a random delay (100-2000 ms) between requests.
#
# Usage: start-load-test.sh <jobName>
# Stop the load-test with: stop-load-test.sh <jobName>

if [ -z "$1" ]
then
    echo "Error: You must specify a job name:"
    echo "  start-load-test.sh <jobName>"
    exit 1
fi

JOBNAME="$1"
SCRIPTDIR="$(cd "$(dirname "$0")" && pwd)"
URIFILE="$SCRIPTDIR/loadtest-uris.txt"

# Bash has no named jobs like PowerShell (Start-Job -Name). The PIDs of the workers are
# stored in a PID file per job name so stop-load-test.sh can find them again.
# The file lives in the temp folder to keep the repository clean.
PIDFILE="${TMPDIR:-/tmp}/pitstop-loadtest-$JOBNAME.pids"
LOGFILE="${TMPDIR:-/tmp}/pitstop-loadtest-$JOBNAME.log"

if [ ! -f "$URIFILE" ]
then
    echo "Error: URI file not found: $URIFILE"
    exit 1
fi

# Requests the specified URI in an endless loop with a random delay between requests.
run_worker() {
    local uri="$1"
    local delay

    while true
    do
        # execute request (errors are ignored, just like -ErrorAction SilentlyContinue)
        echo "Execute request: $uri"
        curl --silent --output /dev/null --header "Cache-Control: no-cache" "$uri"

        # random delay between 100 and 2000 ms
        delay=$(( RANDOM % 1900 + 100 ))
        echo "Wait $delay ms. ..."
        sleep "$(printf '%d.%03d' $(( delay / 1000 )) $(( delay % 1000 )))"
    done
}

echo 'Starting load-test for:'
cat "$URIFILE"
echo

# The "|| [ -n ... ]" makes sure the last line is also read when the file has no trailing newline.
while IFS= read -r uri || [ -n "$uri" ]
do
    uri="${uri%$'\r'}"   # strip CR in case the file has Windows line-endings
    [ -z "$uri" ] && continue

    run_worker "$uri" >> "$LOGFILE" 2>&1 &
    echo $! >> "$PIDFILE"
done < "$URIFILE"

echo "Load-test '$JOBNAME' started."
echo "  Worker output: $LOGFILE"
echo "  Stop with:     ./stop-load-test.sh $JOBNAME"
