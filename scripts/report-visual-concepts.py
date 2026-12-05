"""Lay out original ImageGen concepts without repainting or cropping their contents."""
import hashlib
import html
import json
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "docs/art/concepts"
rows = json.loads((OUT / "prompts.json").read_text(encoding="utf-8-sig"))
sources = {r["id"]: r for r in json.loads((OUT / "generation-sources.json").read_text(encoding="utf-8-sig"))}
font_path = str(ROOT / "Assets/VectorLogistics/UI/Fonts/Inter-Regular.ttf")
title_font = ImageFont.truetype(font_path, 38)
caption_font = ImageFont.truetype(font_path, 26)
small_font = ImageFont.truetype(font_path, 21)
descriptions = ["Холодный камень · коралл · хвойный лес", "Светлый бетон · кобальт · шалфей", "Тёмный базальт · хвоя · лайм", "Показатели · прогресс стали · 9 действий", "Название и подписи — отдельный живой текст", "Карточки стройки · цепочка остановок", "Ресурсы · здания · действия · статусы", "Силуэты · масштаб · три стадии стройки", "Кнопки · скролл · тултип · прогресс"]
board = Image.new("RGB", (2496, 1774), "#14212b")
draw = ImageDraw.Draw(board)
draw.text((24, 18), "ВЕКТОР ЛОГИСТИКИ · КОНЦЕПТЫ VISUAL-PASS", font=title_font, fill="#e6e9e5")
draw.text((24, 68), "02.11.2026 · A / B / C — выбор мира · 04–09 — предварительный A · ориентиры, не игровые ассеты", font=small_font, fill="#a8bdc5")
provenance = []
cards = []
for i, row in enumerate(rows):
    path = OUT / (row["id"] + ".png")
    picture = Image.open(path).convert("RGB")
    if picture.getextrema() == ((0, 0), (0, 0), (0, 0)):
        raise SystemExit(f"Blank concept: {path}")
    original_size = picture.size
    picture.thumbnail((800, 450))
    x, y = 24 + (i % 3)*824, 116 + (i//3)*538
    board.paste(picture, (x, y))
    draw.text((x, y+458), f"{i+1:02d}  {row['title']}", font=caption_font, fill="#e6e9e5")
    draw.text((x, y+493), descriptions[i], font=small_font, fill="#a8bdc5")
    source = sources[row["id"]]
    record = dict(id=row["id"], title=row["title"], date="2026-11-02", tool="built-in image_gen.imagegen", status="for owner review; not approved or imported into game", original_file=source["source"], workspace_file=path.relative_to(ROOT).as_posix(), sha256=hashlib.sha256(path.read_bytes()).hexdigest(), pixels=original_size, initial_prompt=row["id"]+".prompt.txt", references=[])
    if "revisionPrompt" in source:
        record.update(revision_prompt=source["revisionPrompt"], references=[row["id"]+"-rejected-port.png"], rejected_original_file=source["rejectedSource"], reason="Removed non-M0 shipping/port content; UI kit also reduced construction to three stages")
    provenance.append(record)
    cards.append(f'<figure><a href="{row["id"]}.png"><img loading="lazy" src="{row["id"]}.png" alt="{html.escape(row["title"])}"></a><figcaption><strong>{i+1:02d} · {html.escape(row["title"])}</strong><p>{descriptions[i]}</p><a href="{row["id"]}.prompt.txt">Использованный промпт</a></figcaption></figure>')
draw.text((24, 1737), "Рекомендация: A, с упрощением геометрии · Подробности: recommendation.md · Реализация стиля ждёт решения владельца", font=small_font, fill="#e6e9e5")
board.save(OUT / "contact-sheet.png")
(OUT / "provenance.json").write_text(json.dumps(dict(date="2026-11-02", workflow="nine individual built-in ImageGen generations; three targeted ImageGen corrections; lossless originals copied to project; contact sheet only resizes and places full frames", concepts=provenance), ensure_ascii=False, indent=2), encoding="utf-8")
document = '''<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Вектор Логистики — концепты</title><style>
@font-face{font-family:Inter;src:url('../../../Assets/VectorLogistics/UI/Fonts/Inter-Regular.ttf')}*{box-sizing:border-box}body{margin:0;background:#14212b;color:#e6e9e5;font:16px/1.55 Inter,system-ui,sans-serif}main{max-width:1600px;margin:auto;padding:32px}h1{font-size:36px;line-height:1.15;margin-bottom:8px}h2{font-size:25px;margin-top:40px}p{max-width:1000px}a{color:#64c6cd}header p,figcaption p{color:#a8bdc5}.grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:20px}figure{margin:0;background:#202c36;border:1px solid #3e5661;border-radius:8px;overflow:hidden}img{display:block;width:100%;height:auto}figcaption{padding:16px}figcaption p{font-size:14px;margin:5px 0}.menu-review{position:relative;max-width:1400px;margin:24px 0}.menu-review .name{position:absolute;left:3.4%;top:25.6%;font-size:clamp(12px,2.4vw,38px);font-weight:600;line-height:1.03;letter-spacing:-.03em;color:#e6e9e5}.menu-review .item{position:absolute;left:11.5%;font-size:clamp(8px,1.35vw,20px);line-height:1;transform:translateY(-50%)}.specimens{display:flex;gap:24px;flex-wrap:wrap;background:#202c36;padding:24px;border-radius:8px}.specimens>div{flex:1;min-width:250px}.muted{color:#a8bdc5}.warn{border-left:4px solid #ee785c;padding:12px 18px;background:#202c36}table{border-collapse:collapse}td,th{text-align:left;padding:10px 20px 10px 0;border-bottom:1px solid #3e5661}@media(max-width:1000px){.grid{grid-template-columns:repeat(2,minmax(0,1fr))}}@media(max-width:650px){main{padding:16px}.grid{grid-template-columns:1fr}h1{font-size:28px}}@media print{body{background:white;color:#202c36}.grid{grid-template-columns:repeat(2,minmax(0,1fr))}figure{break-inside:avoid}header a{display:none}}
</style><main><header><h1>Вектор Логистики</h1><p>Современная индустрия · visual-pass · 02.11.2026. Три варианта мира; прикладные листы выполнены в предварительном A. Выбор ещё не утверждён.</p><p><a href="contact-sheet.png">Контактный лист PNG</a> · <a href="recommendation.md">Рекомендация и объём</a> · <a href="prompts.json">Все промпты</a> · <a href="provenance.json">Происхождение и SHA-256</a> · <a href="../../visual-pass/stage-1-report.md">Доказательства этапа 1</a></p></header><section class="grid">''' + "".join(cards) + '''</section><h2>Меню: название отдельным текстом</h2><p>Это обзор концепта, не игровое окно и не интерактивные игровые кнопки. Название и подписи не запечены в PNG. Знак для обсуждения отдельно: <a href="05-logo.svg">редактируемый SVG</a>.</p><div class="menu-review"><img src="05-menu.png" alt="Концепт главного меню"><span class="name">Вектор<br>Логистики</span><span class="item" style="top:44.1%">Новый контракт</span><span class="item" style="top:55.3%">Загрузить</span><span class="item" style="top:66.3%">Настройки</span><span class="item" style="top:77.4%">Выйти</span></div><h2>Типографика — Inter, RU / EN</h2><p>Живой образец свободного существующего шрифта. Это не проверка отсутствующей EN-локализации M0.</p><div class="specimens"><div><div style="font-size:32px">Вектор Логистики</div><div style="font-size:24px">Склад · Warehouse</div><div style="font-size:18px">Руда → Сталь · Ore → Steel</div><div class="muted" style="font-size:14px">Работает · Working · 24 / 40 · +12 500</div></div><div><div style="font-size:32px">Vector Logistics</div><div style="font-size:24px">Маршрут · Route</div><div style="font-size:18px">Загрузить сталь · Load steel</div><div class="muted" style="font-size:14px">Нет материалов · No materials</div></div></div><h2>До выбора владельца</h2><p class="warn">Этап 3 не начат. В игровом EXE остаются прежние модели, палитра и панели. Изменены только синхронизация кадров, параметры экрана, диагностика и сглаживание камеры. Реальные полигоны, 24px-пиктограммы, анимации, прокрутка и новая карта ещё не выполнены и не приняты.</p><p><a href="recommendation.md">Четыре вопроса для выбора и границы воспроизведения →</a></p></main></html>'''
(OUT / "index.html").write_text(document, encoding="utf-8")
print(f"Created contact-sheet.png, index.html, provenance.json for {len(provenance)} verified original images")
