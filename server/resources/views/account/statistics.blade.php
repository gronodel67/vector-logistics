@extends('layout')
@php
    $ru = app()->getLocale() === 'ru';
    $owner = array_key_exists('items', $report);
    $title = $owner ? ($ru ? 'Моя статистика' : 'Your statistics') : ($ru ? 'Статистика игрока' : 'Player statistics');
    $unknown = $ru ? 'Нет данных' : 'No data';
    $outcomes = ['won' => $ru ? 'Победы' : 'Wins', 'lost' => $ru ? 'Поражения' : 'Losses', 'unknown' => $ru ? 'Неизвестно' : 'Unknown'];
    $difficulty = ['easy' => $ru ? 'Лёгкая' : 'Easy', 'normal' => $ru ? 'Обычная' : 'Normal', 'hard' => $ru ? 'Сложная' : 'Hard'];
    $mode = ['solo' => $ru ? 'Одиночный' : 'Solo', 'rival' => $ru ? 'Соперник' : 'Rival'];
    $filters = [
        'days' => [$ru ? 'Период' : 'Period', [7 => $ru ? '7 дней' : '7 days', 30 => $ru ? '30 дней' : '30 days', 90 => $ru ? '90 дней' : '90 days']],
        'interval' => [$ru ? 'Интервал' : 'Interval', ['day' => $ru ? 'День' : 'Day', 'week' => $ru ? 'Неделя' : 'Week']],
        'difficulty' => [$ru ? 'Сложность' : 'Difficulty', $difficulty],
        'outcome' => [$ru ? 'Исход' : 'Outcome', $outcomes],
        'mode' => [$ru ? 'Режим' : 'Mode', $mode],
    ];
@endphp
@section('title', $title)
@section('body')
<h1>{{ $title }}</h1>
@include('account.nav')
<p>{{ $ru ? 'По сводкам игры' : 'From game summaries' }} · <time datetime="{{ $report['asOf'] }}">{{ $report['asOf'] }}</time></p>
<form class="panel filters" method="get">
    @foreach($filters as $field => [$label, $options])
        <label>{{ $label }} <select name="{{ $field }}">
            @if($field !== 'interval')<option value="">{{ $ru ? 'Все' : 'All' }}</option>@endif
            @foreach($options as $value => $option)<option value="{{ $value }}" @selected((string) request($field) === (string) $value)>{{ $option }}</option>@endforeach
        </select></label>
    @endforeach
    @foreach(['from' => [$ru ? 'От' : 'From', 'date'], 'to' => [$ru ? 'До' : 'To', 'date'], 'timezone' => [$ru ? 'Пояс IANA' : 'IANA time zone', 'text'], 'scenario' => [$ru ? 'Сценарий' : 'Scenario', 'text'], 'cargo' => [$ru ? 'Груз' : 'Cargo', 'text']] + ($owner ? ['q' => [$ru ? 'Название или seed' : 'Name or seed', 'search']] : []) as $field => [$label, $type])
        <label>{{ $label }} <input name="{{ $field }}" type="{{ $type }}" value="{{ request($field, $field === 'timezone' ? $report['timezone'] : '') }}"></label>
    @endforeach
    <button class="button primary">{{ $ru ? 'Применить' : 'Apply' }}</button>
    <a class="button" href="{{ url()->current() }}">{{ $ru ? 'Сбросить' : 'Reset' }}</a>
</form>
@if($report['contracts'] === 0)
    <p class="notice">{{ $filtered ? ($ru ? 'Совпадений нет.' : 'No matching contracts.') : ($ru ? 'Сводок пока нет.' : 'No summaries yet.') }}
    @if(!$filtered && $owner)<a href="/{{ app()->getLocale() }}/help/contract-results">{{ $ru ? 'Отправка из игры' : 'Sharing from the game' }}</a>@endif</p>
@endif
<dl class="kpi">
    @foreach([
        [$ru ? 'Контракты' : 'Contracts', $report['contracts']],
        [$ru ? 'Доля побед' : 'Win rate', $report['winRate'] === null ? $unknown : round($report['winRate'] * 100, 1).'%'],
        [$ru ? 'Медиана игровых дней' : 'Median simulation days', $report['medianDays'] ?? $unknown],
        [$ru ? 'Медиана тактов' : 'Median ticks', $report['medianTicks'] ?? $unknown],
    ] as [$label, $value])
        <div class="panel"><dt>{{ $label }}</dt><dd>{{ $value }}</dd></div>
    @endforeach
