#!/bin/bash

# Stops a load-test that was started with start-load-test.sh.
#
# Usage: stop-load-test.sh <jobName>

if [ -z "$1" ]
then
    echo "Error: You must specify a job name:"
    echo "  stop-load-test.sh <jobName>"
    exit 1
fi

JOBNAME="$1"
PIDFILE="${TMPDIR:-/tmp}/pitstop-loadtest-$JOBNAME.pids"
LOGFILE="${TMPDIR:-/tmp}/pitstop-loadtest-$JOBNAME.log"

if [ ! -f "$PIDFILE" ]
then
    echo "Error: No load-test found with name '$JOBNAME'."
    exit 1
fi

while IFS= read -r pid
do
    [ -z "$pid" ] && continue

    # Determine the running curl/sleep child first, then stop the worker loop itself so it
    # can't start a new request, and finally stop the child.
    children=$(pgrep -P "$pid")
    kill "$pid" 2>/dev/null
    [ -n "$children" ] && kill $children 2>/dev/null
done < "$PIDFILE"

# Equivalent of Remove-Job: clean up the job administration.
rm -f "$PIDFILE" "$LOGFILE"

echo "Load-test '$JOBNAME' stopped."
