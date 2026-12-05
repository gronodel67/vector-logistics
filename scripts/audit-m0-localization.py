"""Audit literal text at UI output boundaries, preserving an inspectable inventory."""
import json
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
runtime = root / "Assets/VectorLogistics/Runtime"
catalog = json.loads((root / "Assets/VectorLogistics/Content/Localization/ru.json").read_text(encoding="utf-8-sig"))
findings = []
inventory = []
for path in sorted(runtime.rglob("*.cs")):
    for number, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        literals = re.findall(r'"((?:\\.|[^"\\])*)"', line)
        if re.search(r"[А-Яа-яЁё]", " ".join(literals)):
            findings.append({"file": path.relative_to(root).as_posix(), "line": number, "reason": "hardcoded Cyrillic outside catalogue"})
        for match in re.finditer(r'ui\.(Label|Button|Input)\([^,]+,\s*"([^"\\]*)"', line):
            text = match.group(2)
            record = {"file": path.relative_to(root).as_posix(), "line": number, "sink": match.group(1), "text": text}
            inventory.append(record)
            if match.group(1) == "Input" and text == "quick" and path.name == "SaveLoadPresenter.cs":
                record["classification"] = "editable stable save-slot identifier, not displayed prose"
                continue
            if text and not re.fullmatch(r"[0-9% .,:–+−-]+", text):
                findings.append({**record, "reason": "literal prose at UI output boundary"})
        for match in re.finditer(r'L\.Text\("([^"\\]+)"\)', line):
            if match.group(1) not in catalog:
                findings.append({"file": path.relative_to(root).as_posix(), "line": number, "reason": "missing static key", "key": match.group(1)})
output = root / "out/M0/evidence/content/literal-string-audit.json"
output.parent.mkdir(parents=True, exist_ok=True)
output.write_text(json.dumps({"passed": not findings, "catalogueKeys": len(catalog), "scope": "Runtime Cyrillic string literals; direct UI label/button/input literal prose; no-argument static keys. Dynamic key families and glyphs separately validated by ContentBuilder/font builder. Diagnostic exceptions, internal object names and numeric formats are not user prose.", "literalOutputInventory": inventory, "findings": findings}, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Literal audit: {len(findings)} findings; {len(inventory)} direct literal output sites; {len(catalog)} catalogue keys")
raise SystemExit(bool(findings))
