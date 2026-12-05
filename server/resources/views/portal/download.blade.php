@extends('layout')
@php
    $locale = app()->getLocale();
    $ru = $locale === 'ru';
    $title = $ru ? 'Скачать игру' : 'Download game';
    $others = $platform ? array_diff_key($platforms, [$platform => true]) : $platforms;
@endphp
@section('title', $title)
@section('wide', 'shell inner-page download-page')
@section('body')
<header class="download-intro">
    <div>
        <h1>{{ $title }}</h1>
        <p>{{ $ru ? 'Постройте свою транспортную сеть. Для локальной игры аккаунт не нужен.' : 'Build your own transport network. Local play needs no account.' }}</p>
        <div class="download-jump">
            <a href="#requirements">{{ $ru ? 'Системные требования' : 'System requirements' }}</a>
            <a href="#changes-1-0-3">{{ $ru ? 'Журнал изменений' : 'Changelog' }}</a>
        </div>
    </div>
    <img src="{{ \App\Support\PortalAssets::url('harbor-mobile.webp') }}" alt="" decoding="async" fetchpriority="low">
</header>

@if($platform)
    @include('portal.download-platform', ['name' => $platform, 'info' => $platforms[$platform], 'featured' => true])
@else
    <p class="notice">{{ $ru ? 'Не удалось определить систему. Выберите свою платформу.' : 'Your operating system could not be detected. Choose your platform.' }}</p>
@endif

<section class="download-section" aria-labelledby="other-platforms">
    <h2 id="other-platforms">{{ $platform ? ($ru ? 'Другие платформы' : 'Other platforms') : ($ru ? 'Все платформы' : 'All platforms') }}</h2>
    <div class="download-platform-list">
        @foreach($others as $name => $info)
            @include('portal.download-platform', ['featured' => false])
        @endforeach
    </div>
</section>

<section id="requirements" class="download-section">
    <h2>{{ $ru ? 'Системные требования' : 'System requirements' }}</h2>
    @foreach(($platform ? [$platform => $platforms[$platform]] + $others : $others) as $name => $info)
        <details class="download-requirements" @if($name === $platform) open @endif>
            <summary><img src="{{ \App\Support\PortalAssets::url('os-'.$info[1].'.svg') }}" width="19" height="19" alt="">{{ $info[0] }}</summary>
            <div class="download-details">
                @if(in_array($name, ['windows', 'linux'], true))
                    <dl class="facts">
                        <dt>{{ $ru ? 'Система' : 'System' }}</dt><dd>{{ $name === 'windows' ? 'Windows 10+ x64 · DirectX 11' : 'Debian 10+ x64 · OpenGL Core · X11 / XWayland' }}</dd>
                        <dt>{{ $ru ? 'Целевой минимум' : 'Minimum target' }}</dt><dd>{{ $ru ? '2 ядра, 4 потока, 4 ГБ ОЗУ, Intel HD 520 или GTX 750 Ti.' : '2 cores, 4 threads, 4 GB RAM, Intel HD 520 or GTX 750 Ti.' }}</dd>
                        <dt>{{ $ru ? 'Рекомендуемый профиль' : 'Recommended target' }}</dt><dd>{{ $ru ? '6 ядер, 8 ГБ ОЗУ, GTX 1050 Ti или RX 560.' : '6 cores, 8 GB RAM, GTX 1050 Ti or RX 560.' }}</dd>
                    </dl>
                    <p class="summary">{{ $ru ? 'Минимальная конфигурация проходит проверку. Частота кадров зависит от размера сети и настроек графики.' : 'Minimum hardware qualification is in progress. Frame rate varies with network size and graphics settings.' }}</p>
                @else
                    <p>{{ match($name) {
                        'android' => $ru ? 'Целевой минимум — Android 8.0 (API 26), ARM64 или x86-64, Vulkan или OpenGL ES 3. Профиль памяти уточняется на устройствах.' : 'Minimum target: Android 8.0 (API 26), ARM64 or x86-64, and Vulkan or OpenGL ES 3. The memory profile is pending device testing.',
                        'macos' => $ru ? 'Целевой минимум — macOS 12.0, Intel x64 или Apple Silicon и Metal. Профиль памяти уточняется на Mac.' : 'Minimum target: macOS 12.0, Intel x64 or Apple Silicon, and Metal. The memory profile is pending testing on a Mac.',
                        'ios' => $ru ? 'Целевой минимум — iOS 15.0, ARM64 и Metal. Испытания устройств проводятся на подписанной сборке.' : 'Minimum target: iOS 15.0, ARM64 and Metal. Device testing uses a signed build.',
                    } }}</p>
                @endif
            </div>
        </details>
    @endforeach
