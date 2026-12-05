#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 3 || $(uname -s) != Darwin ]]; then
    printf '%s\n' 'Usage on macOS:' '  package-apple.sh macos <player> <output> [--closed-test]' \
        '  package-apple.sh ios <player> <output> <ExportOptions.plist>' >&2
    exit 2
fi

mode=$1
player=$(cd "$2" && pwd)
mkdir -p "$3"
output=$(cd "$3" && pwd)
build=$(python3 -c 'import json, sys; print(json.load(open(sys.argv[1], encoding="utf-8-sig"))["buildId"])' "$player/BuildManifest.json")
[[ "$build" =~ ^[A-Za-z0-9._-]{1,90}$ ]]
work=$(mktemp -d "${TMPDIR:-/tmp}/vl-apple.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT

case "$mode" in
    macos)
        application="$player/VectorLogistics.app"
        test -d "$application"
        executable=$(/usr/libexec/PlistBuddy -c 'Print CFBundleExecutable' "$application/Contents/Info.plist")
        lipo "$application/Contents/MacOS/$executable" -verify_arch x86_64 arm64
        name="vector-logistics-$build-macos-universal.dmg"
        image="$work/$name"
        test ! -e "$output/$name"
        mkdir "$work/disk"
        ditto "$application" "$work/disk/Vector Logistics.app"
        ditto "$player/THIRD_PARTY_NOTICES" "$work/disk/THIRD_PARTY_NOTICES"
        ln -s /Applications "$work/disk/Applications"
        if [[ ${4:-} == --closed-test ]]; then
            codesign --verify --deep --strict "$work/disk/Vector Logistics.app"
        else
            : "${VL_MAC_SIGN_IDENTITY:?Developer ID Application identity required}"
            : "${VL_MAC_NOTARY_PROFILE:?notarytool keychain profile required}"
            codesign --verify --deep --strict "$work/disk/Vector Logistics.app"
        fi
        hdiutil create -fs HFS+ -volname 'Vector Logistics' -srcfolder "$work/disk" -format UDZO "$image"
        if [[ ${4:-} != --closed-test ]]; then
            codesign --sign "$VL_MAC_SIGN_IDENTITY" --timestamp "$image"
            xcrun notarytool submit "$image" --keychain-profile "$VL_MAC_NOTARY_PROFILE" --wait
            xcrun stapler staple "$image"
            xcrun stapler validate "$image"
        fi
        hdiutil verify "$image"
        mv -- "$image" "$output/$name"
        ;;
    ios)
        options=${4:?ExportOptions.plist required for registered devices}
        team=${VL_IOS_TEAM_ID:?Apple Developer Team ID is required}
        [[ "$team" =~ ^[A-Z0-9]{10}$ ]]
        plutil -lint "$options"
        name="vector-logistics-$build-ios-arm64.ipa"
        test ! -e "$output/$name"
        xcodebuild -project "$player/xcode/Unity-iPhone.xcodeproj" -scheme Unity-iPhone -configuration Release \
            -destination 'generic/platform=iOS' -archivePath "$work/VectorLogistics.xcarchive" \
            -allowProvisioningUpdates "DEVELOPMENT_TEAM=$team" archive
        xcodebuild -exportArchive -archivePath "$work/VectorLogistics.xcarchive" \
            -exportOptionsPlist "$options" -exportPath "$work/export" -allowProvisioningUpdates
        files=("$work/export/"*.ipa)
        [[ ${#files[@]} -eq 1 && -f ${files[0]} ]]
        ditto -x -k "${files[0]}" "$work/ipa"
        apps=("$work/ipa/Payload/"*.app)
        [[ ${#apps[@]} -eq 1 && -f ${apps[0]}/embedded.mobileprovision ]]
        codesign --verify --deep --strict "${apps[0]}"
        mv -- "${files[0]}" "$output/$name"
        ;;
    *)
        printf 'Unknown Apple platform: %s\n' "$mode" >&2
        exit 2
        ;;
esac
shasum -a 256 "$output/$name"
