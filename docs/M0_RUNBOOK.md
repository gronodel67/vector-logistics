# M0 engineering runbook

Актуальная внутренняя сборка — `m0.20261104.18-fence`, сохранение 4 (чтение 3/4), календарь 1, генератор 3 и правила m0.1. Отчёт о периметре содержит кадры, результаты и ограничения. Упоминания прежних сборок относятся к их историческим проверкам.

Запускайте `--m0-fence-audit` с отдельными `--m0-output=<каталог>` и `-logFile <файл>`. В `fence-audit.json` проверьте `passed`, четыре поворота карты, отсутствие разрывов кроме въезда и заглубление речных опор. Кадр `river-bed-inspection.png` снимается с временно скрытой поверхностью воды.

Запускайте `--m0-water-audit` с отдельными `--m0-output=<каталог>` и `-logFile <файл>`. Сверьте `passed` в `water-audit.json`, сечения русел, кадры всех сторон и пару `river-medium-a/b`. Аудит проверяет сохранение геометрии при смене качества и фазу волн на паузе и при отключённых анимациях.

Запускайте `--m0-weather-audit` с отдельными `--m0-output=<каталог>` и `-logFile <файл>`. Аудит снимает кадры осадков, грозы, ряби и настроек мира в RU/EN. В `weather.json` проверьте `passed`, `persisted`, `reset` и `simulationUnchanged`. Для отдельного замера грозы добавьте `--m0-weather-storm` к `--m0-pan`. Этот режим удерживает интенсивную грозу с полным движением частиц, без разрядов. Проверяйте `pan-summary.json` и все строки `pan-frames.csv`.

Запускайте `--m0-controls-audit` в окне с фокусом и отдельными `--m0-output=<каталог>` и `-logFile <файл>`. Аудит отправляет события через виртуальные устройства Input System в обычный игровой ввод. В `controls-audit.json` проверьте `passed`, сохранение инструмента при перетаскивании, отмену щелчком и работу новых назначений. `--m0-visual-audit` снимает вкладку «Управление» в RU/EN, включая нижнюю часть списка и увеличенные масштабы UI.

Для проверки первой сцены запустите Player с `--m0-startup-audit`, отдельным `--m0-output` внутри `out/M0/evidence` и отдельным `-logFile`. Сверьте `startup.json`, кадры `reveal.png`, `settled.png` и `menu.png`. Опция `--m0-startup-full-motion` применяется только в этом аудите и позволяет проверить полную анимацию при системном уменьшении движения. Обычный запуск использует сохранённый профиль и системные настройки. Остальные диагностики проходят сразу в Bootstrap.

Для фиксированной даты новой диагностической партии: `--m0-calendar=2026-11-03T14:52:00+07:00`. Внутренний `--m0-world-audit` проверяет HUD, свет, границу, силуэты и временную трассу. Всегда передавайте отдельные `--m0-output=<уникальный каталог внутри out/M0/evidence>` и `-logFile <файл>`. 2560×1440 в этом аудите — RenderTexture, не физический монитор. Для Linux launcher и миграции слотов см. [руководство](M0_GAMEPLAY.md).

Для отдельного замера с активным силуэтом завода используйте `--m0-pan --m0-pan-preview`; для Low 1280×720 — `--m0-pan --m0-profile=Low --m0-pan-preview`. Обычный `--m0-pan` использует Medium 1920×1080. У каждого прогона 5 секунд прогрева и 60 секунд измерения; проверяйте размеры каждой строки `pan-frames.csv`, а также `quality` и `previewActive` итогового `pan-summary.json`. Время суток новой диагностической партии меняется вместе с симуляцией; это не фиксация света на полдне.

See [gameplay and CLI instructions](M0_GAMEPLAY.md), specification, and acceptance evidence.

Use the pinned Unity 2022.3.62f3 editor and its Windows/Linux modules. `UNITY_EDITOR` must point to that executable. `scripts/m0.ps1` and `scripts/m0.sh` provide Validate/Test/Build/Replay/Benchmark/Package actions. Tests are restricted to authored M0 assemblies and require a nonempty passing XML result. Never run two editors against the same project. Each invocation creates a unique evidence directory and fails nonzero on errors or missing outputs.

Builds are prepared in a fresh staging directory; only a successful build replaces `player`. Previous player folders are retained outside the archive. This prevents obsolete engine DLLs or backup/debug folders from leaking into a package. Packages contain only the player, manifests, notices and launch text. No upload/publishing is part of M0.

For a native graphics startup failure, launch Windows with `-force-d3d11` or Linux with `-force-glcore`, retain the player log and return code. A managed dialog cannot be guaranteed before engine startup. Available-platform success does not certify a different driver or minimum hardware.

For reproducible Debian 10 dependency inspection, `scripts/prepare-debian10-rootfs.sh` installs the archived stock userspace in a dedicated WSL directory. `run-debian10.sh` runs a trusted self-built player inside it. These are compatibility tools, not a claim of bare-metal Debian 10 hardware qualification. `M0_OFFLINE=1` additionally isolates the player's network namespace. Bind mounts are created in the same WSL lifetime as the client. The script does not bundle a modern libc into the player.

Save slots are confined to persistent application data. On failure, keep target/backup and report the stable reason. Use the explicit backup action; do not delete a known good file before replacement. Local events rotate at three 5 MiB files. Opt-in command traces stop at 64 MiB with a notice and retain the complete recorded prefix; accepted evidence is copied to the run folder before any subsequent work.

Archive hashes, actual test results, owner decisions and unexecuted platform rows belong in the reports. Missing hardware, licensing documents or participant observations stay unverified until supplied; they are never converted into a passing result by a script.

Final review family is `m0.20261102.7`. Its pure simulation source equals build6, whose complete ten-seed parity, following-distance and three-run nominal measurements are retained. Build7 changes presentation and diagnostic collection; its native UI, traffic, synthetic and x1 replay evidence is separate. Never relabel build6 frame samples as measurements of the build7 executable. Both packaged manifests and SourceInputs.json identify their exact inputs; reports outside licenses are evidence and are not part of the executable source fingerprint.

## Проверка анимаций .11-motion

Внутренний Player поддерживает `--m0-animation-audit --m0-output=<уникальный каталог> -logFile <файл>`. Он сохраняет `animation.json`, стендовые последовательности людей/техники/ветра на LOD0/1, паузу и ×1/×2/×4, затем отдельный фрагмент настоящей симуляции с навигацией. Проверяйте `passed`, удержание поз и промежуточные состояния груза. Кадры снимаются с framebuffer при фиксированном шаге представления; это не замер FPS и не квалификация оборудования. Пересечения и достижение целей отдельно проверяются `--m0-occupancy`; производительность измеряется отдельно от редактора и других Player.
