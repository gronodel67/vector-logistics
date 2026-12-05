"""Inventory all catalogue strings, including dynamic families; no pass inferred from missing EN."""
import csv
import hashlib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "docs/visual-pass/stage3"
OUT.mkdir(parents=True, exist_ok=True)
CAT = ROOT / "Assets/VectorLogistics/Content/Localization"
ru = json.loads((CAT / "ru.json").read_text(encoding="utf-8-sig"))
en = json.loads((CAT / "en.json").read_text(encoding="utf-8-sig")) if (CAT / "en.json").exists() else {}
sources = {p: p.read_text(encoding="utf-8-sig") for p in (ROOT / "Assets/VectorLogistics/Runtime").rglob("*.cs")}
rows = []
for key, value in sorted(ru.items()):
    uses = []
    for path, source in sources.items():
        for number, line in enumerate(source.splitlines(), 1):
            if f'"{key}"' in line or any(key.startswith(prefix) and f'"{prefix}"+' in line for prefix in ("reason.", "resource.", "building.", "stage.", "vehicle.", "vehicleStatus.", "task.", "origin.", "ledgerKind.", "orderKind.", "orderStatus.", "nav.", "outcome.", "audio.cue.")):
                uses.append(f"{path.relative_to(ROOT).as_posix()}:{number}")
    family = key.split(".")[0]
    proposal = {
        "nav": "Единая иконка; подпись ≤2 слов при наведении",
        "hud": "Иконки показателей; крупные числа; сталь с прогрессом",
        "reason": "Иконка причины + ≤10 слов; подробность по ?",
        "building": "Силуэт здания + короткое название",
        "resource": "Иконка ресурса + число; форма различима без цвета",
        "route": "Цепочка остановок; краткие операции; описание по ?",
        "controls": "Компактные клавиши, контекстная подсказка ≤12 слов",
        "inspector": "Строки значений/иконки причин вместо общего абзаца",
        "build": "Карточка силуэта, цена и ресурсы; инструкция по ?",
        "settings": "Короткая подпись параметра, понятное выбранное значение",
    }.get(family, "Сохранить смысл; сократить после проверки контекста")
    words = len(re.findall(r"[\wА-Яа-яЁё]+", re.sub(r"\{[^}]*\}", "0", value)))
    rows.append(dict(key=key, ru=value, ru_chars=len(value), ru_words=words, en=en.get(key, "MISSING"), en_chars=len(en[key]) if key in en else "", uses="; ".join(uses) or "Нет прямой ссылки; проверить динамическое семейство/контент", proposal=proposal))
with (OUT / "text-inventory.csv").open("w", encoding="utf-8-sig", newline="") as stream:
    writer = csv.DictWriter(stream, fieldnames=rows[0].keys()); writer.writeheader(); writer.writerows(rows)
(OUT / "text-inventory.json").write_text(json.dumps(dict(ru_keys=len(ru), en_keys=len(en), missing_en=sorted(set(ru)-set(en)), strings=rows), ensure_ascii=False, indent=2), encoding="utf-8")
baseline = ROOT / "docs/visual-pass/baseline/source-hashes.json"
if not baseline.exists():
    paths = sorted((ROOT / "Assets/VectorLogistics/Core").rglob("*.cs")) + sorted((ROOT / "Assets/VectorLogistics/Infrastructure").rglob("*.cs"))
    baseline.write_text(json.dumps({p.relative_to(ROOT).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest() for p in paths}, indent=2), encoding="utf-8")
else:
    expected = json.loads(baseline.read_text(encoding="utf-8"))
    changed = [p for p, sha in expected.items() if hashlib.sha256((ROOT/p).read_bytes()).hexdigest() != sha]
    allowed = {
        "Assets/VectorLogistics/Core/World/WorldGenerator.cs": "Approved terrain generator version 2; retained legacy RNG consumption and protected M0 corridor",
        "Assets/VectorLogistics/Core/Model/GameConfig.cs": "Generator metadata 1 -> 2 only",
        "Assets/VectorLogistics/Core/Model/GameState.cs": "Generator metadata 1 -> 2 only",
        "Assets/VectorLogistics/Core/Diagnostics/InvariantChecker.cs": "Validate current generator metadata and its 1100 dm terrain bound",
        "Assets/VectorLogistics/Infrastructure/Persistence/SnapshotDto.cs": "Save format schema 2 for changed terrain",
        "Assets/VectorLogistics/Infrastructure/Persistence/SaveValidator.cs": "Save format 2; reject old terrain saves explicitly",
    }
    unexpected = sorted(set(changed) - set(allowed))
    report = {"unchanged": len(expected)-len(changed), "changed": [{"path": p, "before": expected[p], "after": hashlib.sha256((ROOT/p).read_bytes()).hexdigest(), "reason": allowed.get(p, "UNAUTHORIZED")} for p in changed], "unexpected": unexpected}
    (OUT / "simulation-source-diff.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    if unexpected:
        raise SystemExit(f"Unexpected simulation/infrastructure edits: {unexpected}")
print(f"Inventoried {len(rows)} RU strings; {len(en)} EN strings; frozen-source exceptions recorded.")
