#!/usr/bin/env bash
set -euo pipefail
root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
series="${VL_INDUSTRY_SERIES:-M3}"
case "$series" in M3) cli=IndustryBuildCli;; M4) cli=EventBuildCli;; M5) cli=RivalBuildCli;; M6) cli=ReleaseBuildCli;; *) exit 2;; esac
action="${1:-validate}"
target="${2:-Linux}"
if [[ "$action" == package ]]; then
    if [[ "$series" == M6 ]]; then exec python3 scripts/package-m6.py; fi
    exec python3 scripts/package-m2.py --series "$series"
fi
if [[ "$action" == test ]]; then
    suite="${2:-EditMode}"
    case "$suite" in EditMode|PlayMode) ;; *) echo 'Suite must be EditMode or PlayMode' >&2; exit 2;; esac
    target=Linux
fi
case "$target" in Linux|Windows) ;; *) echo 'Target must be Linux or Windows' >&2; exit 2;; esac
evidence="$root/out/$series/evidence/$(date -u +%Y%m%dT%H%M%S%NZ)-$action-${target,,}"
branch=
release=()
if [[ "${VL_M6_RELEASE:-0}" == 1 && "$series" == M6 && "$action" == build ]]; then
    branch=release/
    release+=(--m6-release)
fi
player_root="$root/out/$series/$branch${target,,}/player"
mkdir -p "$evidence" "$root/out/M0"
if [[ "$action" == build || "$action" == validate || "$action" == test ]]; then
    [[ -f "${UNITY_EDITOR:-}" ]] || { echo 'Set UNITY_EDITOR to Unity 2022.3.62f3' >&2; exit 2; }
    exec 9>"$root/out/M0/.m0-cli.lock"
    flock -n 9 || { echo 'Another editor command is running' >&2; exit 2; }
    [[ ! -f Temp/UnityLockfile ]] || { echo 'Close the editor using this project' >&2; exit 2; }
    method="$target"
    [[ "$action" == validate ]] && method=Validate
    unity_target=StandaloneLinux64
    [[ "$target" == Windows ]] && unity_target=StandaloneWindows64
    if [[ "$action" == test ]]; then
        args=(-batchmode -projectPath "$root" -runTests -testPlatform "$suite"
            -assemblyNames "VectorLogistics.${suite}Tests" -testResults "$evidence/$suite.xml" -logFile "$evidence/editor.log")
        [[ "$suite" == EditMode ]] && args+=(-nographics)
        if [[ -n "${3:-}" ]]; then args+=(-testFilter "$3"); fi
        "$UNITY_EDITOR" "${args[@]}"
        python3 - "$evidence/$suite.xml" <<'PY'
import sys
import xml.etree.ElementTree as ET
root = ET.parse(sys.argv[1]).getroot()
if int(root.attrib['total']) < 1 or int(root.attrib['failed']) != 0:
    raise SystemExit('Tests failed or none ran')
PY
    else
        if [[ "$action" == build && -d "$player_root" ]]; then
            player="$player_root/VectorLogistics.x86_64"
            [[ "$target" == Windows ]] && player="$player_root/VectorLogistics.exe"
            if pgrep -f -- "^$player([[:space:]]|$)" >/dev/null; then
                echo 'The target Player is running' >&2
                exit 2
            fi
        fi
        "$UNITY_EDITOR" -batchmode -nographics -quit -projectPath "$root" -buildTarget "$unity_target" \
            -executeMethod "VectorLogistics.Editor.$cli.$method" -logFile "$evidence/editor.log" "${release[@]}"
    fi
    if [[ "$action" == build ]]; then
        cp "$player_root/BuildManifest.json" "$player_root/SourceInputs.json" "$evidence/"
    fi
else
    player="$player_root/VectorLogistics.x86_64"
    graphics=-force-glcore
    [[ "$target" == Windows ]] && { player="$player_root/VectorLogistics.exe"; graphics=-force-d3d11; }
    cp "$player_root/BuildManifest.json" "$player_root/SourceInputs.json" "$evidence/"
    args=("$graphics" -screen-fullscreen 0 -logFile "$evidence/player.log")
    rival_action=false
    if [[ "$action" == rival || "$action" == rival-playback ]]; then
        [[ "$series" == M5 || "$series" == M6 ]] || exit 2
        rival_action=true
        args+=("--m5-output=$evidence" -batchmode -nographics)
    else
        args+=("--m3-output=$evidence")
        if [[ "$series" != M3 ]]; then args+=(--m4); fi
    fi
    case "$action" in
        map) args+=(--m3-map -batchmode -nographics); report=map.json;;
        io) args+=(--m3-io -batchmode -nographics); report=io.json;;
        visual)
            args+=(--m3-visual); report=visual.json
            if [[ "$series" == M6 ]]; then args+=(--m6-visual); fi
            if [[ "$series" == M5 || "$series" == M6 ]]; then args+=(--m5-visual "--m5-output=$evidence"); fi;;
        clearance) args+=(--m3-clearance); report=clearance.json;;
        benchmark)
            args+=(--m3-benchmark); report=performance.json
            if [[ "$series" == M6 ]]; then args+=(--m6-active-strategy); fi
            if [[ "$series" == M5 || "$series" == M6 ]]; then args+=("--m5-output=$evidence"); fi;;
        load) args+=(--m3-load -batchmode -nographics); report=load.json;;
        soak) args+=(--m3-soak); report=load.json;;
        replay) args+=(--m3-demo); report=result.json;;
        playback) report=result.json;;
        rival) args+=(--m5-audit); report=result.json;;
        rival-playback) report=result.json;;
        *) echo 'Unknown action' >&2; exit 2;;
    esac
    solo=false
    for option in "${@:3}"; do
        if $rival_action; then
            case "$option" in
                seed=*|difficulty=*) args+=("--m5-$option");;
                checkpoints|verify) args+=("--m5-$option");;
                parity) [[ "$series" == M6 ]] || exit 2; args+=(--m6-parity);;
                recording=*) args+=("--m5-playback=$(realpath -- "${option#recording=}")");;
                player-input=*) args+=("--m5-player-input=$(realpath -- "${option#player-input=}")");;
                *) echo "Unknown rival option $option" >&2; exit 2;;
            esac
            continue
        fi
        case "$option" in
            fast) args+=(--m3-fast -batchmode -nographics);;
            checkpoints) args+=(--m3-checkpoints);;
            variant) args+=(--m3-clock-variant);;
            mixed) args+=(--m3-mixed);;
            strike) args+=(--m4-strike);;
            medium) args+=(--m3-medium);;
            quick) args+=(--m3-quick);;
            full-network) args+=(--m3-load);;
            solo) solo=true;;
            drain=*) args+=("--m2-drain-seconds=${option#drain=}");;
            seed=*|difficulty=*|speed=*|preset=*) args+=("--m3-$option");;
            compatibility=*) args+=("--m3-compatibility=$(realpath -- "${option#compatibility=}")");;
            recording=*) args+=("--m3-playback=$(realpath -- "${option#recording=}")");;
            *) echo "Unknown option $option" >&2; exit 2;;
        esac
    done
    if [[ "$series" == M5 || "$series" == M6 ]] && ! $solo; then
        case "$action" in benchmark|load|soak) args+=(--m5-paired "--m5-output=$evidence");; esac
    fi
    "$player" "${args[@]}"
    python3 - "$evidence/$report" <<'PY'
import json, sys
with open(sys.argv[1], encoding='utf-8-sig') as source:
    assert json.load(source).get('passed') is True
PY
fi
echo "Evidence $evidence"
