#!/usr/bin/env python3
"""Verify registered game package bytes and their platform container."""

import argparse
import hashlib
import json
from pathlib import Path
import plistlib
import tarfile
import zipfile


def require(condition, message):
    if not condition:
        raise ValueError(message)


def verify(directory, release):
    file = directory / release["file"]
    require(file.is_file() and not file.is_symlink(), "regular archive required")
    require(file.stat().st_size == release["bytes"], "size mismatch")
    with file.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    require(digest == release["sha256"], "SHA-256 mismatch")

    kind = release["archive"]
    mode = None
    manifest = None
    if kind == "zip" and release["platform"] == "windows":
        with zipfile.ZipFile(file) as archive:
            require(archive.namelist().count("BuildManifest.json") == 1, "ambiguous manifest")
            require(archive.getinfo("VectorLogistics.exe").file_size > 0, "missing Player")
            manifest = json.loads(archive.read("BuildManifest.json"))
        target, graphics = "StandaloneWindows64", "Direct3D11"
    elif kind == "tar.gz" and release["platform"] == "linux":
        with tarfile.open(file, "r:gz") as archive:
            require(archive.getnames().count("BuildManifest.json") == 1, "ambiguous manifest")
            player = archive.getmember("VectorLogistics.x86_64")
            require(player.isfile() and player.mode == 0o755, "Linux Player mode must be 0755")
            mode = "0755"
            with archive.extractfile("BuildManifest.json") as content:
                manifest = json.load(content)
        target, graphics = "StandaloneLinux64", "OpenGLCore"
    else:
        target, graphics = verify_container(file, release)
    if manifest:
        require(manifest["target"] == target and manifest["graphics"] == graphics, "target or renderer mismatch")
        require(manifest["buildId"] == release["buildId"], "buildId mismatch")
    return {"file": file.name, "bytes": file.stat().st_size, "sha256": digest,
            "buildId": release["buildId"], "target": target, "graphics": graphics,
            "mode": mode, "status": release["status"], "ownerAcceptance": manifest["ownerAcceptance"] if manifest else None}


def verify_container(file, release):
    platform = release["platform"]
    kind = release["archive"]
    require(file.name.lower().endswith("." + kind), "unexpected file extension")
    platform_settings = {
        "windows": ("StandaloneWindows64", "Direct3D11"),
        "linux": ("StandaloneLinux64", "OpenGLCore"),
        "android": ("Android", "Vulkan"),
        "macos": ("StandaloneOSX", "Metal"),
        "ios": ("iOS", "Metal"),
    }
    with file.open("rb") as stream:
        header = stream.read(16)
        if (platform, kind) == ("windows", "msi"):
            require(header.startswith(bytes.fromhex("d0cf11e0a1b11ae1")), "invalid Windows Installer storage")
        elif (platform, kind) == ("linux", "deb"):
            require(header.startswith(b"!<arch>\ndebian-b"), "invalid Debian package")
        elif (platform, kind) == ("linux", "rpm"):
            require(header.startswith(bytes.fromhex("edabeedb")), "invalid RPM package")
        elif (platform, kind) == ("linux", "appimage"):
            require(header.startswith(b"\x7fELF\x02") and header[8:11] == b"AI\x02", "invalid type 2 AppImage")
        elif (platform, kind) == ("macos", "dmg"):
            stream.seek(-512, 2)
            require(stream.read(4) == b"koly", "invalid Apple Disk Image trailer")
        elif (platform, kind) == ("android", "apk"):
            with zipfile.ZipFile(stream) as archive:
                names = set(archive.namelist())
                require({"AndroidManifest.xml", "lib/arm64-v8a/libunity.so", "lib/arm64-v8a/libil2cpp.so"} <= names,
                        "ARM64 IL2CPP Player is missing from the APK")
                require({"assets/bin/Data/globalgamemanagers", "assets/bin/Data/data.unity3d"} & names,
                        "Unity Player data is missing from the APK")
                if "x86-64" in release["architecture"]:
                    require({"lib/x86_64/libunity.so", "lib/x86_64/libil2cpp.so"} <= names,
                            "x86-64 IL2CPP Player is missing from the APK")
        elif (platform, kind) == ("ios", "ipa"):
            with zipfile.ZipFile(stream) as archive:
                names = set(archive.namelist())
                infos = [name for name in names if name.startswith("Payload/") and name.endswith(".app/Info.plist") and name.count("/") == 2]
                require(len(infos) == 1, "missing iOS application bundle")
                bundle = infos[0].removesuffix("Info.plist")
                info = plistlib.loads(archive.read(infos[0]))
                require({bundle + info["CFBundleExecutable"], bundle + "embedded.mobileprovision", bundle + "_CodeSignature/CodeResources"} <= names,
                        "signed iOS Player is incomplete")
        else:
            raise ValueError(f"unsupported package {platform}/{kind}")
    return platform_settings[platform]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--build-id", help="verify only package records for this build ID")
    args = parser.parse_args()
    registry = Path(__file__).resolve().parents[1] / "config/portal-releases.json"
    releases = json.loads(registry.read_text(encoding="utf-8"))
    try:
        selected = [entry for entry in releases.values() if not args.build_id or entry["buildId"] == args.build_id]
        require(selected, "no registered packages for this build ID")
        print(json.dumps([verify(args.directory, entry) for entry in selected], indent=2))
    except (KeyError, OSError, ValueError, tarfile.TarError, zipfile.BadZipFile) as error:
        parser.exit(1, f"Archive verification failed: {error}\n")


if __name__ == "__main__":
    main()
