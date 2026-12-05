"""Render measured M0 evidence; absent runs are explicitly left uncollected."""
import json
from pathlib import Path
import struct

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT / "out/M0/evidence"


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig")) if path.exists() else None


def image_size(path):
    if not path.exists():
        return "unavailable"
    data = path.read_bytes()[:24]
    return "%dx%d" % struct.unpack(">II", data[16:24]) if data[:8] == b"\x89PNG\r\n\x1a\n" else "unavailable"


def main():
    lines = ["# M0 measured performance", "", "Updated from actual local files. Machine: Windows 11, Ryzen 7 4800H, AMD integrated Radeon, driver 31.0.12027.9001, 16 GB, balanced power mode. **Unclassified hardware: these measurements do not qualify minimum/recommended or physical 4-GB targets.** Environment: M0_ENVIRONMENTS.json; exact measured player manifests are retained with the evidence.", "", "Nominal setup uses paid commands and m0-endurance-v2, 20 arrived workers/five trucks, inspector open, active route/production and seven road-work batches. Each run restores the same checkpoint, warms for 120 real seconds and samples 600 seconds. Low requests 1280x720/60 cap; Medium 1920x1080/120 cap; VSync/MSAA off, render scale 1. The fourth camera segment follows the first truck, other segments use the recorded pan/zoom trace.", "", "| Profile/run | Frames | Seconds | Mean FPS | 1% low | Max logic+snapshot ms/s | Ticks/s | Backlog s | GPU mean ms |", "| --- | --- | --- | --- | --- | --- | --- | --- | --- |"]
    summary = {}
    for profile in ("low", "medium"):
        folder = EVIDENCE / ("build6-final-nominal-" + profile)
        data = read(folder / "performance.json")
        summary[profile] = data
        if not data:
            lines.append(f"| {profile} | not collected | | | | | | | |")
            continue
        if data["workers"] != 20 or data["trucks"] != 5 or len(data["runs"]) != 3:
            raise ValueError("Incomplete nominal protocol: " + profile)
        for run in data["runs"]:
            gpu = run.get("gpuFrameMilliseconds")
            lines.append("| %s/%s | %d | %.3f | %.3f | %.3f | %.3f | %.5f | %.5f | %s |" % (profile, run["run"], run["frameCount"], run["seconds"], run["averageFps"], run["onePercentLow"], run["maximumLogicCpuMillisecondsPerRealSecond"], run["achievedTicksPerSecond"], run["backlogLogicalSeconds"], "unavailable" if gpu is None else f"{gpu:.3f}"))
        lines += ["", f"{profile}: peak resident={data['peakResidentBytes']} bytes; private working set={data['peakPrivateWorkingSetBytes']}; private commit={data['peakPrivateCommitBytes']}; 100-ms sampler error={data['memorySamplerError']!r}; final screenshot size={image_size(folder/'nominal.png')}. Raw nominal-1/2/3.csv, cpu-samples.csv, memory-samples.csv and environment.json are retained in {folder.relative_to(ROOT).as_posix()}.", ""]
    lines += ["", "Average FPS is frames divided by summed presented-frame durations; 1% low is 1000 divided by the mean of ceil(frameCount*0.01) slowest durations. Logical timing is synchronous elapsed time around Step, scenario bookkeeping and snapshot creation, an upper bound including preemption on the sole logical thread; rendering/UI work is outside that bucket. Complete real-second buckets determine the maximum. No logical worker thread is omitted. FrameTimingManager GPU values are used only when actually returned.", "", "The earlier build4 Low series and aborted Medium are preserved with SUPERSEDED/ABORTED notices: that collector cloned the entire state on every rendered frame. The corrected collector copies only after logical advances, matching ordinary gameplay. Those overloaded numbers are not final qualification. Early historical samples also overlapped auxiliary work; final nominal runs execute sequentially without those jobs.", "", "## Host speeds", ""]
    for speed in (2, 4):
        data = read(EVIDENCE / f"build6-final-speed-x{speed}/performance.json")
        summary[f"speed{speed}"] = data
        if data:
            run = data["runs"][0]
            lines.append(f"x{speed}: {run['achievedTicksPerSecond']:.5f} ticks/s, backlog {run['backlogLogicalSeconds']:.5f} s, max logic/snapshot {run['maximumLogicCpuMillisecondsPerRealSecond']:.3f} ms/s. Preliminary 2-s warmup/10-s sample, not a three-run target-hardware qualification.")
        else:
            lines.append(f"x{speed}: not collected.")
    lines += ["", "## Persistence and responsiveness", "", "| Environment/run | Cycles | Max durable save ms | Max load-to-frame ms | Max map-to-frame ms | Synthetic input p95 ms | Peak resident / private WS bytes |", "| --- | --- | --- | --- | --- | --- | --- |"]
    for name in ("build4-ui-candidate-2", "build4-debian10-offline-3-io", "build7-final-long-strings"):
        data = read(EVIDENCE / name / "input-io-timing.json")
        if data:
            lines.append("| %s | %d | %.3f | %.3f | %.3f | %.3f | %d / %s |" % (name, len(data["io"]), max(r["saveMilliseconds"] for r in data["io"]), max(r["loadToRenderedMilliseconds"] for r in data["io"]), max(data["newMapToRenderedMilliseconds"]), data["inputP95Milliseconds"], data["memoryPeakResident"], data["memoryPeakPrivateWorkingSet"] or "unavailable"))
    lines += ["", "Input samples measure EventSystem pointer dispatch to frame completion; physical input/display latency is excluded. Linux software-renderer observations include an input p95 above 100 ms and save above 5 s, and are not claimed as recommended-profile passes. WSLg constrained that run's 1080p request to 1844x983; Windows captured the exact specified combinations. Linux private WS/commit values of zero mean unavailable, not zero memory use. Linux RSS/high-water and Windows private WS/commit definitions are recorded separately. Dedicated GPU memory is driver-reported in environment inventory; peak shared/whole-system GPU consumption is not measured. Physical 4-GB feasibility remains untested.", "", "## Synthetic forecast", ""]
    for name, file in (("headless", "synthetic-headless.json"), ("rendered", "synthetic.json")):
        data = read(EVIDENCE / ("build7-final-synthetic-" + name) / file)
        summary["synthetic_" + name] = data
        lines += [name + ":", "", "```json", json.dumps(data, ensure_ascii=False, indent=2) if data else '"not collected"', "```", ""]
    lines += ["The forecast has 65536 actual cells, 300 individual workers, 700 mood/housing aggregates, 60 road agents, ten rail path/occupancy proxies and 30 facility records using shared M0 lot/WIP transactions every ten ticks. The rendered phase submits 150 animated worker figures, 70 vehicle proxies and 30 facilities over the whole 256-square mesh. Rail/resident motion and large forecast buffers are labelled simplifications; trains, city and bots are not claimed. Headless must report Null graphics; a rendered logic prepass is not substituted for that separate process. No synthetic result certifies full 1.0."]
    (ROOT / "docs/reports/M0_PERFORMANCE.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    (EVIDENCE / "build6-performance-summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
