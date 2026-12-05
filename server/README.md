# Сервер «Вектор Логистики»

Веб-портал и API используют PHP 8.3, Laravel 13 и PostgreSQL 16. Пакеты PHP зафиксированы в `composer.lock`. Портал использует Blade, а контракт игрового API хранится в [OpenAPI](contract/openapi.json).

[Руководство по развёртыванию на собственном сервере](../docs/ONLINE_RUNBOOK.md)

## Локальный запуск

1. Создайте отдельную базу PostgreSQL с `pg_trgm`. Скопируйте `.env.example` в `.env` и укажите параметры локальной базы и `APP_URL`.
2. Установите зависимости. Создайте ключ приложения для новой среды и выполните миграции.
3. Соберите ресурсы портала и запустите приложение на loopback.

```sh
composer install
php artisan key:generate
php artisan migrate
npm ci
node resources/portal/build.mjs
php artisan serve --host=127.0.0.1 --port=18426
```

Для разработки входа настройте локальный SMTP-приёмник и запустите `php artisan queue:work --queue=system`. Для проверки форума установите необходимые флаги, выполните `php artisan forum:init` и запустите `php artisan schedule:work`.

## Проверки и рабочие процессы

Настройте `.env.testing` на отдельную БД PostgreSQL с суффиксом `_test`. Из каталога сервера выполните `php vendor/bin/phpunit --testsuite Feature`. Контракт API проверяется валидатором из `contract`; для отчёта задайте абсолютный путь в `VL_OPENAPI_REPORT`.

Зачётный проверяющий процесс собирается .NET 8 из [server/worker](worker/LeaderboardWorker.csproj). Он включает тот же Core, что и Player. На отдельном контуре администрирования настраиваются путь к бинарнику, флаги и очередь. Состояние доступных функций возвращает `GET /api/v1/capabilities`.

Исходники справки лежат в `database/content/handbook`. Главы ведутся парами RU и EN. Из корня Unity их можно экспортировать командой `php server/artisan online:content-samples --export-help=Assets/VectorLogistics/Resources/OnlineHelp`.
