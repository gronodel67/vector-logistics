#!/usr/bin/env bash
set -euo pipefail
root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
mkdir -p "$root/out/M0/evidence/abi-candidates"
for version in linux-native linux-native2022; do
  report="$root/out/M0/evidence/abi-candidates/$version.txt"
  : > "$report"
  while IFS= read -r -d '' binary; do
    [[ "$(file -b "$binary")" == ELF* ]] || continue
    printf '\nELF: %s\n' "$binary" >> "$report"
    sha256sum "$binary" >> "$report"
    readelf -d "$binary" >> "$report"
    readelf --version-info "$binary" >> "$report"
  done < <(find "$root/out/toolchain/$version/Variations/linux64_player_nondevelopment_mono" -type f -print0)
done
