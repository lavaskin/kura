#!/usr/bin/env bash
set -uo pipefail

limited() {
  local seconds=$1
  shift
  sudo timeout --kill-after=5 "$seconds" env DEBIAN_FRONTEND=noninteractive NEEDRESTART_SUSPEND=1 apt-get "$@"
}

fetch() {
  local attempt status
  for attempt in 1 2 3; do
    status=0
    limited 60 "$@" || status=$?
    [ "$status" -ne 0 ] || return 0
    echo "apt-get $1 failed or took over 60 seconds (exit $status, attempt $attempt of 3)"
  done
  return "$status"
}

fetch update &&
  fetch install -y --no-install-recommends --download-only "$@" &&
  limited 120 install -y --no-install-recommends "$@"
