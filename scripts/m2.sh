#!/usr/bin/env bash
set -euo pipefail
root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
action="${1:-test}"
target="${2:-Linux}"
if [[ "$action" == test ]]; then exec bash scripts/m0.sh test "${2:-EditMode}"; fi
if [[ "$action" == package ]]; then exec python3 scripts/package-m2.py; fi
evidence="$root/out/M2/evidence/$(date -u +%Y%m%dT%H%M%S%NZ)-$action-${target,,}"
mkdir -p "$evidence" "$root/out/M0"
if [[ "$action" == build || "$action" == validate ]]; then
    [[ -f "${UNITY_EDITOR:-}" ]] || { echo 'Set UNITY_EDITOR to Unity 2022.3.62f3' >&2; exit 2; }
    exec 9>"$root/out/M0/.m0-cli.lock"
    flock -n 9 || { echo 'Another editor command is running' >&2; exit 2; }
    [[ ! -f Temp/UnityLockfile ]] || { echo 'Close the editor using this project' >&2; exit 2; }
    unity_target=StandaloneLinux64
    [[ "$target" == Windows ]] && unity_target=StandaloneWindows64
    method="$target"
    [[ "$action" == validate ]] && method=Validate
    "$UNITY_EDITOR" -batchmode -quit -projectPath "$root" -buildTarget "$unity_target" -executeMethod "VectorLogistics.Editor.TownBuildCli.$method" -logFile "$evidence/editor.log"
    [[ "$action" == validate || -s "out/M2/${target,,}/player/BuildManifest.json" ]] || exit 1
    if [[ "$action" == build ]]; then cp "out/M2/${target,,}/player/BuildManifest.json" "out/M2/${target,,}/player/SourceInputs.json" "$evidence/"; fi
else
    player="$root/out/M2/${target,,}/player/VectorLogistics.x86_64"
    graphics=-force-glcore
    [[ "$target" == Windows ]] && { player="$root/out/M2/windows/player/VectorLogistics.exe"; graphics=-force-d3d11; }
    if [[ "$action" == soak ]]; then
        mkdir -p "$evidence/runtime"
        cp -a -- "$(dirname -- "$player")" "$evidence/runtime/"
        player="$evidence/runtime/player/$(basename -- "$player")"
    fi
    cp "$(dirname -- "$player")/BuildManifest.json" "$(dirname -- "$player")/SourceInputs.json" "$evidence/"
    case "$action" in
        benchmark) mode=--m2-benchmark; report=performance.json;;
        soak) mode=--m2-soak; report=soak.json;;
        crisis) mode=--m2-crisis; report=result.json;;
        replay) mode=--m2-demo; report=result.json;;
        load) mode=--m2-load; report=result.json;;
        parity) mode=--m2-parity; report=parity.json;;
        io) mode=--m2-io; report=io.json;;
        visual) mode=--m2-visual; report=visual.json;;
        input) mode=--m2-input; report=input.json;;
        clearance) mode=--m2-clearance; report=clearance.json;;
        clearance-load) mode=--m2-clearance; report=clearance.json;;
        *) echo 'Usage: m2.sh test EditMode|PlayMode | build Linux|Windows | replay|load|parity|visual|clearance Linux|Windows [fast] | package' >&2; exit 2;;
    esac
    args=("$graphics" -screen-fullscreen 0 "$mode" "--m2-output=$evidence" -logFile "$evidence/player.log")
    for option in "${@:3}"; do
        case "$option" in fast) args+=(--m2-fast);; quick) args+=(--m2-quick);; navigation-profile) [[ "$action" == benchmark ]] || exit 2; args+=(--m2-navigation-profile);; medium) args+=(--m2-medium);; variant) args+=(--m2-clock-variant);; load) args+=(--m2-load);; crisis) args+=(--m2-crisis);; drain=*) [[ "$action" == clearance || "$action" == clearance-load ]] || exit 2; args+=("--m2-drain-seconds=${option#drain=}");; motion) [[ "$action" == clearance || "$action" == clearance-load ]] || exit 2; args+=(--m2-motion-only); report=motion.json;; esac
    done
    [[ "$action" == clearance-load ]] && args+=(--m2-load)
    "$player" "${args[@]}"
    python3 - "$evidence/$report" <<'PY'
import json, sys
with open(sys.argv[1], encoding='utf-8-sig') as source:
    report = json.load(source)
assert report.get('passed') is True, 'M2 audit failed'
PY
fi
echo "Completed. Evidence $evidence"
