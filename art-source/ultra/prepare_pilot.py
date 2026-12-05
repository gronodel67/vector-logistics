"""Verify the private GLB inputs and prepare the Unity pilot import directory."""

import argparse
import hashlib
import json
import subprocess
from pathlib import Path


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def main(args):
    local = Path(__file__).resolve().parent
    manifest = json.loads((local / "runtime-manifest.json").read_text(encoding="utf-8"))
    catalog = json.loads((local / "pilot-catalog.json").read_text(encoding="utf-8"))
    rows = {row["Folder"]: row for row in catalog["Visuals"]}
    if catalog["Version"] != manifest["catalogVersion"] or set(rows) != {item["folder"] for item in manifest["models"]}:
        raise ValueError("The source manifest and pilot catalog differ")

    version = subprocess.check_output([str(args.blender), "--version"], text=True).splitlines()[0]
    if version != f"Blender {manifest['blender']}":
        raise ValueError(f"Expected Blender {manifest['blender']}, got {version}")
    if args.output.exists():
        raise FileExistsError(f"Use a new output directory: {args.output}")
    inputs = []
    for model in manifest["models"]:
        directories = {"variants": args.variants, "expansion": args.expansion, "acceptance": args.acceptance}
        directory = directories.get(model.get("origin"), args.workers if rows[model["folder"]]["Humanoid"] else args.scenery)
        if directory is None:
            raise ValueError(f"Source directory for {model['folder']} was not supplied")
        source = directory / model["glb"]
        if sha256(source) != model["sha256"]:
            raise ValueError(f"Wrong source version: {source}")
        inputs.append((model, source))

    args.output.mkdir(parents=True)
    for model, source in inputs:
        row = rows[model["folder"]]
        flags = ["--human"] if row["Humanoid"] else []
        flags += [f"--forward={model['forward']}", "--cut-bottom", str(model["cutBottom"]),
                  "--base-ratio", str(model["baseRatio"]), "--ratio", *map(str, model["ratios"])]
        if model.get("crop"):
            flags += ["--crop", *map(str, model["crop"])]
        if model.get("crossSection"):
            flags += ["--cross-section", *map(str, model["crossSection"])]
        if model.get("pitch"):
            flags += ["--pitch", str(model["pitch"])]
        if model.get("roughnessFloor"):
            flags += ["--roughness-floor", str(model["roughnessFloor"])]
        asset = args.output / row["Folder"]
        subprocess.run([str(args.blender), "--background", "--factory-startup", "--threads", "4",
                        "--python-exit-code", "1", "--python", str(local / "prepare_visual.py"),
                        "--", str(source.resolve()), str(asset.resolve()), *flags], check=True)
        geometry = json.loads((asset / "geometry.json").read_text(encoding="utf-8"))
        if geometry["triangles"] != model["triangles"] or len(geometry["triangles"]) != row["Levels"]:
            raise ValueError(f"Unexpected geometry budget for {asset.name}: {geometry['triangles']}")
    (args.output / "catalog.json").write_bytes((local / "pilot-catalog.json").read_bytes())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--blender",required=True,type=Path)
    parser.add_argument("--workers",required=True,type=Path)
    parser.add_argument("--scenery",required=True,type=Path)
    parser.add_argument("--variants",type=Path)
    parser.add_argument("--expansion",type=Path)
    parser.add_argument("--acceptance",type=Path)
    parser.add_argument("--output",required=True,type=Path)
    main(parser.parse_args())
