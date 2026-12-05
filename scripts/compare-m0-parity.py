"""Compare measured standalone daily hashes. Never creates a successful placeholder."""
import argparse
import json
from pathlib import Path

p = argparse.ArgumentParser()
p.add_argument('windows', type=Path)
p.add_argument('linux', type=Path)
p.add_argument('--output', type=Path, required=True)
a = p.parse_args()
w, l = (json.loads(path.read_text(encoding='utf-8-sig')) for path in (a.windows, a.linux))
def rows(report):
    return {(r['seed'], v['variant'], h['Tick']): h['Hash'] for r in report['runs'] for v in r['variants'] for h in v['hashes']}
wr, lr = rows(w), rows(l)
differences = [{'seed': k[0], 'variant': k[1], 'tick': k[2], 'windows': wr.get(k), 'linux': lr.get(k)} for k in sorted(wr.keys() | lr.keys()) if wr.get(k) != lr.get(k)]
passed = w['passed'] and l['passed'] and len(wr) == len(lr) == 600 and not differences
a.output.parent.mkdir(parents=True, exist_ok=True)
a.output.write_text(json.dumps({'passed': passed, 'windows': str(a.windows), 'linux': str(a.linux), 'dailyComparisons': len(wr), 'differences': differences}, indent=2), encoding='utf-8')
print(f"{'PASS' if passed else 'FAIL'}: {len(wr)} daily hashes, {len(differences)} mismatches")
raise SystemExit(0 if passed else 1)
