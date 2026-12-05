#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 3 ]]; then
    printf '%s\n' 'Usage: package-macos-linux.sh <macOS-player> <output> <libdmg-build>' >&2
    exit 2
fi

player=$(cd "$1" && pwd)
mkdir -p "$2"
output=$(cd "$2" && pwd)
tools=$(cd "$3" && pwd)
hfs="$tools/hfs/hfsplus"
dmg="$tools/dmg/dmg"
application="$player/VectorLogistics.app"
executable=$(python3 -c 'import plistlib,sys; print(plistlib.load(open(sys.argv[1], "rb"))["CFBundleExecutable"])' "$application/Contents/Info.plist")
build=$(python3 - "$player/BuildManifest.json" "$application/Contents/MacOS/$executable" <<'PY'
import json, struct, sys

with open(sys.argv[1], encoding='utf-8-sig') as source:
    manifest = json.load(source)
if manifest['target'] != 'StandaloneOSX' or manifest['graphics'] != 'Metal':
    raise SystemExit('macOS Metal Player required')
with open(sys.argv[2], 'rb') as binary:
    magic, count = struct.unpack('>II', binary.read(8))
    if magic != 0xcafebabe or count != 2:
        raise SystemExit('universal Mach-O Player required')
    architectures = {struct.unpack('>IIIII', binary.read(20))[0] for _ in range(count)}
    if architectures != {0x01000007, 0x0100000c}:
        raise SystemExit('Intel and Apple Silicon slices required')
print(manifest['buildId'])
PY
)
[[ "$build" =~ ^[A-Za-z0-9._-]{1,90}$ ]]
name="vector-logistics-$build-macos-universal.dmg"
test ! -e "$output/$name"

work=$(mktemp -d "${TMPDIR:-/tmp}/vl-dmg.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
mkdir "$work/disk"
cp -a "$application" "$work/disk/Vector Logistics.app"
cp -a "$player/THIRD_PARTY_NOTICES" "$player/LAUNCH.txt" "$player/BuildManifest.json" "$work/disk/"
ln -s /Applications "$work/disk/Applications"
find "$work/disk" -type d -exec chmod 0755 '{}' +
find "$work/disk" -type f -exec chmod 0644 '{}' +
chmod 0755 "$work/disk/Vector Logistics.app/Contents/MacOS/$executable"

volume="$work/volume.hfs"
size=$(du --apparent-size -sk "$work/disk" | cut -f 1)
truncate -s "$(( size + size / 4 + 32768 ))K" "$volume"
mkfs.hfsplus -v 'Vector Logistics' "$volume"
"$hfs" --symlinks clone_link "${volume}" addall "$work/disk"
"$dmg" build "$volume" "$work/$name"
"$dmg" extract "$work/$name" "$work/check.hfs"
fsck.hfsplus -fn "$work/check.hfs"
"$hfs" "$work/check.hfs" ls /
"$hfs" "$work/check.hfs" extract "/Vector Logistics.app/Contents/MacOS/$executable" "$work/check-player"
cmp "$work/check-player" "$application/Contents/MacOS/$executable"
mv -- "$work/$name" "$output/$name"
sha256sum "$output/$name"
