"""Prepare, run and compare a fixed M6 terminal parity plan."""

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
from copy import deepcopy
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


CONTROL = (31, 2, 20261101, 4, 0, 5, 4294967295, 1, 11, 37)
DIFFICULTY = ("Easy", "Normal", "Hard")


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def plan(map_path, recordings, output):
    audited = read(map_path)
    if not audited["passed"] or audited["passedCases"] != 300:
        raise ValueError("The source map qualification must contain 300 passing cases")
    cases = {(row["seed"], row["PresetId"]): row for row in audited["samples"]}
    winners = [read(path) for path in recordings]
    if not winners or {row["Industry"]["Product"] for row in winners} != {9, 10, 11}:
        raise ValueError("Supply winning recordings covering all three products")
    winner_by_seed = {row["Seed"]: row for row in winners}
    baseline = deepcopy(winners[0])
    candidates = list(dict.fromkeys((*CONTROL, *winner_by_seed, *(row["seed"] for row in audited["samples"]))))
    checked = []
    coverage = set()
    for index, seed in enumerate(candidates[:100]):
        won = winner_by_seed.get(seed)
        difficulty = won["Industry"]["Difficulty"] if won else (1 if seed in CONTROL else index % 3)
        preset = "m4-" + DIFFICULTY[difficulty].lower() + "-v1"
        if seed not in CONTROL and not won:
            # Prefer uncovered combinations without changing control or recorded contracts.
            alternatives = [(difficulty + offset) % 3 for offset in range(3)]
            for option in alternatives:
                alternate = "m4-" + DIFFICULTY[option].lower() + "-v1"
                case = cases[seed, alternate]
                if (option, case["Product"]) not in coverage:
                    preset, difficulty = alternate, option
                    break
        if won:
            replay = won
            source = "recorded-win"
        else:
            case = cases.get((seed, preset))
            if case is None:
                # The ten M5 control seeds include seeds outside the map matrix.
                replay = None
                source = "idle-control"
            else:
                contract = {"RulesVersion": "m4.1", "GeneratorVersion": 4, "Difficulty": difficulty,
                            "Product": case["Product"], "Quantity": case["DeliveryTarget"]}
                wage, advance = deepcopy(baseline["Commands"][:2])
                if wage["Kind"] != 12 or advance["Kind"] != 4 or advance["Industry"]["Action"] != 1:
                    raise ValueError("The first recording must start with the wage policy and contract advance")
                repeat = deepcopy(advance)
                repeat["Sequence"], repeat["TargetTick"] = 3, advance["TargetTick"] + 1
                replay = {"SchemaVersion": 3, "Scenario": "m6-advance-and-repeat", "PresetId": preset,
                          "ConfigHash": case["configHash"], "Seed": seed, "FinalTick": repeat["TargetTick"],
                          "Commands": [wage, advance, repeat], "Hashes": [], "Industry": contract}
                source = "advance-and-repeat"
        if replay:
            if replay["PresetId"] != preset:
                raise ValueError(f"Unexpected replay preset for {seed}")
            coverage.add((difficulty, replay["Industry"]["Product"]))
        checked.append({"seed": seed, "difficulty": DIFFICULTY[difficulty], "controlWin": seed in CONTROL,
                        "playerWin": bool(won), "source": source, "recording": replay})
    if len(checked) != 100 or len(coverage) != 9:
        raise ValueError(f"Plan coverage is incomplete: {len(checked)} seeds, {len(coverage)} combinations")
    document = {"schema": 1, "cases": checked, "productDifficultyCombinations": sorted(coverage)}
    write(output, document)


def run_case(entry, player, output, build):
    seed = entry["seed"]
    directory = output / f"seed-{seed}"
    directory.mkdir(exist_ok=False)
    archive = (directory / "runtime.json").resolve()
    flags = ["-batchmode", "-nographics", "--m5-audit", "--m5-checkpoints",
             f"--m5-seed={seed}", f"--m5-difficulty={entry['difficulty']}"]
    if entry["controlWin"] or entry["playerWin"]:
        flags.append("--m5-verify")
    if entry["recording"]:
        write(archive, entry["recording"])
        flags.append(f"--m5-player-input={archive}")
    with tempfile.TemporaryDirectory(prefix="vl-m6-parity-") as native:
        working = Path(native)
        flags.extend([f"--m5-output={working}", "-logFile", str(working / "player.log")])
        process = subprocess.run([str(player), *flags], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                 creationflags=subprocess.BELOW_NORMAL_PRIORITY_CLASS if os.name == "nt" else 0,
                                 check=False)
        for path in working.glob("*.json"):
            shutil.copy2(path, directory / path.name)
        shutil.copy2(working / "player.log", directory / "player.log")
    result = read(directory / "result.json")
    summary = read(directory / f"seed-{seed}.json")
    log = read(directory / f"commands-{seed}.json")
    outcome = summary["player"]
    accepted = summary["failure"] == "None" and summary["rival"] is not None and bool(summary["checkpoints"])
    accepted &= result["count"] == 1 and result["build"] == build and acceptable_exit(process.returncode, entry, summary)
    if entry["playerWin"]:
        accepted &= outcome["outcome"] == "Won" and outcome["Tick"] == entry["recording"]["FinalTick"]
    if entry["source"] == "advance-and-repeat":
        accepted &= len(log["Player"]["Decisions"]) == 3
    return {"seed": seed, "passed": accepted, "exitCode": process.returncode, "source": entry["source"],
            "rivalWon": summary["won"], "configHash": summary["ConfigHash"]}


