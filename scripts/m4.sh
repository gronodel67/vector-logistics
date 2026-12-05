#!/usr/bin/env bash
set -euo pipefail
VL_INDUSTRY_SERIES=M4 exec bash "$(dirname -- "${BASH_SOURCE[0]}")/m3.sh" "$@"
