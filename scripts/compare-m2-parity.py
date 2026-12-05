"""Сравнить полный набор суточных/финальных хешей M2 в двух или более Player."""
import argparse
import hashlib
import json
import re
from pathlib import Path


def read(path):
    data = json.loads(path.read_text(encoding='utf-8-sig'))
    if data.get('passed') is not True or data.get('completed') != 10 or len(data['runs']) != 10:
        raise ValueError(f'Неполный прогон: {path}')
    runs = {}
    for run in data['runs']:
        for field in ('configHash', 'commandsHash', 'finalHash'):
            if not re.fullmatch('[0-9a-f]{64}', run.get(field, '')):
                raise ValueError(f'Missing or invalid {field}: {path}')
        commands = (path.parent / run.get('commands', '')).resolve()
        if commands.parent != path.parent.resolve() or not commands.is_file():
            raise ValueError(f'Missing command recording: {path}')
        if hashlib.sha256(commands.read_bytes()).hexdigest() != run['commandsHash']:
            raise ValueError(f'Command recording checksum mismatch: {commands}')
        if run['seed'] in runs or len(run['hashes']) != 30:
            raise ValueError(f'Повтор seed или неполные сутки: {path}')
        if [row['tick'] for row in run['hashes']] != list(range(600, 18001, 600)):
            raise ValueError(f'Неверный горизонт: {path}')
        if run['restored'] != [777, 2777, 6777, 10333, 12333]:
            raise ValueError(f'Неполные восстановления: {path}')
        if run['finalHash'] != run['hashes'][-1]['hash']:
            raise ValueError(f'Финал расходится с последними сутками: {path}')
        runs[run['seed']] = run
    return data, runs


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('reports', nargs='+', type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    if len(args.reports) < 2:
        parser.error('Нужно не менее двух отчётов')
    baseline = None
    sources, mismatches = [], []
    comparisons = 0
    for path in args.reports:
        data, runs = read(path)
        if baseline is None:
            baseline = runs
        else:
            if runs.keys() != baseline.keys():
                raise ValueError(f'Разные seed: {path}')
            for seed, run in runs.items():
                expected = baseline[seed]
                if run.get('configHash') != expected.get('configHash'):
                    raise ValueError(f'Разные конфиги: {path}, seed {seed}')
                if run['commandsHash'] != expected['commandsHash']:
                    raise ValueError(f'Command recordings differ: {path}, seed {seed}')
                for a, b in zip(expected['hashes'], run['hashes']):
                    comparisons += 1
                    if a['hash'] != b['hash']:
                        mismatches.append(dict(path=str(path), seed=seed, tick=b['tick']))
                if run['finalHash'] != expected['finalHash']:
                    mismatches.append(dict(path=str(path), seed=seed, tick='final'))
        sources.append(dict(path=path.as_posix(), sha256=hashlib.sha256(path.read_bytes()).hexdigest(),
                            variant=data['variant'], os=data['os'], graphics=data['graphics']))
    result = dict(passed=not mismatches, seeds=sorted(baseline), days=30,
                  dailyComparisons=comparisons, finalComparisons=10*(len(sources)-1),
                  sources=sources, mismatches=mismatches)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')
    print(f"Сравнено {comparisons} суточных хешей; расхождений: {len(mismatches)}")
    raise SystemExit(0 if result['passed'] else 1)


if __name__ == '__main__':
    main()
