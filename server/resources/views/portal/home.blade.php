@extends('layout')
@php
    $locale = app()->getLocale();
    $ru = $locale === 'ru';
    $steps = [
        ['production', 'Производство', 'Production', 'Завод выпускает собственную сталь. Грузовик забирает партию для отправки на станцию.', 'The steelworks produces steel. A truck collects the shipment for the station.', 'production'],
        ['station', 'Станция', 'Station', 'На станции А сталь перегружают на поезд. Состав везёт партию по рельсам до станции Б.', 'At station A, the shipment moves onto a train. The train carries it by rail to station B.', 'rail-network'],
        ['delivery', 'Доставка', 'Delivery', 'На станции Б сталь снова грузят на машину. Последний рейс доставляет её на въезд для контракта.', 'At station B, the steel goes back onto a truck. The final leg takes it to the gate for the contract.', 'first-contract'],
    ];
    $gallery = [
        ['train', 'Состав на тяговом пути', 'Train on the siding'],
        ['station', 'Грузовая станция', 'Freight station'],
        ['bridge', 'Железнодорожный мост', 'Railway bridge'],
    ];
@endphp
@section('title', $ru ? 'Вектор Логистики' : 'Vector Logistics')
@section('wide', 'portal-wide')
@section('body')
<section class="hero">
    <picture class="hero-art">
        <source media="(max-width: 720px)" srcset="{{ \App\Support\PortalAssets::url('harbor-mobile.webp') }}">
        <img src="{{ \App\Support\PortalAssets::url('harbor.webp') }}" width="1390" height="970" alt="{{ $ru ? 'Оранжевый портальный кран над причалом, баржа и контейнеры' : 'Orange gantry crane over a quay, a barge and containers' }}" fetchpriority="high">
    </picture>
    <div class="hero-copy shell">
        <p class="eyebrow">{{ $ru ? 'Экономическая стратегия для ПК' : 'Economic strategy for PC' }}</p>
        <h1>{{ $ru ? 'Постройте цепочку поставок' : 'Build a working supply chain' }}</h1>
        <p>{{ $ru ? 'Свяжите предприятия, наладьте перевозки и выполните мегаконтракт.' : 'Connect industry, organize freight, and complete the megacontract.' }}</p>
        <div class="actions">
            <a class="button primary" href="/{{ $locale }}/download">@include('portal.icon', ['icon' => 'download']) {{ $ru ? 'Скачать игру' : 'Download game' }}</a>
            <a class="button" href="#cargo-route">@include('portal.icon', ['icon' => 'route']) {{ $ru ? 'Проследить маршрут' : 'Trace the route' }}</a>
        </div>
    </div>
</section>
<section id="cargo-route" class="shell section" data-route>
    <div class="section-title">
        <div><p class="eyebrow">{{ $ru ? 'От завода до контракта' : 'From plant to contract' }}</p><h2>{{ $ru ? 'Маршрут груза' : 'The cargo route' }}</h2></div>
        <p>{{ $ru ? 'Проследите, как одна партия стали проходит через дорожную и железнодорожную сеть.' : 'Follow one batch of steel through the road and rail network.' }}</p>
    </div>
    <div class="route-steps" aria-label="{{ $ru ? 'Этапы маршрута' : 'Route stages' }}">
        @foreach($steps as [$id, $titleRu, $titleEn])
            <a class="route-step" href="#step-{{ $id }}" data-step="{{ $loop->index }}" id="tab-{{ $id }}">@include('portal.icon', ['icon' => $id]) {{ $ru ? $titleRu : $titleEn }}</a>
        @endforeach
    </div>
    <div class="route-grid">
        <div class="route-scene" aria-hidden="true">
            <img data-lazy-src="{{ \App\Support\PortalAssets::url('load.webp') }}" alt="" width="960" height="600">
            <noscript><img src="{{ \App\Support\PortalAssets::url('load.webp') }}" alt="" width="960" height="600" loading="lazy"></noscript>
            <svg viewBox="0 0 720 320" preserveAspectRatio="xMidYMid meet" class="route-map">
                {{-- M1 cells projected with x'=113+27x+17(y-16), y'=228-5x-25(y-16). --}}
                <path class="route-road" d="M113 228 599 138"/>
                <path class="route-track" d="M228 163 262 113 478 73 444 123M370 93 404 43"/>
                <path class="route-track-ties" d="M228 163 262 113 478 73 444 123M370 93 404 43"/>
                <path class="route-base" d="M616 113 599 138 194 213 211 188 228 163 262 113 478 73 444 123 427 148 410 173 113 228"/>
                <path data-station-path d="M616 113 599 138 194 213 211 188" fill="none" stroke="none"/>
                <path class="route-line" data-line pathLength="1" d="M616 113 599 138 194 213 211 188 228 163 262 113 478 73 444 123 427 148 410 173 113 228"/>
                <g class="route-markers">
                    <circle data-marker cx="616" cy="113" r="12"/><circle data-marker cx="211" cy="188" r="12"/><circle data-marker cx="113" cy="228" r="12"/>
                    <circle cx="427" cy="148" r="6" fill="#14212b" stroke="#bed0d6" stroke-width="2"/>
                    <circle data-cargo cx="616" cy="113" r="4" fill="#e6e9e5"/>
                </g>
                <g class="route-labels" fill="#e6e9e5" font-size="16" font-family="Inter, sans-serif">
                    <text x="616" y="84" text-anchor="middle">{{ $ru ? 'Завод' : 'Steelworks' }}</text>
                    <text x="178" y="160" text-anchor="middle">{{ $ru ? 'Станция А' : 'Station A' }}</text>
                    <text x="442" y="191" text-anchor="middle">{{ $ru ? 'Станция Б' : 'Station B' }}</text>
                    <text x="113" y="265" text-anchor="middle">{{ $ru ? 'Въезд' : 'Gate' }}</text>
                </g>
            </svg>
        </div>
        <div class="route-detail">
            @foreach($steps as [$id, $titleRu, $titleEn, $bodyRu, $bodyEn, $key])
                <article id="step-{{ $id }}" data-panel="{{ $loop->index }}">
                    @include('portal.icon', ['icon' => $id])
                    <h3>{{ $ru ? $titleRu : $titleEn }}</h3>
                    <p>{{ $ru ? $bodyRu : $bodyEn }}</p>
                    <a href="/{{ $locale }}/help/{{ $key }}">{{ $ru ? 'Открыть справку' : 'Read the guide' }}</a>
                    @if($loop->last)<a class="button primary" href="/{{ $locale }}/download">{{ $ru ? 'Скачать игру' : 'Download game' }}</a>@endif
                </article>
            @endforeach
        </div>
    </div>
    <p class="route-caption">{{ $ru ? 'Схема дорог и путей сценария M1.' : 'Road and rail layout from the M1 scenario.' }}</p>
