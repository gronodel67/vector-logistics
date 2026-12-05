#!/usr/bin/env python3
"""Package the same Unity x86-64 Linux Player as a DEB, RPM and AppImage."""

import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile


NAME = "vector-logistics"
PLAYER = "VectorLogistics.x86_64"
DESKTOP = """[Desktop Entry]
Version=1.0
Type=Application
Name=Vector Logistics
Name[ru]=Вектор Логистики
Comment=Manage an industrial transport network
Comment[ru]=Управляйте промышленной транспортной сетью
Exec=vector-logistics
Icon=vector-logistics
Terminal=false
Categories=Game;StrategyGame;
"""


def write(path: Path, text: str, mode: int = 0o644) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8")
    path.chmod(mode)


def run(*args, environment=None) -> None:
    subprocess.run(args, env=environment, check=True)


def package(player: Path, output: Path, version: str, revision: int, tool: Path, runtime: Path) -> None:
    manifest = json.loads((player / "BuildManifest.json").read_text(encoding="utf-8-sig"))
    if manifest["target"] != "StandaloneLinux64" or not (player / PLAYER).is_file():
        raise ValueError("a Linux x86-64 Player with BuildManifest.json is required")
    if any(path.is_symlink() for path in player.rglob("*")):
        raise ValueError("the Player directory must contain regular files")
    build = manifest["buildId"]
    if not re.fullmatch(r"[a-zA-Z0-9._-]{1,90}", build):
        raise ValueError("invalid build ID")
    output.mkdir(parents=True, exist_ok=True)
    names = {kind: output / f"{NAME}-{build}-linux-x64.{kind}" for kind in ("deb", "rpm", "AppImage")}
    if any(file.exists() for file in names.values()):
        raise FileExistsError("output already contains a package for this build")

    icon = Path(__file__).resolve().parents[1] / "Assets/VectorLogistics/UI/AppIcon/vector-logistics-256.png"
    with tempfile.TemporaryDirectory(prefix="vl-linux-packages-") as temporary:
        work = Path(temporary)
        root = work / "root"
        app = root / "usr/lib" / NAME
        shutil.copytree(player, app)
        (app / PLAYER).chmod(0o755)
        write(root / "usr/bin" / NAME, f'#!/bin/sh\nexec /usr/lib/{NAME}/{PLAYER} "$@"\n', 0o755)
        desktop = root / "usr/share/applications" / f"{NAME}.desktop"
        write(desktop, DESKTOP)
        installed_icon = root / "usr/share/icons/hicolor/256x256/apps" / f"{NAME}.png"
        installed_icon.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(icon, installed_icon)
        run("desktop-file-validate", desktop)

        deb = work / "candidate.deb"
        write(root / "DEBIAN/control", f"""Package: {NAME}
Version: {version}-{revision}
Section: games
Priority: optional
Architecture: amd64
Maintainer: Leocallidus Games
Depends: libc6, libstdc++6, libx11-6, libxcursor1, libxrandr2, libxi6, libgl1
Description: Industrial transport strategy game
 Operate factories, build road and rail routes, and deliver goods for a contract.
""")
        run("dpkg-deb", "--root-owner-group", "--build", root, deb)
        (root / "DEBIAN/control").unlink()
        (root / "DEBIAN").rmdir()

        spec = work / "vector-logistics.spec"
        write(spec, f"""Name: {NAME}
Version: {version}
Release: {revision}
Summary: Industrial transport strategy game
License: Proprietary
BuildArch: x86_64
AutoReqProv: no
Requires: glibc, libstdc++, libX11, libXcursor, libXrandr, libXi, mesa-libGL
%global __os_install_post %{{nil}}
%description
Operate factories, build road and rail routes, and deliver goods for a contract.
%install
mkdir -p "%{{buildroot}}"
cp -a "{root}/usr" "%{{buildroot}}/"
%files
/usr/bin/{NAME}
/usr/lib/{NAME}
/usr/share/applications/{NAME}.desktop
/usr/share/icons/hicolor/256x256/apps/{NAME}.png
""")
        rpm_root = work / "rpm"
        run("rpmbuild", "-bb", "--define", f"_topdir {rpm_root}", "--define", f"_dbpath {work / 'rpm-db'}", spec)
        rpm, = (rpm_root / "RPMS/x86_64").glob("*.rpm")

        write(root / "AppRun", f'#!/bin/sh\nset -eu\nappdir=$(dirname "$(readlink -f "$0")")\nexec "$appdir/usr/lib/{NAME}/{PLAYER}" "$@"\n', 0o755)
        shutil.copyfile(desktop, root / desktop.name)
        shutil.copyfile(icon, root / f"{NAME}.png")
        image = work / "candidate.AppImage"
        environment = os.environ | {"APPIMAGE_EXTRACT_AND_RUN": "1", "ARCH": "x86_64"}
        run(tool, "--runtime-file", runtime, root, image, environment=environment)
        for kind, file in [("deb", deb), ("rpm", rpm), ("AppImage", image)]:
            shutil.copyfile(file, names[kind])
        names["AppImage"].chmod(0o755)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--version", required=True)
    parser.add_argument("--revision", type=int, default=1)
    parser.add_argument("--appimage-tool", required=True, type=Path)
    parser.add_argument("--appimage-runtime", required=True, type=Path)
    args = parser.parse_args()
    if not re.fullmatch(r"\d+\.\d+\.\d+", args.version):
        parser.error("--version must be major.minor.patch")
    if args.revision < 1:
        parser.error("--revision must be positive")
    package(args.player.resolve(), args.output.resolve(), args.version, args.revision,
            args.appimage_tool.resolve(), args.appimage_runtime.resolve())


if __name__ == "__main__":
    main()
