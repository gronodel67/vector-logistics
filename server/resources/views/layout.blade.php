<!doctype html>
<html lang="{{ app()->getLocale() }}">
@php
    $siteLocale = app()->getLocale() === 'en' ? 'en' : 'ru';
    $ru = $siteLocale === 'ru';
    $brand = $ru ? 'Вектор Логистики' : 'Vector Logistics';
    $other = $ru ? 'en' : 'ru';
    $languageAction = $ru ? 'Русский. Переключить на английский' : 'English. Switch to Russian';
    $path = '/'.request()->path();
    $localizedPath = preg_replace('~^/(ru|en)(?=/|$)~', '/'.$other, $path, 1, $hasLocale);
    $carry = array_filter(request()->only(['q', 'category', 'platform', 'build', 'ruleset', 'article', 'chapter', 'state', 'days', 'from', 'to', 'timezone', 'interval', 'difficulty', 'outcome', 'scenario', 'mode', 'cargo', 'kind', 'locale', 'status', 'revision']), 'is_scalar');
    if (request()->routeIs('forum.*')) {
        $carry += array_filter(request()->only(['section', 'tag', 'language', 'solved', 'scope', 'author', 'sort', 'titles', 'cursor', 'page', 'reply', 'draft', 'tab', 'item']), 'is_scalar');
    }
    if (request()->routeIs('leaderboard.*')) {
        $carry += array_filter(request()->only(['view', 'section', 'cursor', 'publicCursor', 'row']), 'is_scalar');
    }
    $languageLink = $hasLocale ? $localizedPath.($carry ? '?'.http_build_query($carry) : '') : '/'.$other;
    if (request()->is('account', 'account/login', 'account/login/code', 'account/register', 'account/forgot',
        'account/security', 'account/support', 'account/portal/*', 'admin', 'admin/*')) {
        $languageLink = $path.'?'.http_build_query(['lang' => $other] + $carry);
    }
    $headerAvatar = session()->has('account_epoch') && request()->user()?->email_verified_at
        && (int) request()->user()->session_epoch === session('account_epoch')
        && ! \App\Accounts\BrowserSessions::isRevoked(session()->getId())
        ? \Illuminate\Support\Facades\DB::table('profiles')->where('user_id', request()->user()->id)->value('avatar_key')
        : null;
@endphp
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <meta name="referrer" content="no-referrer">
    <title>@yield('title') · Vector Logistics</title>
    <link rel="icon" href="{{ \App\Support\PortalAssets::url('logo.svg') }}" type="image/svg+xml">
    <link rel="preload" href="{{ \App\Support\PortalAssets::url('inter.woff2') }}" as="font" type="font/woff2" crossorigin>
    <link rel="stylesheet" href="/online.css">
    <link rel="stylesheet" href="{{ \App\Support\PortalAssets::url('portal.css') }}">
    @stack('styles')
</head>
<body>
<a class="skip" href="#main">{{ $ru ? 'К содержимому' : 'Skip to content' }}</a>
<header class="site-header">
    <nav class="shell site-nav" aria-label="{{ $ru ? 'Разделы' : 'Sections' }}">
        <a class="brand" href="/{{ $siteLocale }}"><img src="{{ \App\Support\PortalAssets::url('logo.svg') }}" width="32" height="32" alt="">{{ $brand }}</a>
        <div class="nav-links">
            @if(config('online.features.news'))<a href="/{{ $siteLocale }}/news">@include('portal.icon', ['icon' => 'news']) {{ $ru ? 'Новости' : 'News' }}</a>@endif
            @if(config('online.features.help'))<a href="/{{ $siteLocale }}/help">@include('portal.icon', ['icon' => 'help']) {{ $ru ? 'Энциклопедия' : 'Encyclopedia' }}</a>@endif
            @if(config('online.features.forum'))
                <a class="header-forum" href="/{{ $siteLocale }}/forum">
                    @include('portal.icon', ['icon' => 'forum'])
                    {{ __('forum.name') }}
                </a>
            @endif
            @if(\App\Leaderboard\Leaderboard::enabled())
                <a class="header-leaderboard" href="/{{ $siteLocale }}/leaderboard" @if(request()->routeIs('leaderboard.*')) aria-current="true" @endif>
                    @include('portal.icon', ['icon' => 'leaderboard'])
                    {{ __('leaderboard.title') }}
                </a>
            @endif
            @if(config('online.features.accounts'))
                <a href="/account?lang={{ $siteLocale }}">
                    @if($headerAvatar)
                        @include('account.avatar', ['avatarKey' => $headerAvatar])
                    @else
                        @include('portal.icon', ['icon' => 'account'])
                    @endif
                    {{ session()->has('account_epoch') ? ($ru ? 'Кабинет' : 'Account') : ($ru ? 'Войти' : 'Sign in') }}
                </a>
            @endif
            <a class="lang-link" href="{{ $languageLink }}" hreflang="{{ $other }}"
                aria-label="{{ $languageAction }}" title="{{ $languageAction }}">
                @include('portal.locale-flag', ['locale' => $siteLocale])
            </a>
        </div>
    </nav>
</header>
<main id="main" class="@yield('wide', 'shell inner-page')" tabindex="-1">
    @if($errors->any())
        <ul class="error" tabindex="-1" data-focus-error role="alert">@foreach($errors->all() as $error)<li>{{ $error }}</li>@endforeach</ul>
    @endif
    @if(session('notice'))<p class="notice" role="status">{{ session('notice') }}</p>@endif
    @yield('body')
</main>
<footer class="site-footer">
    <div class="shell">
        <a class="brand" href="/{{ $siteLocale }}"><img src="{{ \App\Support\PortalAssets::url('logo.svg') }}" width="32" height="32" alt="">{{ $brand }}</a>
        <a href="/{{ $siteLocale }}/download">{{ $ru ? 'Скачать игру' : 'Download game' }}</a>
        <a href="/{{ $siteLocale }}/download#credits">{{ $ru ? 'Авторы и данные' : 'Credits and data' }}</a>
    </div>
</footer>
@if($errors->any())<script type="module" src="{{ \App\Support\PortalAssets::url('forms.js') }}"></script>@endif
@stack('scripts')
</body>
</html>
