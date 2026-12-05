@extends('layout')
@section('title', __('leaderboard.title'))
@push('styles')
<link rel="stylesheet" href="{{ \App\Support\PortalAssets::url('leaderboard.css') }}">
@endpush
@section('body')
<div class="leaderboard">
    <a class="button" href="{{ $back }}">{{ __('leaderboard.back') }}</a>
    @if(!$enabled || !$identity || !$identity->email_verified_at)
        @include('leaderboard.gate')
    @elseif(!$data)
        <h1>{{ __('leaderboard.profileUnavailable') }}</h1>
    @else
        @php($player = $data['player'])
        <header class="leaderboard-profile">
            @include('leaderboard.avatar', ['large' => true])
            <div><h1>{{ $player['displayName'] }}</h1><p>{{ '@'.$player['handle'] }} · {{ __('leaderboard.'.$data['difficulty']) }}</p></div>
        </header>
        <h2>{{ __('leaderboard.stats') }}</h2>
        @if($metrics = $data['metrics'])
            @php($separator = app()->getLocale() === 'ru' ? ',' : '.')
            <dl class="leaderboard-metrics">
                <dt>{{ __('leaderboard.rank') }}</dt><dd>{{ $player['globalRank'] ?? '—' }}</dd>
                <dt>{{ __('leaderboard.wins') }}</dt><dd>{{ $metrics['wins'] }}</dd>
                <dt>{{ __('leaderboard.best') }}</dt><dd title="{{ $metrics['bestTicks'] }}">{{ __('leaderboard.days', ['days' => number_format(round($metrics['bestTicks'] / $data['dayTicks'], 1, PHP_ROUND_HALF_UP), 1, $separator, '')]) }}</dd>
                <dt>{{ __('leaderboard.delivered') }}</dt><dd>{{ $metrics['deliveredUnits'] }}</dd>
                @foreach($metrics['deliveriesByProduct'] as $product => $quantity)
                    <dt>{{ __('leaderboard.'.$product) }}</dt><dd>{{ $quantity }}</dd>
                @endforeach
                <dt>{{ __('leaderboard.revenue') }}</dt><dd>{{ number_format($metrics['deliveryRevenue'] / 100, 2, $separator, ' ') }}</dd>
            </dl>
        @else
            <p>{{ __('leaderboard.section_unranked') }}</p>
        @endif
        <nav class="leaderboard-tabs" aria-label="{{ __('leaderboard.player') }}">
            <a href="/account/profile/{{ $player['handle'] }}?lang={{ app()->getLocale() }}">{{ __('leaderboard.standardProfile') }}</a>
            @if($data['canSeeStatistics'])
                <a href="/account/statistics/{{ $player['profileId'] }}?lang={{ app()->getLocale() }}">{{ __('leaderboard.standardStatistics') }} · {{ __('leaderboard.summaries') }}</a>
            @endif
        </nav>
    @endif
</div>
@endsection
