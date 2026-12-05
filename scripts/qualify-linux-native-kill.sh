#!/usr/bin/env bash
set -euo pipefail
base="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
bash "$base/scripts/prepare-debian10-rootfs.sh"
root=/var/lib/vector-logistics-m0/debian10
output=/mnt/project/out/M0/evidence/build4-linux-native-kill
host_output="$base/out/M0/evidence/build4-linux-native-kill"
mkdir -p "$host_output"
player=/mnt/project/out/M0/linux/player/VectorLogistics.x86_64
unshare --net chroot "$root" env DISPLAY=:0 SDL_VIDEODRIVER=x11 LIBGL_ALWAYS_SOFTWARE=1 LP_NUM_THREADS=2 HOME=/root "$player" -force-glcore -screen-fullscreen 0 --m0-benchmark=security --m0-kill-save "--m0-output=$output" -logFile "$output/writer.log" &
writer=$!
for ((i=0;i<600;i++)); do
  [[ ! -f "$host_output/pre-replace.ready" ]] || break
  kill -0 "$writer" 2>/dev/null || { echo 'Writer exited before checkpoint' >&2; exit 1; }
  sleep 0.1
done
[[ -f "$host_output/pre-replace.ready" ]] || { echo 'Writer did not reach checkpoint' >&2; exit 1; }
[[ "$(readlink "/proc/$writer/exe")" == *VectorLogistics.x86_64 ]] || { echo 'Unexpected writer process' >&2; exit 1; }
kill -KILL "$writer"
wait "$writer" || true
unshare --net chroot "$root" env DISPLAY=:0 SDL_VIDEODRIVER=x11 LIBGL_ALWAYS_SOFTWARE=1 LP_NUM_THREADS=2 HOME=/root "$player" -force-glcore -screen-fullscreen 0 --m0-benchmark=security --m0-verify-kill "--m0-output=$output" -logFile "$output/verify.log"
cat "$host_output/process-termination.json"
