# Геолокация IP на портале

База [DB-IP Country Lite](https://db-ip.com/db/download/ip-to-country-lite) от DB-IP.com, выпуск за ноябрь 2026 года. Получена 4 декабря 2026 года. Данные распространяются по [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Атрибуция «IP Geolocation by DB-IP» показана в уведомлении о входе.

Исходник [dbip-country-lite-2026-11.csv.gz](https://download.db-ip.com/free/dbip-country-lite-2026-11.csv.gz) преобразован в два двоичных файла фиксированной длины с границами диапазона в сетевом порядке байтов и двухбуквенным кодом страны. Преобразование выполняет [build-ip-country.py](../../server/deploy/build-ip-country.py). Сервер ищет диапазон локально.

| Файл | SHA-256 |
| --- | --- |
| `dbip-country-lite-2026-11.csv.gz` | `e5c8459d638a272ece7f4d7cfa49dce18d91b4f403f6940ba9249bf0db3781fd` |
| `country-v4.dat` | `1699b30d3e8eabf47f3396fc49cf31c5aa9dd21ccecf18a1d20c5ebef3f041ba` |
| `country-v6.dat` | `34a9480f5c6c89d8fed443e8be6192da2c315bc916f7917db19fbc73a8d30da4` |