</section>
<section class="shell section">
    <div class="section-title">
        <div><p class="eyebrow">{{ $ru ? 'Игровые кадры' : 'In-game captures' }}</p><h2>{{ $ru ? 'Транспортная сеть' : 'The transport network' }}</h2></div>
        <p>{{ $ru ? 'Станции, составы и переходы из инженерного Player.' : 'Stations, trains, and crossings captured in an engineering Player build.' }}</p>
    </div>
    <div class="gallery">
        @foreach($gallery as [$name, $captionRu, $captionEn])
            <figure>
                <a href="{{ \App\Support\PortalAssets::url($name.'.webp') }}" data-gallery aria-label="{{ $ru ? $captionRu : $captionEn }}">
                    <img width="960" height="600" data-lazy-src="{{ \App\Support\PortalAssets::url($name.'.webp') }}" alt="{{ $ru ? $captionRu : $captionEn }}">
                    <noscript><img width="960" height="600" src="{{ \App\Support\PortalAssets::url($name.'.webp') }}" alt="{{ $ru ? $captionRu : $captionEn }}" loading="lazy"></noscript>
                </a>
                <figcaption>{{ $ru ? $captionRu : $captionEn }}<small>m1.20261105.1-network</small></figcaption>
            </figure>
        @endforeach
    </div>
    <dialog data-gallery-dialog aria-label="{{ $ru ? 'Игровой кадр' : 'Game capture' }}">
        <form method="dialog"><button class="button">{{ $ru ? 'Закрыть' : 'Close' }}</button></form>
        <img width="960" height="600" alt="">
    </dialog>
</section>
<section class="shell section home-links">
    <div class="panel">
        <h2>{{ $ru ? 'Первый контракт' : 'Your first contract' }}</h2>
        <p>{{ $ru ? 'Играйте локально. Аккаунт нужен для облачных слотов и других онлайн-сервисов.' : 'Play locally. An account is required for cloud saves and other online services.' }}</p>
        <div class="actions">
            <a class="button" href="/{{ $locale }}/help/first-contract">{{ $ru ? 'Начать контракт' : 'Start a contract' }}</a>
            <a href="/{{ $locale }}/download#requirements">{{ $ru ? 'Системные требования' : 'System requirements' }}</a>
        </div>
    </div>
    @if($news->isNotEmpty())
    <div class="panel">
        <h2>{{ $ru ? 'Последние новости' : 'Latest news' }}</h2>
        <ul class="news-links">@foreach($news as $item)
            <li><a href="/{{ $locale }}/news/{{ $item['key'] }}">{{ $item['title'] }}</a> <time datetime="{{ $item['publishedAt'] }}">{{ substr($item['publishedAt'], 0, 10) }}</time></li>
        @endforeach</ul>
    </div>
    @endif
</section>
@endsection
@push('scripts')
    <script type="module" src="{{ \App\Support\PortalAssets::url('home.js') }}"></script>
@endpush
