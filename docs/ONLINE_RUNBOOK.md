# Развёртывание онлайн-сервисов

Руководство разворачивает Laravel, веб-портал и API из публичного репозитория на одном Linux-сервере. В примере используются Ubuntu 24.04, Nginx, PHP-FPM 8.3 и PostgreSQL 16. Замените `game.example.org`, адрес администратора и пути, если они отличаются у вас. Стабильная локальная игра может запускаться независимо от сервера.

- [Подготовка сервера](#1-подготовка-сервера)
- [Получение кода и базы](#2-получение-кода-и-базы)
- [Конфигурация и миграции](#3-конфигурация-и-миграции)
- [Домен и HTTPS](#4-домен-и-https)
- [Очереди и функции](#5-очереди-и-функции)
- [Проверка работы](#6-проверка-работы)
- [Резервирование и обновление](#7-резервирование-и-обновление)
- [Типовые ошибки](#8-типовые-ошибки)

## 1 Подготовка сервера

Подготовьте DNS-запись домена, открытые порты 80/443 для Nginx и административный доступ к серверу. PostgreSQL в примере слушает только loopback. Установите Composer и поддерживаемую LTS-версию Node.js с npm, например Node.js 22. Node.js нужен на стадии сборки клиентских ресурсов портала.

```bash
sudo apt update
sudo apt install git curl unzip nginx postgresql-16 postgresql-contrib \
  php8.3-cli php8.3-fpm php8.3-pgsql php8.3-gd php8.3-intl \
  php8.3-curl php8.3-mbstring php8.3-xml php8.3-zip
php -v
psql --version
composer --version
node --version
npm --version
```

Проект закрепляет ветку PHP 8.3. После установки зависимостей `composer check-platform-reqs --no-dev` сверит расширения. Сборка Unity нужна только для Game Client. Для необязательного проверяющего процесса рейтинга подготовьте .NET 8 SDK. [Руководство Laravel по развёртыванию](https://laravel.com/docs/13.x/deployment)

## 2 Получение кода и базы

Выполняйте клонирование и сборку от своего пользователя. PHP-FPM и фоновые процессы запускаются от `www-data`.

```bash
sudo install -d -o "$(id -un)" -g www-data -m 0755 /srv/vector-logistics
git clone https://github.com/gronodel67/vector-logistics.git /srv/vector-logistics
cd /srv/vector-logistics
git rev-parse HEAD
cd server
sudo -u postgres psql --set ON_ERROR_STOP=on
```

В консоли `psql` создайте пустую базу и роль приложения. Команда `\password` запрашивает пароль интерактивно.

```sql
CREATE ROLE vl_app LOGIN;
\password vl_app
CREATE DATABASE vector_logistics OWNER vl_app;
\connect vector_logistics
CREATE EXTENSION IF NOT EXISTS pg_trgm WITH SCHEMA public;
\quit
```

Этот вариант использует одну роль для приложения и миграций. Для постоянного контура с разделением обязанностей примените отдельную роль мигратора и выдайте рабочей роли разрешения на таблицы и последовательности по [образцу проекта](../server/deploy/permissions.sql).

## 3 Конфигурация и миграции

Из каталога `/srv/vector-logistics/server` создайте каталоги данных и файл конфигурации. Каталог `bootstrap/cache` доступен владельцу исходников при установке Composer и пользователю PHP-FPM для кэшей Laravel. Каталоги `storage` добавляются явно, поскольку рабочие данные живут на сервере.

```bash
sudo install -d -o "$(id -un)" -g www-data -m 2770 bootstrap/cache
sudo install -d -o www-data -g www-data -m 0750 \
  storage/framework storage/framework/cache/data storage/framework/sessions \
  storage/framework/views storage/logs storage/app/public \
  /var/lib/vector-logistics/private
install -m 0640 .env.example .env
sudo chgrp www-data .env
editor .env
```

Сверьте значения с [образцом окружения](../server/.env.example). Задайте реальный `DB_PASSWORD`. Значения с пробелами и специальными символами оформляйте по правилам dotenv.

```dotenv
APP_ENV=production
APP_DEBUG=false
APP_URL=https://game.example.org
APP_KEY=
DB_CONNECTION=pgsql
DB_HOST=127.0.0.1
DB_PORT=5432
DB_DATABASE=vector_logistics
DB_USERNAME=vl_app
DB_PASSWORD=
DB_SEARCH_PATH=public
SESSION_SECURE_COOKIE=true
SESSION_DRIVER=database
CACHE_STORE=database
QUEUE_CONNECTION=database
PRIVATE_STORAGE_ROOT=/var/lib/vector-logistics/private
FEATURE_HELP=true
FEATURE_NEWS=true
FEATURE_ACCOUNTS=false
FEATURE_SOCIAL=false
FEATURE_STATISTICS=false
FEATURE_CLOUD=false
FEATURE_FORUM=false
FEATURE_FORUM_WRITE=false
FEATURE_LEADERBOARD=false
AI_ENABLED=false
```

```bash
composer install --no-dev --no-interaction --prefer-dist --optimize-autoloader
composer check-platform-reqs --no-dev
npm ci
node resources/portal/build.mjs
php artisan key:generate --force
sudo -u www-data php artisan migrate --force
sudo -u www-data php artisan migrate:status
sudo -u www-data php artisan config:cache
```

`key:generate` выполняется при первом создании окружения с пустым `APP_KEY`. При обновлениях сохраняйте ключ. Он нужен для чтения ранее зашифрованных данных. Секреты и резервные копии конфигурации храните отдельно с ограниченным доступом.

## 4 Домен и HTTPS

Выпустите сертификат для домена у доверенного центра. Пример использует пути сертификата Let's Encrypt и предполагает, что файлы уже получены. Для продления настройте ACME-клиент подходящим способом, например с проверкой через DNS. Проверьте путь к сокету PHP-FPM на сервере.

```nginx
server {
    listen 80;
    server_name game.example.org;
    return 308 https://game.example.org$request_uri;
}

server {
    listen 443 ssl;
    server_name game.example.org;
    root /srv/vector-logistics/server/public;
    index index.php;

    ssl_certificate /etc/letsencrypt/live/game.example.org/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/game.example.org/privkey.pem;
    server_tokens off;
    client_max_body_size 5m;

    add_header X-Content-Type-Options nosniff always;
    add_header X-Frame-Options DENY always;
    add_header Referrer-Policy no-referrer always;

    location / {
        try_files $uri $uri/ /index.php?$query_string;
    }

    location = /index.php {
        include fastcgi_params;
        fastcgi_param SCRIPT_FILENAME $realpath_root/index.php;
        fastcgi_param HTTPS on;
        fastcgi_pass unix:/run/php/php8.3-fpm.sock;
    }

    location ~ ^/(?:api/v1/cloud/slots|account/ops/cloud)/[a-f0-9-]+$ {
        client_max_body_size 131m;
        fastcgi_request_buffering off;
        fastcgi_read_timeout 120s;
        include fastcgi_params;
        fastcgi_param SCRIPT_FILENAME $realpath_root/index.php;
        fastcgi_param HTTPS on;
        fastcgi_pass unix:/run/php/php8.3-fpm.sock;
    }

    location ~ \.php(?:/|$) { return 404; }
    location ~ /\. { deny all; }
}
```

Поместите блок в отдельный конфигурационный файл сайта, включите его в Nginx и выполните `sudo nginx -t`, затем `sudo systemctl reload nginx`. Для PHP-FPM сверьте параметры с [конфигурацией проекта](../server/deploy/php-online.ini). Для больших облачных слотов важны согласованные ограничения общего тела запроса, чтения upstream и PHP. Облачный API загружает двоичный поток, а лимит отдельного multipart-файла применяется к другим запросам.

Приватные файлы слотов находятся за пределами `public`. Портал может выдавать зарегистрированные архивы через внутренний Nginx-маршрут `/_release-files/`. При необходимости добавьте в соответствующий блок `server` следующий фрагмент, настройте `PORTAL_DOWNLOAD_ROOT=/var/lib/vector-logistics/downloads` и разместите только нужные проверенные архивы по [каталогу пакетов](../server/config/portal-releases.json).

```nginx
location /_release-files/ {
    internal;
    alias /var/lib/vector-logistics/downloads/;
    default_type application/octet-stream;
}
```

Каталог скачивания должен быть доступен на чтение Nginx и PHP-FPM. Для зеркала сверяйте имена, размеры и SHA-256 по манифестам выпусков. `PORTAL_ALLOW_CLOSED_TEST_BUILDS` по умолчанию выключен.

## 5 Очереди и функции

### Системная очередь и планировщик

Создайте файл службы `/etc/systemd/system/vector-logistics-system.service` со следующими параметрами.

```ini
[Unit]
Description=Vector Logistics system queue
After=network.target postgresql.service

[Service]
User=www-data
Group=www-data
WorkingDirectory=/srv/vector-logistics/server
ExecStart=/usr/bin/php artisan queue:work --queue=system --sleep=2 --timeout=30 --tries=3 --max-time=3600
Restart=always
RestartSec=3
TimeoutStopSec=45

[Install]
WantedBy=multi-user.target
```

Для планировщика создайте `/etc/systemd/system/vector-logistics-scheduler.service`. Используйте те же секции и замените `Description` на `Vector Logistics scheduler`, а `ExecStart` — на `/usr/bin/php artisan schedule:work`. Запускайте один экземпляр планировщика. В проекте есть задачи обслуживания, очистки зачёта, публикации и форума с интервалом 15 секунд.

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now vector-logistics-system vector-logistics-scheduler
sudo systemctl status vector-logistics-system vector-logistics-scheduler
sudo -u www-data php artisan schedule:list
```

Для доставки писем задайте параметры `MAIL_*` своего SMTP. Проверьте адрес отправителя и HTTPS-ссылку из тестового письма. Рабочие процессы считывают конфигурацию при старте. После изменения флагов или почты пересоздайте кэш `config:cache` и перезапустите затронутые процессы. Подберите лимит повторного захвата задания выше `--timeout`. [Очереди Laravel](https://laravel.com/docs/13.x/queues) · [Планировщик Laravel](https://laravel.com/docs/13.x/scheduling)

### Учётные записи, форум и справка

1. Создайте первого администратора командой `sudo -u www-data php artisan online:editor admin@game.example.org admin`. Замените адрес на свой. Сохраните выданный TOTP в приложении-аутентификаторе и проверьте вход через `/admin/login`.
2. Для публикации справки сначала выполните проверку, затем запустите ту же команду без `--check`. Сверьте обе локали в браузере.

   ```bash
   sudo -u www-data php artisan online:content-samples \
     --publish-help-as=admin@game.example.org --check
   sudo -u www-data php artisan online:content-samples \
     --publish-help-as=admin@game.example.org
   ```

3. После проверки SMTP включите `FEATURE_ACCOUNTS` для регистрации. Добавляйте `FEATURE_SOCIAL`, `FEATURE_STATISTICS` и `FEATURE_CLOUD` по мере проверки соответствующих маршрутов.
4. Для форума выполните `sudo -u www-data php artisan forum:init` и включите `FEATURE_FORUM`. Запись включается отдельно через `FEATURE_FORUM_WRITE` и требует учётных записей.

### Рейтинг и помощник

Зачёт использует отдельный проверяющий процесс на общем Core. Соберите его из той же ревизии, что и клиент. Команды запускаются из корня проекта.

```bash
dotnet publish server/worker/LeaderboardWorker.csproj -c Release \
  -r linux-x64 --self-contained true -p:PublishSingleFile=true \
  -o out/leaderboard-worker
sha256sum out/leaderboard-worker/VectorLogistics.LeaderboardWorker
sudo install -d -m 0755 /var/lib/vector-logistics/bin
sudo install -m 0755 out/leaderboard-worker/VectorLogistics.LeaderboardWorker \
  /var/lib/vector-logistics/bin/VectorLogistics.LeaderboardWorker
sudo -u www-data /var/lib/vector-logistics/bin/VectorLogistics.LeaderboardWorker version
```

Добавьте в `.env` `LEADERBOARD_WORKER=/var/lib/vector-logistics/bin/VectorLogistics.LeaderboardWorker`. На тестовом контуре установите `FEATURE_ACCOUNTS=true`, `FEATURE_SOCIAL=true` и `FEATURE_LEADERBOARD=true`. Заведите отдельную службу `vector-logistics-leaderboard` с `ExecStart=/usr/bin/php artisan online:leaderboard-work` и достаточным `TimeoutStopSec` для завершения текущей задачи. Проверьте попытку с известным исходом и время обработки на своей машине.

Для помощника настройте `AI_BASE_URL`, `AI_ALLOWED_HOSTS`, `AI_MODEL`, `AI_API_KEY`, лимиты запросов и бюджет в закрытом `.env` по образцу окружения. При `AI_DEDICATED_WORKER=true` запускайте отдельную очередь `assistant` с `php artisan queue:work --queue=assistant --sleep=2 --timeout=23 --tries=1 --max-time=3600`. Кэш Laravel содержит значения конфигурации, включая ключ провайдера. Сохраните ограниченный доступ к `.env` и `bootstrap/cache`. Включите `AI_ENABLED` на проверочном контуре и подтвердите выдачу ссылок на утверждённые статьи.

## 6 Проверка работы

```bash
curl -fsS https://game.example.org/app-ready
curl -fsS https://game.example.org/api/v1/capabilities
curl -fsS -o /dev/null https://game.example.org/ru
```

Первый HTTP-запрос проверяет доступность БД, таблицы очереди и право записи в приватное хранилище. Из `capabilities` узнаётся фактический набор функций. Затем выполните подходящие проверки из таблицы.

| Сценарий | Что принять |
| --- | --- |
| Портал | Главная и справка открываются в RU и EN. Стили загружены и ссылки ведут на текущий домен. |
| Аккаунт | Письмо доставлено, вход работает, завершение сессии проверено. |
| Облако | Тестовый слот загружается и скачивается, чужая учётная запись не видит слот, устаревшая ревизия обрабатывается как конфликт. |
| Рейтинг | Тестовая попытка проходит от допуска до проверенного статуса и появляется на соответствующей сложности. |
| Форум и помощник | Права чтения и записи соблюдаются. Ответ помощника ссылается на справочные материалы. |

Для инженерного Unity Player задайте `VL_ONLINE_URL=https://game.example.org` до запуска процесса. Значение — HTTPS-адрес сервиса без пути и параметров. Сборка должна поддерживать используемую функцию. Для сетевого зачёта дополнительно требуется соответствующий флаг сборки. Настройку сервера сначала проверяйте через API, затем через Unity.

Для регрессии используйте `.env.testing` и отдельную PostgreSQL с суффиксом `_test`. Установите dev-зависимости в отдельном клоне и выполните `php vendor/bin/phpunit --testsuite Feature` из `server`. Контракт — [OpenAPI](../server/contract/openapi.json).

## 7 Резервирование и обновление

Для согласованного снимка БД и приватных файлов выберите окно обслуживания, остановите фоновые процессы и приостановите запросы на запись на прокси. Сохраните дамп, приватные объекты, конфигурацию с действующим `APP_KEY` и ревизию исходников. Доступ к архиву и ключам предоставляйте отдельно.

```bash
umask 077
backup="$HOME/vector-logistics-backup-$(date -u +%Y%m%dT%H%M%SZ)"
mkdir "$backup"
sudo -u postgres pg_dump -Fc vector_logistics > "$backup/database.dump"
sudo tar -C /var/lib/vector-logistics -czf "$backup/private.tar.gz" private
git -C /srv/vector-logistics rev-parse HEAD > "$backup/commit.txt"
sudo cat /srv/vector-logistics/server/.env > "$backup/environment.env"
(cd "$backup" && sha256sum database.dump private.tar.gz environment.env > SHA256SUMS)
```

Перенесите каталог в защищённое хранилище. Проверьте восстановление дампа в отдельную пустую БД, а приватных объектов — в отдельную папку, с копией конфигурации и правами для тестового процесса. После восстановления проверьте `/app-ready` и скачивание известного тестового слота. [Резервирование PostgreSQL 16](https://www.postgresql.org/docs/16/backup-dump.html)

Перед обновлением зафиксируйте прежний Git SHA. Проверьте новые зависимости, сборку портала и миграции на копии данных. В согласованное окно остановите фоновые процессы, подготовьте новый проверенный SHA, выполните `composer install`, `npm ci`, сборку портала, `migrate --force` и `config:cache`. Перезагрузите PHP-FPM, затем запустите нужные службы и повторите проверки раздела 6.

При возврате приложение и фоновые процессы должны использовать совместимую схему БД. Если миграция совместима, верните предыдущий SHA и соответствующие зависимости и ресурсы, затем перезапустите службы. При несовместимой миграции выполните предусмотренную миграцией процедуру либо восстановите проверенный комплект БД и приватных файлов. Учтите записи, поступившие после точки копирования.

## 8 Типовые ошибки

| Признак | Что проверить |
| --- | --- |
| `/app-ready` возвращает 503 | Миграции, подключение PostgreSQL, права записи на `PRIVATE_STORAGE_ROOT`. |
| Nginx возвращает 502 | Сокет PHP-FPM, статус службы и журналы Nginx/PHP. |
| Портал загружается без стилей | Результат `node resources/portal/build.mjs`, файлы `public/portal`, права чтения и документный корень. |
| Письма стоят в очереди | `journalctl -u vector-logistics-system`, SMTP и наличие задания в очереди `system`. |
| API выдаёт `feature_unavailable` | `capabilities`, нужные флаги, кэш Laravel и перезапуск процессов. |
| Запись облачного файла даёт 413 или обрывается | Размер формата слота, ограничения Nginx/PHP-FPM и время чтения upstream. |
| Зачёт долго остаётся в ожидании | Версию бинарника, запуск очереди, журнал обработки и время проверки на данной машине. |
| Скачивание даёт 404 | Запись каталога релизов, файл и права, `PORTAL_DOWNLOAD_ROOT` и внутренний Nginx-маршрут. |

[Серверные исходники](../server/) · [Схемы и потоки данных](DIAGRAMS_RUNBOOK.md) · [Сборка Unity](M6_RUNBOOK.md)
