# Запуск M3

Откройте Unity **2022.3.62f3 (96770f904ca7)** или запустите Player из `out/M3/windows/player` и `out/M3/linux/player`. В Windows используется DX11, в Linux OpenGL Core. Новая партия создаётся в меню «Новый контракт». Локальные сохранения из меню продолжаются в записанном семействе правил.

[Игровой цикл](M3_GAMEPLAY.md) · Техническое задание · Проверки полной сети

## Команды

Перед запуском из корня задайте `UNITY_EDITOR` полным путём к закреплённому редактору. Команда сборки готовит Player в staging и устанавливает его после успеха. Закройте запущенный Player в целевом каталоге перед повторной сборкой.

```powershell
./scripts/m3.ps1 -Action Validate
./scripts/m3.ps1 -Action Test -Suite EditMode
./scripts/m3.ps1 -Action Test -Suite PlayMode
./scripts/m3.ps1 -Action Build -Target Windows
./scripts/m3.ps1 -Action Build -Target Linux
./scripts/m3.ps1 -Action Map -Target Windows
./scripts/m3.ps1 -Action Replay -Difficulty Normal -Seed 20261101 -Fast -Checkpoints
./scripts/m3.ps1 -Action Replay -Difficulty Easy -Seed 6 -Mixed -Fast
./scripts/m3.ps1 -Action Playback -Target Linux -Preset m3-normal-v1 -Recording <путь-к-commands.json> -Fast -Checkpoints -ClockVariant
./scripts/m3.ps1 -Action SaveAudit -CompatibilityDirectory <каталог-фикстур>
./scripts/m3.ps1 -Action Visual
./scripts/m3.ps1 -Action Clearance -DrainSeconds 600
./scripts/m3.ps1 -Action Clearance -Mixed -DrainSeconds 600
./scripts/m3.ps1 -Action Clearance -FullNetwork
./scripts/m3.ps1 -Action Load -Target Windows
./scripts/m3.ps1 -Action Load -Target Linux
./scripts/m3.ps1 -Action Benchmark -FullNetwork -Quick
./scripts/m3.ps1 -Action Benchmark -FullNetwork -Medium
./scripts/m3.ps1 -Action Benchmark -FullNetwork -Speed 4 -Quick
./scripts/m3.ps1 -Action Soak
./scripts/m3.ps1 -Action Benchmark -Quick
./scripts/m3.ps1 -Action Benchmark -Medium
./scripts/m3.ps1 -Action Package
```

```bash
bash scripts/m3.sh validate Linux
bash scripts/m3.sh build Linux
bash scripts/m3.sh map Linux
bash scripts/m3.sh replay Linux difficulty=Normal seed=20261101 fast checkpoints
bash scripts/m3.sh replay Linux difficulty=Easy seed=6 mixed fast
bash scripts/m3.sh playback Linux preset=m3-normal-v1 recording=<путь-к-commands.json> fast checkpoints variant
bash scripts/m3.sh io Linux
bash scripts/m3.sh load Linux
bash scripts/m3.sh clearance Linux mixed drain=600
bash scripts/m3.sh benchmark Linux full-network medium
bash scripts/m3.sh soak Linux
```

При запуске Linux Player через PowerShell используется текущий дистрибутив WSL. Bash запускает Player и редактор в своей среде. Команда `Map` пишет 300 записей с назначениями, запасами, путями и стартовым бюджетом. `Replay` сохраняет штатные команды, хеши, передачи, производство и рынок. `Playback` сверяет хеши исходного повтора. С `-ClockVariant` он переключает ×1/×2/×4 и проверяет паузу. Ключ `-Checkpoints` восстанавливает партию в контрольных точках и прерывает прогон при расхождении хеша.

PowerShell сохраняет сырые результаты в уникальном каталоге `out/M3/evidence`. `Visual` создаёт кадры RU/EN в RenderTexture и отчёт по тексту и геометрии. `Clearance` использует детектор M2 в компактной промышленной сети. `Benchmark` измеряет компактный сценарий в трёх запусках. `-Quick` снимает один короткий замер. `-CompatibilityDirectory` принимает копии `format-3.vlsave` … `format-6.vlsave`.

`Clearance -DrainSeconds` устанавливает срок проверки достижения видимых целей после остановки Core. Допустимо от 60 до 1 800 виртуальных секунд. По умолчанию отводится 60 секунд для малого и смешанного контуров и 120 секунд для полной сети.

Готовые тактовые записи трёх цепочек и смешанной сети находятся в отчёте кандидата. Для сравнения записей Windows и Linux используйте `python scripts/compare-m3.py <Windows> <Linux>`. Сверяйте содержание JSON и XML вместе с кодом выхода. Упаковка проверяет входы сборки, считает SHA-256 и сохраняет права запуска Linux в ZIP.

## Полная сеть

`Load` запускает диагностический пресет `m3-load-v1` seed 6 на 18 000 тактов. Это предсобранный оплаченный старт на карте 256×256 с 30 предприятиями, 300 рабочими, 1 000 жителями, 60 грузовиками, 10 составами и рельсовым мостом. В составе есть бытовые маршруты, три промышленные цепочки, экспортные склады и новые волны стройки. После старта штатный Core рассчитывает производство, учёт партий, движение, обслуживание и демографию. Заготовленный старт учитывает стоимость стройки, техники, найма и товаров.

`load.json` содержит начальные и наблюдаемые количества, переносы, суточные хеши, выпуск по предприятиям, отгрузки, пройденные звенья и пересечения моста. Связанные квитанции записываются в `load-transfers.csv`. Контроль ждёт сохраняющийся цикл взаимного ожидания в течение расчётных суток. Точки `start`, `midpoint` и `end` проверяют загрузку формата 7 с полным хешем состояния.

`Soak` использует графический standalone с открытым HUD и движущейся камерой. За два часа выполняются 20 промежуточных сохранений и загрузок плюс стартовый и финальный снимки. `-Quick` даёт 45 секунд и три промежуточных восстановления для проверки самого режима. На Linux графические `Clearance`, `Benchmark` и `Soak` требуют графической сессии.

`Benchmark -Speed 2` и `-Speed 4` записывают фактические такты в секунду, остаток в планировщике и процессорное время Core. Для отдельного профилирования запустите Player с `--m3-benchmark --m3-load --m3-profile --m3-quick --m3-output=<каталог>`. Этот режим отключает VSync и сохраняет доступные счётчики Unity, интервалы представления и навигации.

## Сохранения

| Партия | Чтение | Запись |
| --- | --- | --- |
| M0 | 3, 4 | 4 |
| M1 | 5 | 5 |
| M2 | 6 | 6 |
| M3 | 7 | 7 |

Конверт 7 хранит карту генератора 4, назначение, разведку, партии и давление рынка. Расширения M3 отсутствуют в снимках M0–M2. Первый переход M0 с 3 на 4 оставляет исходник в резервной копии.

Схема снимка · Схема повтора · Канонические поля
