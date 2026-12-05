#!/usr/bin/env bash
set -euo pipefail
root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
action="${1:-test}"
target="${2:-Linux}"
if [[ "$action" == test ]]; then exec bash scripts/m0.sh test "${2:-EditMode}"; fi
if [[ "$action" == package ]]; then exec python3 scripts/package-m1.py; fi
evidence="$root/out/M1/evidence/$(date -u +%Y%m%dT%H%M%SZ)-$action-${target,,}"
mkdir -p "$evidence" "$root/out/M0"
if [[ "$action" == build ]]; then
    [[ -f "${UNITY_EDITOR:-}" ]] || { echo 'Set UNITY_EDITOR to Unity 2022.3.62f3' >&2; exit 2; }
    exec 9>"$root/out/M0/.m0-cli.lock"
    flock -n 9 || { echo 'Another editor command is running' >&2; exit 2; }
    [[ ! -f Temp/UnityLockfile ]] || { echo 'Close the editor using this project' >&2; exit 2; }
    unity_target=StandaloneLinux64
    [[ "$target" == Windows ]] && unity_target=StandaloneWindows64
    "$UNITY_EDITOR" -batchmode -quit -projectPath "$root" -buildTarget "$unity_target" -executeMethod "VectorLogistics.Editor.FreightBuildCli.$target" -logFile "$evidence/editor.log"
    [[ -s "out/M1/${target,,}/player/BuildManifest.json" ]] || exit 1
else
    player="$root/out/M1/${target,,}/player/VectorLogistics.x86_64"
    graphics=-force-glcore
    [[ "$target" == Windows ]] && { player="$root/out/M1/windows/player/VectorLogistics.exe"; graphics=-force-d3d11; }
    case "$action" in
        replay) mode=--m1-demo; report=result.json;;
        load) mode=--m1-load; report=result.json;;
        parity) mode=--m1-parity; report=parity.json;;
        io) mode=--m1-io; report=io.json;;
        visual) mode=--m1-visual; report=visual.json;;
        clearance) mode=--m1-clearance; report=clearance.json;;
        clearance-load) mode=--m1-clearance; report=clearance.json;;
        *) echo 'Usage: m1.sh test EditMode|PlayMode | build Linux|Windows | replay|load|parity|visual|clearance Linux|Windows [fast] | package' >&2; exit 2;;
    esac
    args=("$graphics" -screen-fullscreen 0 "$mode" "--m1-output=$evidence" -logFile "$evidence/player.log")
    [[ "${3:-}" == fast ]] && args+=(--m1-fast)
    [[ "$action" == clearance-load ]] && args+=(--m1-load)
    "$player" "${args[@]}"
    python3 - "$evidence/$report" <<'PY'
import json, sys
with open(sys.argv[1], encoding='utf-8-sig') as source:
    report = json.load(source)
assert report.get('passed') is True, 'M1 audit failed'
PY
fi
echo "Completed. Evidence $evidence"
