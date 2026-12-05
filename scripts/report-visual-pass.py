"""Build evidence galleries and compare observed data without inventing absent coverage."""
import json
import math
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
DOC = ROOT / "docs/visual-pass"
font = ImageFont.truetype(str(ROOT / "Assets/VectorLogistics/UI/Fonts/Inter-Regular.ttf"), 13)
for folder in (DOC / "baseline/extended", DOC / "after/ui"):
    if not folder.exists():
        continue
    for width in (1280, 1920, 800):
        files = sorted(folder.glob(f"{width}x*-ru-*.png"))
        if not files:
            files = sorted(folder.glob(f"*-actual-{width}x*-ru-*.png"))
        files = [p for p in files if "actual-" not in p.name or p.name.startswith(f"{width}x")]
        if not files:
            continue
        canvas = Image.new("RGB", (1920, math.ceil(len(files)/6)*204), "#202631")
        draw = ImageDraw.Draw(canvas)
        for i, path in enumerate(files):
            picture = Image.open(path).convert("RGB")
            if picture.getextrema() == ((0, 0), (0, 0), (0, 0)):
                raise SystemExit(f"Black evidence frame: {path}")
            picture.thumbnail((316, 178))
            x, y = (i % 6)*320, (i//6)*204
            canvas.paste(picture, (x, y))
            draw.text((x+4, y+180), path.stem.split("-ru-")[-1], font=font, fill="white")
        canvas.save(folder / f"gallery-{width}.jpg", quality=90)
        print(f"Gallery: {folder.relative_to(ROOT)}/gallery-{width}.jpg ({len(files)} frames)")

before = DOC / "baseline/pan/pan-summary.json"
after = DOC / "after/pan/pan-summary.json"
matched = DOC / "after/pan-vsync-off/pan-summary.json"
if all(p.exists() for p in (before, after, matched)):
    a, b, c = (json.loads(p.read_text(encoding="utf-8")) for p in (before, after, matched))
    result = dict(before=a, synchronized=b, matched_vsync_off=c,
                  matched_average_frame_delta_percent=(c["averageFrameMs"]/a["averageFrameMs"]-1)*100,
                  synchronized_p99_pass=b["p99Ms"]<=25,
                  matched_regression_pass=c["averageFrameMs"]<=a["averageFrameMs"]*1.15,
                  caveat="Laptop automatic camera path; presentation intervals include pacing. VSync-on and off differ in intentional presentation frequency. Not minimum hardware certification or physical tearing observation.")
    (DOC / "frame-comparison.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(f"Matched frame delta: {result['matched_average_frame_delta_percent']:.2f}%; synchronized p99: {b['p99Ms']:.2f}ms")
