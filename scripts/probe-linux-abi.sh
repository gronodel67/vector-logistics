#!/usr/bin/env bash
# Run on trusted, self-built internal outputs. A dependency audit is not GPU qualification.
set -euo pipefail
if [[ $# -ne 2 ]]; then
  echo 'Usage: probe-linux-abi.sh PLAYER_DIRECTORY REPORT_DIRECTORY' >&2
  exit 2
fi
for tool in file readelf objdump ldd sha256sum find; do
  command -v "$tool" >/dev/null || { echo "Required qualification tool unavailable: $tool" >&2; exit 2; }
done
player=$(realpath -- "$1")
mkdir -p -- "$2"
report=$(realpath -- "$2")
[[ -d "$player" && "$player" != / ]] || exit 2
output="$report/abi-dependencies.txt"
exec >"$output" 2>&1
printf 'Dependency audit only; actual Debian 10 GPU/X11/XWayland sessions are separate.\n'
cat /etc/os-release
uname -a
ldd --version
count=0
failed=0
while IFS= read -r -d '' binary; do
  description=$(file -b -- "$binary")
  [[ "$description" == ELF* ]] || continue
  count=$((count + 1))
  printf '\nELF: %s\n%s\n' "${binary#"$player"/}" "$description"
  sha256sum -- "$binary"
  readelf -d -- "$binary"
  readelf --version-info -- "$binary"
  objdump -T -- "$binary"
  if ! dependencies=$(ldd -- "$binary" 2>&1); then failed=1; fi
  printf '%s\n' "$dependencies"
  if [[ "$dependencies" == *'not found'* ]]; then failed=1; fi
done < <(find "$player" -type f -print0 | sort -z)
printf '\nELF files audited: %d\nUnresolved dependencies: %d\n' "$count" "$failed"
[[ "$count" -gt 0 && "$failed" -eq 0 ]]
