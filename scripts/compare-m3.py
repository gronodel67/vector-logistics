"""Compare two M3 or M4 Player evidence directories."""
import argparse
import json
from pathlib import Path


def content(path):
    with path.open(encoding="utf-8-sig") as stream:
        return json.load(stream)


def compare_events(left, right, differences):
    a, b = left / "events.json", right / "events.json"
    if not a.exists() and not b.exists():
        return
    if not a.exists() or not b.exists() or content(a) != content(b):
        differences.append("events.json")


def compare(left, right):
    if (left / "map.json").exists():
        a, b = (content(folder / "map.json") for folder in (left, right))
        return {
            "kind": "map",
            "cases": len(a["samples"]),
            "passed": a.get("passed") is True and b.get("passed") is True
            and len(a["samples"]) == 300 and a["samples"] == b["samples"],
        }
    if (left / "load.json").exists():
        a, b = (content(folder / "load.json") for folder in (left, right))
        fields = (
            "fixture", "Seed", "ConfigHash", "startTick", "endTick", "initial",
            "final", "observedProductionSites", "transfers", "samples",
            "deadlocks", "hash", "outcome", "carriers",
        )
        differences = [key for key in fields if key not in a or key not in b or a[key] != b[key]]
        restores = [
            [(item["phase"], item["Tick"], item["hash"]) for item in result["checkpoints"]]
            for result in (a, b)
        ]
        if restores[0] != restores[1]:
            differences.append("checkpoints")
        if (left / "load-transfers.csv").read_text(encoding="utf-8-sig") != (right / "load-transfers.csv").read_text(encoding="utf-8-sig"):
            differences.append("load-transfers.csv")
        compare_events(left, right, differences)
        return {
            "kind": "load", "seed": a["Seed"], "preset": a["fixture"], "tick": a["endTick"],
            "hash": a["hash"], "days": len(a["samples"]), "differences": differences,
            "passed": a.get("passed") is True and b.get("passed") is True and not differences,
        }

    a, b = (content(folder / "result.json") for folder in (left, right))
    fields = (
        "Scenario", "PresetId", "Seed", "product", "deliveryTarget", "Delivered",
        "population", "prosperity", "Cash", "ConfigHash", "tick", "outcome",
        "GeneratorVersion", "RulesVersion", "hash", "hashes", "economy",
        "transport",
    )
    differences = [field for field in fields if field not in a or field not in b or a[field] != b[field]]
    for journal in ("commands.json", "batches.json", "market.json"):
        left_record = left / journal
        right_record = right / journal
        if left_record.exists() and right_record.exists():
            if content(left_record) != content(right_record):
                differences.append(journal)
        else:
            differences.append(journal)
    checkpoints = [
        [(item["marker"], item["Tick"], item["hash"]) for item in result["checkpoints"]]
        for result in (a, b)
    ]
    if checkpoints[0] != checkpoints[1]:
        differences.append("checkpoints")
    if (left / "transfers.csv").read_text(encoding="utf-8-sig") != (right / "transfers.csv").read_text(encoding="utf-8-sig"):
        differences.append("transfers.csv")
    compare_events(left, right, differences)
    return {
        "kind": "replay", "seed": a["Seed"], "preset": a["PresetId"],
        "product": a["product"], "tick": a["tick"], "hash": a["hash"],
        "leftCheckpoints": len(a["checkpoints"]), "rightCheckpoints": len(b["checkpoints"]),
        "differences": differences,
        "passed": a.get("passed") is True and b.get("passed") is True and not differences,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("left", type=Path)
    parser.add_argument("right", type=Path)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    result = compare(args.left, args.right)
    report = json.dumps(result, ensure_ascii=False, indent=2)
    if args.output:
        args.output.write_text(report + "\n", encoding="utf-8")
    print(report)
    raise SystemExit(0 if result["passed"] else 1)


if __name__ == "__main__":
    main()
