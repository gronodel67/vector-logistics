#!/usr/bin/env bash
set -euo pipefail
root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
out="$root/out/M0"
action="${1:-validate}"
run="$(date -u +%Y%m%dT%H%M%SZ)-$action"
evidence="$out/evidence/$run"
mkdir -p "$evidence"
cd "$root"
if [[ "$action" == package ]]; then
  python3 "$root/scripts/package-m0.py"
  cp -- "$out/checksums.sha256" "$evidence/archive-checksums.txt"
  exit 0
fi
if [[ "$action" == replay || "$action" == benchmark ]]; then
  target="${2:-Linux}"; platform="${target,,}"
  player="$out/$platform/player/VectorLogistics.x86_64"
  [[ "$target" == Windows ]] && player="$out/$platform/player/VectorLogistics.exe"
  [[ -f "$player" ]] || { echo 'Build the target first.' >&2; exit 2; }
  args=(-force-glcore -screen-fullscreen 0 "--m0-output=$evidence" -logFile "$evidence/player.log")
  [[ "$target" == Windows ]] && args[0]=-force-d3d11
  if [[ "$action" == replay ]]; then args+=("--m0-replay=${3:-parity}"); expected=result.json; [[ "${3:-parity}" == parity ]] && expected=parity-comparison.json
  else args+=(--m0-benchmark=nominal "--m0-profile=${3:-Low}"); expected=performance.json; fi
  "$player" "${args[@]}"
  [[ -s "$evidence/$expected" ]] || { echo 'Player evidence is missing.' >&2; exit 1; }
  exit 0
fi
[[ -n "${UNITY_EDITOR:-}" && -f "$UNITY_EDITOR" ]] || { echo 'Set UNITY_EDITOR to the pinned installed editor.' >&2; exit 2; }
exec 9>"$out/.m0-cli.lock"
flock -n 9 || { echo 'Another M0 editor command is running.' >&2; exit 2; }
[[ ! -f "$root/Temp/UnityLockfile" ]] || { echo 'Close the editor or investigate the existing Unity lock.' >&2; exit 2; }
args=(-batchmode -projectPath "$root" -logFile "$evidence/editor.log")
case "$action" in
  validate) args+=(-quit -executeMethod VectorLogistics.Editor.ContentBuilder.Validate);;
  build) target="${2:-Linux}"; unity_target=StandaloneLinux64; [[ "$target" == Windows ]] && unity_target=StandaloneWindows64; args+=(-quit -buildTarget "$unity_target" -executeMethod "VectorLogistics.Editor.BuildCli.Build$target");;
  test) suite="${2:-EditMode}"; [[ "$suite" == EditMode || "$suite" == PlayMode ]] || exit 2; args+=(-runTests -testPlatform "$suite" -assemblyNames "VectorLogistics.${suite}Tests" -testResults "$evidence/tests.xml");;
  *) echo 'Usage: m0.sh validate | test EditMode|PlayMode | build Windows|Linux | replay Linux parity | benchmark Linux Low | package' >&2; exit 2;;
esac
"$UNITY_EDITOR" "${args[@]}"
if [[ "$action" == test ]]; then
  python3 - "$evidence/tests.xml" <<'PY'
import sys, xml.etree.ElementTree as ET
r=ET.parse(sys.argv[1]).getroot()
assert int(r.get('total', '0')) > 0 and int(r.get('failed', '0')) == 0 and r.get('result') in ('Passed','Success'), 'Tests failed or no tests executed'
PY
fi
if [[ "$action" == build ]]; then [[ -s "$out/${target,,}/player/BuildManifest.json" ]] || exit 1; fi
echo "Completed. Evidence: $evidence"
