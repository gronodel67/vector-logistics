"""Package the two validated native outputs without debug/backup artifacts.

Python 3 standard library only. Linux executable mode is encoded explicitly,
including when archives are authored on Windows/NTFS.
"""
import gzip
import hashlib
import json
import os
from pathlib import Path
import tarfile
import uuid
import zipfile

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "out" / "M0"
EXCLUDED = ("BackUpThisFolder", "BurstDebugInformation", "DoNotShip")


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def files(folder):
    result = []
    for path in sorted(folder.rglob("*")):
        if any(word in part for part in path.relative_to(folder).parts for word in EXCLUDED):
            continue
        if path.is_symlink():
            raise ValueError(f"Unexpected symlink in native output: {path}")
        if path.is_file():
            result.append(path)
    return result


def commit(temp, target):
    if target.exists():
        backup = target.with_name(target.name + ".previous-" + uuid.uuid4().hex[:8])
        os.replace(target, backup)
    os.replace(temp, target)


def main():
    manifests = {}
    for platform, executable in (("windows", "VectorLogistics.exe"), ("linux", "VectorLogistics.x86_64")):
        folder = OUT / platform / "player"
        if not (folder / executable).is_file():
            raise ValueError(f"Missing {platform} native executable")
        manifests[platform] = json.loads((folder / "BuildManifest.json").read_text(encoding="utf-8-sig"))
    for field in ("sourceTreeHash", "buildId", "unityVersion", "unityRevision", "backend", "rulesVersion", "generatorVersion", "schemaVersion", "presetId", "configHash", "simulationSourceHash", "infrastructureSourceHash", "presentationSourceHash", "packageLockSha256", "assetRegisterSha256"):
        if manifests["windows"][field] != manifests["linux"][field]:
            raise ValueError(f"Native manifests disagree: {field}")
    archives = []
    for platform in ("windows", "linux"):
        folder = OUT / platform / "player"
        entries = files(folder)
        suffix = ".zip" if platform == "windows" else ".tar.gz"
        target = OUT / platform / ("vector-logistics-m0-" + platform + "-x64" + suffix)
        temp = target.with_name(target.name + ".tmp-" + uuid.uuid4().hex)
        if platform == "windows":
            with zipfile.ZipFile(temp, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
                for path in entries:
                    archive.write(path, path.relative_to(folder).as_posix())
        else:
            with temp.open("wb") as raw, gzip.GzipFile(filename="", mode="wb", fileobj=raw, mtime=0) as compressed, tarfile.open(fileobj=compressed, mode="w", format=tarfile.PAX_FORMAT) as archive:
                for path in entries:
                    info = archive.gettarinfo(str(path), path.relative_to(folder).as_posix())
                    info.uid = info.gid = 0
                    info.uname = info.gname = ""
                    info.mode = 0o755 if path.name in ("launch.sh", "create-launcher.sh", "VectorLogistics.x86_64", "UnityCrashHandler64") else 0o644
                    with path.open("rb") as stream:
                        archive.addfile(info, stream)
        commit(temp, target)
        archives.append({"platform": platform, "path": str(target.relative_to(ROOT)).replace("\\", "/"), "bytes": target.stat().st_size, "sha256": sha(target), "files": [{"path": path.relative_to(folder).as_posix(), "bytes": path.stat().st_size, "sha256": sha(path)} for path in entries]})
    manifest = {"buildId": manifests["windows"]["buildId"], "mode": "internal review and qualification; owner gate pending", "manifests": manifests, "archives": archives}
    (OUT / "BuildManifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    (OUT / "checksums.sha256").write_text("".join(item["sha256"] + "  " + item["path"] + "\n" for item in archives), encoding="ascii")
    print(json.dumps([{key: item[key] for key in ("path", "bytes", "sha256")} for item in archives], indent=2))


if __name__ == "__main__":
    main()
