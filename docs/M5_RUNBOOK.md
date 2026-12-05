# Запуск и проверка M5

«Новый контракт» создаёт два независимых мира на правилах `m4.1` и показывает одного соперника после исхода игрока. Сессия с соперником использует формат 9 и схему повтора 4. Старые слоты 3–8 сохраняют своё семейство правил. Спецификация · [Правила и события](M4_GAMEPLAY.md)

## Сборка и редактор

Обязательная версия Unity — 2022.3.62f3. Сборки используют Mono и URP 14.0.12.

```powershell
$env:UNITY_EDITOR = 'E:/vector-logistics/out/toolchain/2022.3.62f3/Editor/Unity.exe'
./scripts/m5.ps1 -Action Validate
./scripts/m5.ps1 -Action Test -Suite EditMode
./scripts/m5.ps1 -Action Test -Suite PlayMode
./scripts/m5.ps1 -Action Build -Target Windows
./scripts/m5.ps1 -Action Build -Target Linux
./scripts/m5.ps1 -Action Package
```

Bash использует те же действия в нижнем регистре, например `bash scripts/m5.sh build Linux` и `bash scripts/m5.sh test EditMode`. PowerShell запускает Linux Player через WSL. Bash можно использовать в нативном Linux. Player и манифесты находятся в `out/M5/<платформа>/player`, отчёты и журналы — в уникальном каталоге `out/M5/evidence/`.

## Соперник и повторы

```powershell
./scripts/m5.ps1 -Action RivalAudit
./scripts/m5.ps1 -Action RivalAudit -Target Linux
./scripts/m5.ps1 -Action RivalAudit -Seed 4 -Checkpoints -Verify
./scripts/m5.ps1 -Action RivalPlayback -Recording <путь-к-commands-4.json>
```

```bash
bash scripts/m5.sh rival Linux
bash scripts/m5.sh rival Linux seed=4 checkpoints verify
bash scripts/m5.sh rival-playback Linux recording=/path/to/commands-4.json
```

Без seed проверяются десять контрольных стартов. `-Verify` воспроизводит оба потока команд независимыми экземплярами Core после каждого прогона. `-Checkpoints` восстанавливает парные слоты по ходу контракта. Для проигрывания штатного журнала игрока схемы 3 передайте `-PlayerInput <файл>` с соответствующим `-Seed` и сложностью. В базовой диагностике игрок оставляет экспедицию без команд. Соперник управляет своей цепочкой до собственного исхода.

PowerShell с `-Target Linux -Checkpoints` пишет временные слоты на файловой системе WSL и копирует артефакты в `out/M5/evidence/`. Для нативной проверки Bash используйте каталог, расположенный на Linux-файловой системе.

Проверка паритета принимает каталоги двух независимо выполненных прогонов. Она сверяет команды, квитанции, события, начальные, суточные и итоговые хеши каждого мира.

```powershell
python scripts/compare-m5.py <evidence-windows> <evidence-linux> --output <parity.json>
```

## Нагрузка и представление

```powershell
./scripts/m5.ps1 -Action Benchmark -Quick
./scripts/m5.ps1 -Action Benchmark -Quick -Solo
./scripts/m5.ps1 -Action Benchmark -Quick -FullNetwork
./scripts/m5.ps1 -Action Load
./scripts/m5.ps1 -Action Soak
./scripts/m5.ps1 -Action Visual
```

Парный номинальный замер использует действующую стратегию. `-FullNetwork` добавляет вторую копию инженерной полной сети и измеряет продвижение обеих. `-Solo` оставляет тот же мир игрока для сравнения. В штатном протоколе уберите `-Quick`, запишите VSync, разрешение, загрузку и контекст исполнения. Отдельные числа за короткую выборку служат ориентиром для поиска регрессий.

`Load` проверяет 30 расчётных суток полной инженерной сети. `Soak` длится два часа. Оба запускают действующую стратегию во втором мире и восстанавливают оба состояния из формата 9. Ключ `-Solo` возвращает одиночный контроль. Быстрые версии сокращают нагрузочный горизонт до 600 тактов или 45 секунд соответственно.

`Visual` снимает новый контракт, ожидание, победу, поражение, ошибку и подробности соперника на RU/EN при четырёх размерах и трёх масштабах. Размеры берутся из RenderTexture. `Clearance` и `SaveAudit` повторяют регрессии базового мира M4. Матрица M5 · [Запуск M4](M4_RUNBOOK.md)
