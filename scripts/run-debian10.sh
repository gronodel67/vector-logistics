#!/usr/bin/env bash
set -euo pipefail
base="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
bash "$base/scripts/prepare-debian10-rootfs.sh"
# Keep mounts and the client in the same WSL lifetime/namespace.
if [[ "${M0_OFFLINE:-0}" = 1 ]]; then
  exec unshare --net chroot /var/lib/vector-logistics-m0/debian10 env DISPLAY=:0 SDL_VIDEODRIVER=x11 LIBGL_ALWAYS_SOFTWARE=1 HOME=/root "$@"
fi
exec chroot /var/lib/vector-logistics-m0/debian10 env DISPLAY=:0 SDL_VIDEODRIVER=x11 LIBGL_ALWAYS_SOFTWARE=1 HOME=/root "$@"