def acceptable_exit(exit_code, entry, summary):
    if entry["controlWin"] and (not summary["won"] or summary["rejected"]):
        return False
    # Single-seed M5 commands request a win on any Normal seed. Outside the
    # ten control seeds, a completed loss is itself a parity case for M6.
    return exit_code == 0 or (exit_code == 1 and entry["difficulty"] == "Normal"
                              and not entry["controlWin"] and not summary["won"])


def run(plan_file, player, output, workers):
    manifest = read(player.parent / "BuildManifest.json")
    build = manifest["buildId"]
    document = read(plan_file)
    output.mkdir(parents=True, exist_ok=False)
    shutil.copy2(plan_file, output / "plan.json")
    shutil.copy2(player.parent / "BuildManifest.json", output / "BuildManifest.json")
    results = []
    with ThreadPoolExecutor(max_workers=workers) as pool:
        tasks = {pool.submit(run_case, item, player, output, build): item for item in document["cases"]}
        for future in as_completed(tasks):
            seed = tasks[future]["seed"]
            try:
                row = future.result()
            except (KeyError, ValueError, OSError) as error:
                row = {"seed": seed, "passed": False, "error": str(error)}
            results.append(row)
            passed = sum(row["passed"] for row in results)
            print(f"{len(results)}/{len(tasks)} finished, {passed} passed, seed {seed}", flush=True)
            write(output / "progress.json", {"build": build, "finished": len(results), "passed": passed,
                                            "failures": [row for row in results if not row["passed"]]})
    write(output / "result.json", {"build": build, "passed": len(results) == 100 and all(r["passed"] for r in results),
                                  "cases": sorted(results, key=lambda row: row["seed"])})
    return 0 if len(results) == 100 and all(r["passed"] for r in results) else 1


def compare(first, second, output):
    plans = [path / "plan.json" for path in (first, second)]
    input_bytes = plans[0].read_bytes()
    if plans[1].read_bytes() != input_bytes:
        raise ValueError("The platforms used different plans")
    expected = read(plans[0])["cases"]
    differing = []
    matching = []
    missing = []
    for row in expected:
        seed = row["seed"]
        pair = [root / f"seed-{seed}" for root in (first, second)]
        names = [f"commands-{seed}.json", f"events-{seed}.json", f"seed-{seed}.json"]
        try:
            pairs = [(read(pair[0] / name), read(pair[1] / name)) for name in names]
        except FileNotFoundError:
            missing.append(seed)
            continue
        for (a, b), name in zip(pairs, names):
            if name.startswith("seed-"):
                timing = ("elapsedMilliseconds", "playerMilliseconds", "rivalMilliseconds")
                a, b = ({key: value for key, value in v.items() if key not in timing} for v in (a, b))
            if a != b:
                differing.append({"seed": seed, "file": name})
                break
        else:
            matching.append(seed)
    runs = [read(root / "result.json") if (root / "result.json").exists() else {} for root in (first, second)]
    passed = len(matching) == 100 and all(run.get("passed") for run in runs)
    write(output, {"passed": passed, "matching": len(matching), "expected": len(expected),
                   "missing": missing, "differences": differing, "builds": [r.get("build") for r in runs],
                   "planSha256": hashlib.sha256(input_bytes).hexdigest()})
    return 0 if passed else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    actions = parser.add_subparsers(dest="action", required=True)
    prepare = actions.add_parser("plan")
    prepare.add_argument("map", type=Path)
    prepare.add_argument("output", type=Path)
    prepare.add_argument("winners", nargs="+", type=Path)
    execute = actions.add_parser("run")
    execute.add_argument("plan", type=Path)
    execute.add_argument("player", type=Path)
    execute.add_argument("output", type=Path)
    execute.add_argument("--workers", type=int, default=2)
    check = actions.add_parser("compare")
    check.add_argument("first", type=Path)
    check.add_argument("second", type=Path)
    check.add_argument("output", type=Path)
    args = parser.parse_args()
    if args.action == "plan":
        return plan(args.map, args.winners, args.output)
    if args.action == "run":
        return run(args.plan, args.player.resolve(), args.output.resolve(), args.workers)
    return compare(args.first, args.second, args.output)


if __name__ == "__main__":
    raise SystemExit(main())
