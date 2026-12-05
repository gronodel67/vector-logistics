# Запуск и проверка M4

Штатный «Новый контракт» создаёт партию `m4.1` на карте генератора 4. Сложности используют `m4-easy-v1`, `m4-normal-v1` и `m4-hard-v1`. Из меню можно продолжить партии M0–M3 по их сохранённым правилам. M4 пишет контейнер 8 и повтор схемы 3. Техническая спецификация · [Как восстановить работу](M4_GAMEPLAY.md)

## Редактор и Player

Используйте Unity **2022.3.62f3 (96770f904ca7)**, Mono и URP 14.0.12. В Windows Player запускается на DX11, в Linux — OpenGL Core. Сырые результаты получают уникальный каталог в `out/M4/evidence/`. Сборки готовятся в staging и после успеха попадают в `out/M4/windows/player` или `out/M4/linux/player`. Перед сборкой закройте Player из заменяемого каталога.

```powershell
$env:UNITY_EDITOR = 'E:/vector-logistics/out/toolchain/2022.3.62f3/Editor/Unity.exe'
./scripts/m4.ps1 -Action Validate
./scripts/m4.ps1 -Action Test -Suite EditMode
./scripts/m4.ps1 -Action Test -Suite PlayMode
./scripts/m4.ps1 -Action Build -Target Windows
./scripts/m4.ps1 -Action Build -Target Linux
./scripts/m4.ps1 -Action Package
```

```bash
export UNITY_EDITOR=/path/to/2022.3.62f3/Editor/Unity
bash scripts/m4.sh validate Linux
bash scripts/m4.sh test EditMode
bash scripts/m4.sh test PlayMode
bash scripts/m4.sh build Linux
bash scripts/m4.sh package
```

Упаковка ожидает оба Player, сверяет авторские входы, CRC, SHA-256 и право запуска Linux. Запуск под Ubuntu/WSL записывайте отдельно от нативной платформы. Протокол сред

## Повторы и загрузка

Начальные seed для нормальной сложности — 31 для деталей, 4 для мебели и 1 для химии. Для смешанной перевозки используйте лёгкую сложность, seed 6 и `-Mixed`. Каждый повтор записывает фактический прогресс, такты событий, потерю запасов, квитанции ремонта, цены и хеши. Скрипт возвращает ошибку при проигрыше автоматически управляемой партии или при расхождении паритета.

```powershell
./scripts/m4.ps1 -Action Replay -Target Windows -Seed 31 -Fast -Checkpoints
./scripts/m4.ps1 -Action Replay -Target Windows -Seed 4 -Fast -Checkpoints
./scripts/m4.ps1 -Action Replay -Target Windows -Seed 1 -Fast -Checkpoints
./scripts/m4.ps1 -Action Replay -Target Windows -Seed 1 -Strike -Fast -Checkpoints
./scripts/m4.ps1 -Action Replay -Target Windows -Seed 31 -Preset m4-market-v1 -Fast -Checkpoints
./scripts/m4.ps1 -Action Playback -Target Linux -Recording <commands.json> -Preset m4-normal-v1 -Fast -Checkpoints -ClockVariant
./scripts/m4.ps1 -Action SaveAudit -Target Windows -CompatibilityDirectory <fixtures>
./scripts/m4.ps1 -Action SaveAudit -Target Linux -CompatibilityDirectory <fixtures>
```

На Bash доступны команды `replay Linux seed=4 fast checkpoints`, `playback Linux preset=m4-normal-v1 recording=<commands.json> fast checkpoints variant` и `io Linux compatibility=<fixtures>`. Для проверки старых сохранений каталог содержит `format-3.vlsave` … `format-7.vlsave`. При его отсутствии аудит форматирует и проверяет новый формат, а отчёт совместимости остаётся пустым. Проверяйте списки `cycles`, `faults`, `invalid`, `compatibility` и итоговое поле `passed`.

Для одного и того же пресета `python scripts/compare-m3.py <Windows> <Linux>` сравнивает команды, хеши, передачи, партии, рынок и данные событий по содержимому. Опция `-Strike` (Bash `strike`) меняет оплату и доступность услуг штатными командами, затем восстанавливает условия той же бригады. Пресеты `m4-control-v1` и `m4-market-v1` доступны только диагностике. Первый ускоряет переходы, второй переносит кризис на период уже работающей торговли.

## Графика, нагрузка и доказательства

```powershell
./scripts/m4.ps1 -Action Visual
./scripts/m4.ps1 -Action Clearance -Mixed -DrainSeconds 600
./scripts/m4.ps1 -Action Clearance -FullNetwork
./scripts/m4.ps1 -Action Load -Target Windows
./scripts/m4.ps1 -Action Load -Target Linux
./scripts/m4.ps1 -Action Soak
./scripts/m4.ps1 -Action Benchmark -FullNetwork
./scripts/m4.ps1 -Action Benchmark -FullNetwork -Medium
```

Полная сеть использует диагностический `m4-load-v1`, seed 6 и подготовленную оплачиваемую сеть M3. Окна событий попадают в 30 расчётных суток нагрузки. `-Quick` даёт сокращённый прогон для проверки режима. Player с `--m4 --m3-benchmark --m3-load --m4-neutral` измеряет ту же конфигурацию без событий. Профилирование `--m3-profile` и замеры FPS выполняются отдельно. Сохраните окружение, фактические размеры каждой строки CSV, средний FPS, 1% low, p99, пик памяти и время записи.

Графические команды требуют графической сессии. `Visual` использует RenderTexture и экранный интерфейс при 800×600, 1280×720, 1920×1080 и 2560×1440, RU/EN и масштабах 100/125/150%. Количество кадров и область проверки записаны в `visual.json`. `Clearance` проверяет работу датчика, проникновения и достижение целей по отдельным полям. Логический прогон `Load` нужен для состояния, а допуск видимого движения определяется графическим аудитом. Критерии M4

Прямой запуск инженерного Player с `--m4 --m3-io --m4-snapshot=<абсолютный путь к .vlsave> -batchmode -nographics` записывает один снимок формата 8 в свежий слот, дважды перезаписывает его и после каждой записи выполняет восстановление. `snapshot.json` фиксирует совпадение байтов основной и резервной копий, логический хеш и длительности. Для отклика HUD используйте `--m4 --m3-input --m3-medium` при 1920×1080, либо уберите `--m3-medium` для 1280×720 Low. `input.json` содержит 100 синтетических нажатий, подтверждение на кадре и применение команды на ближайшем такте. Оба режима запускаются с уникальными `--m3-output=<каталог>` и `-logFile <файл>`. Результаты повторной приёмки
