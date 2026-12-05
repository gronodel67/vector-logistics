"""Проверить полный протокол M2 и бюджеты по всем исходным кадрам CSV."""
import argparse
import csv
import hashlib
import json
import math
import statistics
from pathlib import Path


def inspect(path):
    report = json.loads(path.read_text(encoding='utf-8-sig'))
    expected = (1920, 1080) if report['quality'] == 'Medium' else (1280, 720)
    target_fps, target_low = (60, 48) if report['quality'] == 'Medium' else (30, 24)
    initial_hashes = {run.get("initialHash") for run in report["runs"]}
    start_ticks = {run.get("startTick") for run in report["runs"]}
    same_checkpoint = (len(initial_hashes) == 1 and len(start_ticks) == 1
                       and all(isinstance(h, str) and len(h) == 64 for h in initial_hashes)
                       and None not in start_ticks)
    results = []
    for run in report['runs']:
        source = path.parent / f"frames-{run['run']}.csv"
        with source.open(encoding='utf-8-sig', newline='') as stream:
            rows = list(csv.DictReader(stream))
        if not rows:
            raise ValueError(f'Empty CSV: {source}')
        measured = [row for row in rows if row['warmup'].lower() == 'false']
        if not measured:
            raise ValueError(f'No measured frames: {source}')
        times = [float(row['milliseconds']) for row in measured]
        if any(not math.isfinite(value) or value <= 0 for value in times):
            raise ValueError(f'Invalid frame duration: {source}')
        descending = sorted(times, reverse=True)
        mean = statistics.mean(times)
        low = 1000 / statistics.mean(descending[:max(1, math.ceil(len(times) * .01))])
        dimensions = sorted({(int(row['width']), int(row['height'])) for row in rows})
        scales = sorted({float(row['render_scale']) for row in rows})
        buckets = {second: 0.0 for second in range(120, int(run['seconds']))}
        for row in measured:
            second = int(float(row['seconds']))
            if second in buckets:
                buckets[second] += float(row['logic_cpu_ms'])
        cpu_mean = statistics.mean(buckets.values()) if buckets else None
        cpu_peak = max(buckets.values()) if buckets else None
        windows = 'Windows' in report['os']
        field = 'private_working_set' if windows else 'rss'
        peak = max(int(row[field]) for row in rows)
        peak = max(peak, report.get('PeakPrivateWorkingSet' if windows else 'PeakResident', 0))
        frame_starts = [float(row['frame_start_seconds']) for row in rows] if 'frame_start_seconds' in rows[0] else []
        clock_consistent = (len(frame_starts) == len(rows) and len(rows) > 2
                            and abs(sum(float(row['milliseconds']) for row in rows[1:]) / 1000
                                    - (frame_starts[-1] - frame_starts[0])) <= .05
                            and all(b > a for a, b in zip(frame_starts, frame_starts[1:])))
        protocol = (clock_consistent and same_checkpoint and not report.get('quick', False) and not report.get('soak', False)
                    and run['warmup'] >= 120 and run['seconds'] >= 720
                    and len(times) >= 100 and dimensions == [expected]
                    and len(scales) == 1 and 0 < scales[0] <= 1
                    and float(measured[0]['seconds']) >= 120
                    and float(measured[-1]['seconds']) - float(measured[0]['seconds']) >= 599)
        budgets = dict(meanFps=1000 / mean >= target_fps, onePercentLow=low >= target_low,
                       logicMean=cpu_mean is not None and cpu_mean <= 300,
                       logicEverySecond=cpu_peak is not None and cpu_peak <= 300,
                       memory=0 < peak <= 2 * 1024**3 and not report.get('memoryError'))
        results.append(dict(run=run['run'],csv=source.as_posix(),
                            sha256=hashlib.sha256(source.read_bytes()).hexdigest(),
                            rows=len(rows), measuredFrames=len(times), dimensions=dimensions,
                            renderScales=scales, meanMs=mean,meanFps=1000 / mean,
                            p99Ms=sorted(times)[math.ceil(len(times) * .99) - 1],onePercentLow=low,
                            logicMsPerSecondMean=cpu_mean,logicMsPerSecondMaximum=cpu_peak,
                            memoryPeakBytes=peak,clockConsistent=clock_consistent,protocolValid=protocol,budgets=budgets,
                            passed=protocol and all(budgets.values())))
    return dict(passed=len(results) == 3 and all(run['passed'] for run in results),
                scope='Бюджеты доступной машины; CPU проверяется также в каждой измеренной секунде. Это не квалификация минимального/рекомендуемого оборудования.',
                source=path.as_posix(),sha256=hashlib.sha256(path.read_bytes()).hexdigest(),
                qualifiedTargetHardware=report.get('qualifiedTargetHardware', False),
                sameCheckpoint=same_checkpoint,initialHashes=sorted(h for h in initial_hashes if h),
                startTicks=sorted(t for t in start_ticks if t is not None),
                quality=report['quality'],cpu=report['cpu'],gpu=report['gpu'],os=report['os'],
                graphics=report['graphics'],vsync=report['vsync'],cap=report['cap'],runs=results)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report', type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    result = inspect(args.report)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')
    print(f"M2 performance budget passed: {result['passed']}; runs: {len(result['runs'])}")
    raise SystemExit(0 if result['passed'] else 1)


if __name__ == '__main__':
    main()
