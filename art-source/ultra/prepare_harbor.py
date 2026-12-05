"""Extend the prepared wildlife catalog with the closed-test harbor models."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("blender", type=Path)
    parser.add_argument("base", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    source = Path(__file__).resolve().parent
    output = args.output.resolve()
    manifest = json.loads((source / "harbor-manifest.json").read_text(encoding="utf-8"))
    catalog = json.loads((args.base / "catalog.json").read_text(encoding="utf-8-sig"))
    if catalog["Version"] != manifest["baseCatalogVersion"]:
        parser.error("The prepared base catalog has a different version.")
    for model in manifest["models"]:
        original = source / "harbor" / f"{model['folder']}.glb"
        if hashlib.sha256(original.read_bytes()).hexdigest() != model["sha256"]:
            parser.error(f"Source checksum mismatch: {original.name}")

    if output.exists():
        parser.error("The output catalog already exists.")
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as scratch:
        prepared = Path(scratch) / "catalog"
        shutil.copytree(args.base, prepared)
        for model in manifest["models"]:
            folder = prepared / model["folder"]
            original = source / "harbor" / f"{model['folder']}.glb"
            subprocess.run([
                str(args.blender.resolve()), "-b", "-t", "4", "--python-exit-code", "1",
                "--python", str(source / "prepare_visual.py"), "--", str(original), str(folder),
                f"--forward={model['sourceForward']}", "--roughness-floor", ".35", "--ratio", "1", ".48", ".21",
            ], check=True)
            geometry = json.loads((folder / "geometry.json").read_text(encoding="utf-8"))
            if geometry["triangles"] != model["triangles"]:
                raise ValueError(f"Unexpected LOD triangle counts: {model['folder']}")
            catalog["Visuals"].append({
                "VisualId": model["visualId"], "Folder": model["folder"], "Group": "freight",
                "Levels": len(model["triangles"]), "Humanoid": False,
            })

        catalog["Version"] = manifest["catalogVersion"]
        (prepared / "catalog.json").write_text(json.dumps(catalog, indent=2) + "\n", encoding="utf-8")
        prepared.rename(output)


if __name__ == "__main__":
    main()