</dl>
<div class="stat-charts">
<section class="panel">
    <h2>{{ $ru ? 'Исходы по времени' : 'Outcomes over time' }}</h2>
    <p>{{ $outcomes['won'] }} {{ $report['won'] }} · {{ $outcomes['lost'] }} {{ $report['lost'] }} · {{ $outcomes['unknown'] }} {{ $report['contracts'] - $report['won'] - $report['lost'] }}</p>
    @if($report['outcomes'])<div class="chart"><canvas data-chart="outcomes" aria-hidden="true"></canvas></div>@endif
    <div class="table-wrap" tabindex="0">
    <table id="outcomes"><thead><tr><th scope="col">{{ $ru ? 'Период' : 'Period' }}</th>@foreach($outcomes as $label)<th scope="col">{{ $label }}</th>@endforeach</tr></thead>
    <tbody>@foreach($report['outcomes'] as $row)<tr><th scope="row">{{ $row['period'] }}</th><td>{{ $row['won'] }}</td><td>{{ $row['lost'] }}</td><td>{{ $row['unknown'] }}</td></tr>@endforeach</tbody></table>
    </div>
</section>
<section class="panel">
    <h2>{{ $ru ? 'Доставлено' : 'Delivered cargo' }}</h2>
    @if($report['delivery'])<div class="chart"><canvas data-chart="delivery" aria-hidden="true"></canvas></div>@else<p>{{ $unknown }}</p>@endif
    <div class="table-wrap" tabindex="0">
    <table id="delivery"><thead><tr><th scope="col">{{ $ru ? 'Груз' : 'Cargo' }}</th><th scope="col">{{ $ru ? 'Игровые единицы' : 'Game units' }}</th></tr></thead>
    <tbody>@foreach($report['delivery'] as $row)<tr><th scope="row">{{ $row['kind'] }}</th><td>{{ $row['quantity'] }}</td></tr>@endforeach</tbody></table>
    </div>
</section>
</div>
<section class="panel">
    <h2>{{ $ru ? 'Финансы' : 'Finances' }}</h2>
    <p>{{ $ru ? 'Суммы сгруппированы по версии правил.' : 'Amounts are grouped by ruleset.' }}</p>
    <div class="table-wrap" tabindex="0"><table><thead><tr>
        <th scope="col">{{ $ru ? 'Правила' : 'Ruleset' }}</th><th scope="col">{{ $ru ? 'Средний остаток' : 'Average balance' }}</th><th scope="col">{{ $ru ? 'Доход от поставок' : 'Delivery revenue' }}</th><th scope="col">{{ $ru ? 'Единица' : 'Unit' }}</th>
    </tr></thead><tbody>@foreach($report['finance'] as $row)<tr><th scope="row">{{ $row['ruleset'] }}</th><td>{{ $row['average_cash'] ?? $unknown }}</td><td>{{ $row['delivery_revenue'] ?? $unknown }}</td><td>{{ $row['unit'] }}</td></tr>@endforeach</tbody></table></div>
</section>
@if($owner)
<section class="panel" id="history">
    <h2>{{ $ru ? 'История контрактов' : 'Contract history' }}</h2>
    <div class="table-wrap" tabindex="0"><table><thead><tr>
        <th scope="col">{{ $ru ? 'Дата учёта' : 'Report date' }}</th><th scope="col">{{ $ru ? 'Контракт' : 'Contract' }}</th><th scope="col">{{ $ru ? 'Исход' : 'Outcome' }}</th><th scope="col">{{ $ru ? 'Сложность' : 'Difficulty' }}</th><th scope="col">Seed</th>
    </tr></thead><tbody>@foreach($report['items'] as $row)
        @php($run = $row['summary'])
        <tr><td>{{ $row['effectiveLocalDate'] }}</td><th scope="row">{{ $run['displayName'] ?? $run['scenario'] ?? $run['presetId'] }}</th><td>{{ $outcomes[$run['result']] ?? $unknown }}</td><td>{{ $difficulty[$run['difficulty'] ?? ''] ?? $unknown }}</td><td>{{ $run['seed'] ?? $unknown }}</td></tr>
    @endforeach</tbody></table></div>
    @if($report['nextCursor'])<a href="?{{ http_build_query(['asOf' => $report['asOf'], 'cursor' => $report['nextCursor']] + request()->except(['asOf', 'cursor'])) }}#history">{{ $ru ? 'Следующая страница' : 'Next page' }}</a>@endif
</section>
@endif
@endsection
@if($report['delivery'] || $report['outcomes'])
    @push('scripts')<script type="module" src="{{ \App\Support\PortalAssets::url('statistics.js') }}"></script>@endpush
@endif
