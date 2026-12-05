ARG FPM_BASE=vector-logistics-staging-php:8.3
FROM ${FPM_BASE} AS application
RUN apt-get update \
    && apt-get install -y --no-install-recommends libicu-dev libpng-dev libjpeg62-turbo-dev libwebp-dev \
    && docker-php-ext-configure gd --with-jpeg --with-webp \
    && docker-php-ext-install -j2 gd intl pcntl \
    && rm -rf /var/lib/apt/lists/*
RUN apt-get update && apt-get install -y --no-install-recommends unzip && rm -rf /var/lib/apt/lists/*
WORKDIR /var/www/online
COPY composer.json composer.lock ./
RUN COMPOSER_ALLOW_SUPERUSER=1 composer install --no-dev --no-scripts --no-interaction --prefer-dist
COPY . .
RUN COMPOSER_ALLOW_SUPERUSER=1 composer dump-autoload --no-dev --classmap-authoritative --no-interaction \
    && chmod -R a+rX /var/www/online && chown -R www-data:www-data storage bootstrap/cache
COPY deploy/php-online.ini /usr/local/etc/php/conf.d/zz-vector-online.ini
