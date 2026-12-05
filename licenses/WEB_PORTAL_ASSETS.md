# Материалы веб-портала

| Файл | Происхождение и условия |
|---|---|
| `harbor.webp`, `harbor-mobile.webp` | Игровая диорама Leocallidus Games из Windows Player `m6.20261202.main-menu.3`. Кадр 2.12.2026 обрезан для удаления интерфейса и скорректирован по яркости. Исходные модели игры остаются в проекте. [Кадр](../../out/M6/evidence/main-menu-20261202T114830160Z/final-players/evidence/windows-visual-1/0003-ru-1920x1080-home-s100.png) |
| `server/resources/mail/harbor.jpg` | JPEG-версия `harbor-mobile.webp` для вложения в письма. Тот же игровой кадр Leocallidus Games, экспортирован 4.12.2026. |
| `train.webp`, `station.webp`, `bridge.webp`, `load.webp` | Собственные кадры Leocallidus Games из Windows Player `m1.20261105.1-network`, 5.11.2026. Сохранены в WebP. Последний кадр служит фоном условной схемы. [Источник и сборка](../reports/M1-20261105/README.md) |
| `logo.svg`, пиктограммы в Blade | Двухцветный знак переведён в SVG по координатам `IconLibrary.Logo`. Контурные пиктограммы портала используют язык собственных игровых значков. [IconLibrary](../../Assets/VectorLogistics/Runtime/UI/IconLibrary.cs) · [UiTheme](../../Assets/VectorLogistics/Runtime/UI/UiTheme.cs) |
| `inter.woff2` | Inter Project Authors, SIL OFL 1.1. Латиница, кириллица и пунктуация из проектного `Inter-Regular.ttf`, сохранённые в WOFF2. Лицензия входит в поставку. [Проект шрифта](https://github.com/rsms/inter) · [Лицензия](Inter-OFL.txt) |
| `os-windows.svg`, `os-linux.svg`, `os-android.svg` | Fonticons, Inc., Font Awesome Free 6.7.2 Brands, CC BY 4.0, получены 3.12.2026. Исходные SVG сохранены без изменений и используются для обозначения платформ. [SVG](https://github.com/FortAwesome/Font-Awesome/tree/6.7.2/svgs/brands) · [Лицензия](https://fontawesome.com/license/free) |
| `os-macos.svg`, `os-ios.svg` | Simple Icons Contributors, Simple Icons 13.21.0, CC0 1.0, получены 3.12.2026. Исходные SVG используются как обозначения платформ Apple. [SVG](https://github.com/simple-icons/simple-icons/tree/13.21.0/icons) · [Лицензия проекта](https://github.com/simple-icons/simple-icons/blob/13.21.0/LICENSE.md) |
| Концепты 01–06 | Референсы сетки и движения опубликованы в документации. Веб-архив содержит кадры Player и векторные значки проекта. [Референсы и происхождение](../art/concepts/web-portal-20261202/prompts.json) |
| Четыре концепта форума | Созданы 4.12.2026 встроенным ImageGen по заданию проекта, без сторонних визуальных материалов. Используются как референсы в документации. [Концепты и промпты](../art/concepts/forum-20261204/prompts.json) |

Chart.js 4.6.2 и Milkdown Crepe 7.23.1 поставляются по MIT. Версии и зависимости зафиксированы в [lockfile](../../server/package-lock.json). Скрипт редактора запрашивает Crepe при выборе визуального режима. Главная использует CSS, SVG, Web Animations API и `requestAnimationFrame`.
