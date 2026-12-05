"""Compare independently produced M5 player and rival command streams."""
import argparse
import json
from pathlib import Path


def read(path):
    with path.open(encoding="utf-8-sig") as stream:
        return json.load(stream)


def files(root):
    return {path.name: path for path in root.glob("commands-*.json")}


def first_difference(left, right):
    for field in ("SchemaVersion", "SessionSchema", "Strategy", "Seed", "PresetId", "ConfigHash", "Contract"):
        if left[field] != right[field]:
            return {"field": field, "left": left[field], "right": right[field]}
    for side in ("Player", "Rival"):
        a, b = left[side], right[side]
        if a == b:
            continue
        for field, tick in (("Decisions", "ObservationTick"), ("Hashes", "Tick")):
            for index, (first, second) in enumerate(zip(a[field], b[field])):
                if first != second:
                    return {"side": side, "field": field, "index": index, "tick": first[tick],
                            "left": first, "right": second}
            if len(a[field]) != len(b[field]):
                return {"side": side, "field": field, "left_count": len(a[field]), "right_count": len(b[field])}
        for field in ("InitialHash", "FinalTick", "Outcome", "FinalHash"):
            if a[field] != b[field]:
                return {"side": side, "field": field, "left": a[field], "right": b[field]}
    return None


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("first", type=Path)
    parser.add_argument("second", type=Path)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    first, second = files(args.first), files(args.second)
    comparable = sorted(first.keys() & second.keys())
    differences = {}
    for name in comparable:
        trace = read(first[name])
        difference = first_difference(trace, read(second[name]))
        events = f"events-{trace['Seed']}.json"
        if difference is None and read(args.first / events) != read(args.second / events):
            difference = {"field": "events"}
        if difference is not None:
            differences[name] = difference
    passed = bool(comparable) and first.keys() == second.keys() and not differences
    report = json.dumps({"passed": passed, "count": len(comparable), "differences": differences,
                         "missing_from_first": sorted(second.keys() - first.keys()),
                         "missing_from_second": sorted(first.keys() - second.keys())}, indent=2)
    if args.output:
        args.output.write_text(report + "\n", encoding="utf-8")
    print(report)
    return 0 if passed else 1


if __name__ == "__main__":
    raise SystemExit(main())
