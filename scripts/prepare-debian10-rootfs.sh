#!/usr/bin/env bash
set -euo pipefail
# Dedicated qualification userland, never a replacement for the host OS.
base="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
test "$(id -u)" = 0
root=/var/lib/vector-logistics-m0/debian10
test -f "$root/etc/debian_version"
printf '%s\n' 'deb https://archive.debian.org/debian buster main' > "$root/etc/apt/sources.list"
printf '%s\n' 'Acquire::Check-Valid-Until "false";' > "$root/etc/apt/apt.conf.d/99archive"
for item in dev proc sys; do
  mkdir -p "$root/$item"
  mountpoint -q "$root/$item" || mount --rbind "/$item" "$root/$item"
done
mkdir -p "$root/mnt/project" "$root/mnt/wslg" "$root/tmp/.X11-unix"
mountpoint -q "$root/mnt/project" || mount --bind "$base" "$root/mnt/project"
mountpoint -q "$root/mnt/wslg" || mount --bind /mnt/wslg "$root/mnt/wslg"
mountpoint -q "$root/tmp/.X11-unix" || mount --bind /tmp/.X11-unix "$root/tmp/.X11-unix"
chroot "$root" apt-get update
chroot "$root" env DEBIAN_FRONTEND=noninteractive apt-get install -y binutils file libstdc++6 libgcc1 libgl1-mesa-glx libxcursor1 libxrandr2 libasound2 libxinerama1 libxi6 libgtk-3-0 libudev1 libpulse0 libxss1 mesa-utils strace ca-certificates
chroot "$root" cat /etc/os-release
chroot "$root" ldd --version
