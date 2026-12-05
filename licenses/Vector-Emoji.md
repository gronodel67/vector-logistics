# Vector Emoji

Монохромный шрифт для отображения эмодзи в TextMesh Pro. Используется как запасной шрифт для Inter. Исходные строки остаются в Unicode.

- Основа — Noto Emoji, © 2013 Google LLC. Лицензия SIL Open Font License 1.1, текст в [NotoEmoji-OFL.txt](NotoEmoji-OFL.txt). Исходник взят 04.12.2026 из [Google Fonts](https://github.com/google/fonts/tree/2779d0d2643bb91e2cf370f53b7e6a90db3170c9/ofl/notoemoji).
- Изменения — фиксированное начертание 400, переименование семейства и кодовые точки для последовательностей, которые существующий TextMesh Pro не собирает сам.
- Воспроизведение — `python scripts/prepare-emoji-font.py <NotoEmoji[wght].ttf> Assets/VectorLogistics/Resources` с FontTools 4.69.1.
- SHA-256 `VectorEmoji.ttf` — `8c25d63c26710449294216321244032dc27367af7674d9c67e86112541324740`.
- SHA-256 `VectorEmojiSequences.json` — `71f628f4170a4aa7c735414b1c4dd1cb8a5d03b3123a94e21f4594031aac1be3`.
