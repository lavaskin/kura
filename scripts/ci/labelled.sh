#!/usr/bin/env bash
set -uo pipefail

label=$1
shift

status=0
"$@" 2>&1 | sed -u "s/^/[$label] /" || status=$?
echo "[$label] finished after ${SECONDS}s (exit $status)"
exit "$status"
