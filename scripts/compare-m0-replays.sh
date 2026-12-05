#!/usr/bin/env bash
set -euo pipefail
test "$#" -eq 3 || { echo 'Usage: compare-m0-replays.sh WINDOWS_JSON LINUX_JSON OUTPUT_JSON' >&2; exit 2; }
exec python3 "$(dirname -- "$0")/compare-m0-parity.py" "$1" "$2" --output "$3"