</section>

<section id="changes-1-0-3" class="download-section prose">
    <h2>{{ $ru ? 'Журнал изменений' : 'Changelog' }}</h2>
    @if(($current['channel'] ?? null) === 'closed-test')
        <h3 id="changes-platform-delivery">{{ $ru ? 'Сборка стенда' : 'Staging build' }} <time datetime="{{ $current['date'] }}">{{ $current['date'] }}</time></h3>
        @if(($current['changes'] ?? null) === '#changes-staging-client')
            <p id="changes-staging-client">{{ $ru ? 'Офлайн-энциклопедия содержит 47 глав и 20 игровых кадров. Онлайн-сервисы Player подключаются через Tailscale без установки сертификата. В закрытые сборки включены материалы Ultra. На Android исправлен полноэкранный запуск и добавлена модель устройства в отчёт бенчмарка.' : 'The offline encyclopedia contains 47 chapters and 20 game captures. Player services connect through Tailscale without a certificate installation. Closed builds include Ultra assets. Android starts fullscreen and reports the device model in the benchmark.' }}</p>
        @elseif(($current['changes'] ?? null) === '#changes-leaderboard')
            <p id="changes-leaderboard">{{ $ru ? 'Добавлены рейтинг и зачётные контракты с серверной проверкой повторов. Для участия нужен подтверждённый аккаунт и согласие. Для локальных контрактов аккаунт не нужен.' : 'Added leaderboards and ranked contracts with server replay verification. Participation requires a verified account and consent. Local contracts are available without an account.' }}</p>
        @elseif(($current['changes'] ?? null) === '#changes-emoji-ultra')
            <p id="changes-emoji-ultra">{{ $ru ? 'В игровом интерфейсе отображаются эмодзи. Сборки стенда включают ассеты Ultra.' : 'The game interface supports emoji. Staging builds include Ultra assets.' }}</p>
        @endif
        @if(collect($available)->contains('archive', 'msi') && collect($available)->contains('archive', 'deb'))
            <p>{{ $ru ? 'Доступны установщик Windows и пакеты Linux. ZIP для Windows и tar.gz для Linux также доступны.' : 'A Windows installer and Linux packages are available alongside the Windows ZIP and Linux tar.gz.' }}</p>
        @endif
        @if(collect($available)->contains('platform', 'macos'))<p>{{ $ru ? 'Добавлен тестовый образ macOS для Intel и Apple Silicon.' : 'Added a macOS test image for Intel and Apple Silicon.' }}</p>@endif
        @if(collect($available)->contains('platform', 'android'))<p>{{ $ru ? 'Добавлен APK с сенсорным управлением камерой и строительством.' : 'Added an APK with touch controls for the camera and construction.' }}</p>@endif
        <p><code>{{ $current['buildId'] }}</code></p>
    @endif
    <h3>1.0.3 <time datetime="2026-11-28">2026-11-28</time></h3>
    <p>{{ $ru ? 'Сброс настроек восстанавливает заводские значения и клавиши. Громкость можно сбросить отдельно. Сохранённые партии остаются доступны.' : 'Reset restores default settings and key bindings. Volume has a separate reset. Saved games remain available.' }}</p>
</section>
<section id="credits" class="download-section prose">
    <h2>{{ $ru ? 'Авторы и данные' : 'Credits and data' }}</h2>
    <p>{{ $ru ? 'Игра Leocallidus Games. Уведомления о материалах и музыке доступны на экране «Авторы» в Player.' : 'A game by Leocallidus Games. See the in-game Credits screen for asset and music notices.' }}</p>
    <p>{{ $ru ? 'Локальная игра работает без аккаунта. Настройки видимости и управление данными онлайн-сервисов доступны в кабинете.' : 'Local play works without an account. Online visibility and data controls are available in your account.' }}</p>
    <small>{{ $ru ? 'Значки платформ' : 'Platform icons' }} · <a href="https://fontawesome.com/license/free">Font Awesome Free</a> · <a href="https://github.com/simple-icons/simple-icons/tree/13.21.0">Simple Icons</a></small>
</section>
@endsection
@push('scripts')<script type="module" src="{{ \App\Support\PortalAssets::url('download.js') }}"></script>@endpush
