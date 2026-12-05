# Сборка и проверки M6

Закреплённая конфигурация проекта — Unity 2022.3.62f3 (96770f904ca7), Mono и URP 14.0.12. Настольные цели — Windows x64 с DX11 и Linux x64 с OpenGL Core.

## Локальная сборка

В PowerShell из корня задайте `UNITY_EDITOR` полным путём к установленному редактору. Дождитесь завершения импорта, если проект открывался вручную. Перед пакетным запуском закройте редактор этого проекта.

```powershell
./scripts/m6.ps1 -Action Validate
./scripts/m6.ps1 -Action Test -Suite EditMode
./scripts/m6.ps1 -Action Test -Suite PlayMode
./scripts/m6.ps1 -Action Build -Target Windows
./scripts/m6.ps1 -Action Build -Target Linux
```

Для Bash используются те же сценарии в нижнем регистре, например `bash scripts/m6.sh build Linux`. Инженерные Player записываются под `out/M6`. Для упаковки сначала соберите обе платформы с `-Release`, затем выполните `./scripts/m6.ps1 -Action Package`. Сверьте `BuildManifest.json`, состав архива, SHA-256 и право запуска в Linux.

## Подбор проверок

| Что изменилось | Как проверить |
|---|---|
| Такт, транспорт или генерация | EditMode, контрольный журнал команд, хеши состояния и прогон Windows/Linux |
| Сохранения | Чтение слотов 3–9, исходные правила партии, восстановление из резерва |
| Интерфейс и ввод | PlayMode, реальное окно Player, RU/EN, масштаб, размер и фокус |
| Плотная сеть и доставка | Прогон Clearance, достижение всех целей и проверка датчиков |
| Производительность | Отдельный Benchmark с полной сетью после прогрева и с записанным режимом дисплея |

```powershell
./scripts/m6.ps1 -Action RivalAudit -Target Windows -Checkpoints -Verify
./scripts/m6.ps1 -Action Benchmark -Target Windows -FullNetwork
./scripts/m6.ps1 -Action Clearance -Target Windows -FullNetwork -Speed 4 -DrainSeconds 180
```

В XML проверьте число выполненных тестов и итог. В отчёте аудита движения проверьте предметные поля `passed`, `counts` и `stalled`. В отчёте производительности сохраните разрешение фактических кадров, среднее время кадра и p99. Результаты опытов храните отдельно по buildId и конфигурации.

## Онлайн-клиент

Локальный запуск Laravel описан в [руководстве сервера](../server/README.md). Для сетевого сценария используйте инженерную сборку с нужной функцией и разрешённым адресом сервиса. В автономном прогоне задайте `VL_ONLINE_URL=offline`. Встроенная справка и локальные слоты доступны при отключённой сети.

[Игровые сценарии](M4_GAMEPLAY.md) · [Компоненты](diagrams/components.svg) · [Диагностика зачёта](diagrams/leaderboard.svg)
