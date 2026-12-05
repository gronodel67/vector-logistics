@extends('layout')
@section('title', __('leaderboard.title'))
@push('styles')
<link rel="stylesheet" href="{{ \App\Support\PortalAssets::url('leaderboard.css') }}">
@endpush
@section('body')
@php
    $link = fn ($changes = []) => $base.'?'.http_build_query(array_replace($query, $changes));
    $cursorParam = $guestTop ? 'publicCursor' : 'cursor';
    $locale = app()->getLocale();
    $number = fn ($value) => $value === null ? '—' : number_format($value, 0, '', $locale === 'ru' ? ' ' : ',');
    $days = fn ($ticks) => $ticks === null ? '—' : __('leaderboard.days', [
        'days' => number_format(round($ticks / $data['dayTicks'], 1, PHP_ROUND_HALF_UP), 1, $locale === 'ru' ? ',' : '.', ''),
    ]);
@endphp
<div class="leaderboard">
    <h1 id="ranking" tabindex="-1">{{ __('leaderboard.title') }}</h1>
    <nav class="leaderboard-tabs" aria-label="{{ __('leaderboard.title') }}">
        @foreach(['top', 'friends', 'global'] as $tab)
            <a href="{{ $link(['view' => $tab, 'section' => 'ranked', 'cursor' => null]) }}" @if($query['view'] === $tab) aria-current="page" @endif>{{ __('leaderboard.'.$tab) }}</a>
        @endforeach
    </nav>
    <form class="leaderboard-filter" method="get" action="{{ $base }}">
        <input type="hidden" name="view" value="{{ $query['view'] }}">
        <input type="hidden" name="section" value="{{ $query['section'] }}">
        <label for="leaderboard-difficulty">{{ __('leaderboard.difficulty') }}</label>
        <select id="leaderboard-difficulty" name="difficulty">
            @foreach(['easy', 'normal', 'hard'] as $level)
                <option value="{{ $level }}" @selected($query['difficulty'] === $level)>{{ __('leaderboard.'.$level) }}</option>
            @endforeach
        </select>
        <button>{{ __('leaderboard.apply') }}</button>
    </form>
    @if($data === null)
        @include('leaderboard.gate')
    @else
        @if($guestTop)
            <p>{{ __('leaderboard.guestScope') }}</p>
        @else
        <section class="leaderboard-me">
            <h2>{{ __('leaderboard.mine') }}</h2>
            @if($data['me']['globalRank'] !== null)
                <strong>{{ __('leaderboard.position', ['rank' => $number($data['me']['globalRank']), 'total' => $number($data['totalRanked'])]) }}</strong>
                <span>{{ __('leaderboard.wins') }} {{ $number($data['me']['metrics']['wins']) }}</span>
                <span>{{ __('leaderboard.delivered') }} {{ $number($data['me']['metrics']['deliveredUnits']) }}</span>
                <span>{{ __('leaderboard.best') }} {{ $days($data['me']['metrics']['bestTicks']) }}</span>
                <a href="{{ $link(['view' => 'global', 'section' => 'ranked', 'cursor' => null]) }}#my-row">{{ __('leaderboard.findMe') }}</a>
            @else
                <span>{{ __('leaderboard.'.$data['me']['state']) }}</span>
                @if($data['me']['metrics'])
                    <span>{{ __('leaderboard.wins') }} {{ $number($data['me']['metrics']['wins']) }}</span>
                @endif
                @if($data['me']['state'] === 'visibility_restricted')
                    <a href="/account?lang={{ $locale }}">{{ __('leaderboard.visibility') }}</a>
                @elseif($data['me']['state'] === 'opted_out')
                    <a href="#participation">{{ __('leaderboard.join') }}</a>
                @endif
            @endif
            @if($data['me']['state'] !== 'banned')
                <a href="{{ $base }}/challenges?difficulty={{ $query['difficulty'] }}">{{ __('leaderboard.challenges') }}</a>
            @endif
        </section>
        @endif
        @if($query['view'] === 'friends')
            <nav class="leaderboard-tabs" aria-label="{{ __('leaderboard.friends') }}">
                @foreach(['ranked', 'unranked'] as $section)
                    <a href="{{ $link(['section' => $section, 'cursor' => null]) }}" @if($query['section'] === $section) aria-current="page" @endif>{{ __('leaderboard.section_'.$section) }}</a>
                @endforeach
            </nav>
        @endif
        @if($data['cursorStale']) <p role="status">{{ __('leaderboard.updated') }}</p> @endif
        @if(!$data['rows'])
            <p role="status">{{ __('leaderboard.'.($guestTop ? 'guestEmpty' : 'empty')) }}</p>
        @else
            <div class="leaderboard-scroll" tabindex="0" role="region" aria-label="{{ __('leaderboard.'.$query['view']) }}">
            <table class="leaderboard-table" role="table" aria-label="{{ __('leaderboard.'.$query['view']) }}">
                <thead role="rowgroup"><tr role="row">
                    <th scope="col" role="columnheader">{{ __('leaderboard.'.($query['view'] === 'friends' ? 'friendRank' : 'rank')) }}</th>
                    <th scope="col" role="columnheader">{{ __('leaderboard.player') }}</th>
                    <th scope="col" role="columnheader">{{ __('leaderboard.wins') }}</th>
                    <th scope="col" role="columnheader" title="{{ __('leaderboard.units') }}">{{ __('leaderboard.delivered') }}</th>
                    <th scope="col" role="columnheader" title="{{ __('leaderboard.gameDays') }}">{{ __('leaderboard.best') }}</th>
                </tr></thead>
                <tbody role="rowgroup">
                @foreach($data['rows'] as $row)
                    <tr role="row" @class(['leaderboard-own' => $row['isMe'] ?? false])>
                        <td role="cell">{{ $number($row[$query['view'] === 'friends' ? 'friendsRank' : 'globalRank']) }}</td>
                        <td role="cell">
                            @if($guestTop)
                                <span class="leaderboard-player">{{ $row['displayName'] }}</span>
                            @else
                            <a class="leaderboard-player" id="player-{{ $row['profileId'] }}" href="{{ $base }}/players/{{ $row['handle'] }}?{{ http_build_query($query + ['row' => $row['profileId']]) }}">
                                @include('leaderboard.avatar', ['player' => $row])
                                {{ $row['displayName'] }}
                                @if($row['isMe']) <span id="my-row">{{ __('leaderboard.you') }}</span> @endif
                            </a>
                            @endif
                        </td>
                        <td role="cell"><span class="leaderboard-cell-label" aria-hidden="true">{{ __('leaderboard.wins') }}</span>{{ $number($row['metrics']['wins'] ?? null) }}</td>
                        <td role="cell"><span class="leaderboard-cell-label" aria-hidden="true">{{ __('leaderboard.delivered') }}</span>{{ $number($row['metrics']['deliveredUnits'] ?? null) }}</td>
                        <td role="cell" title="{{ $row['metrics']['bestTicks'] ?? '' }}"><span class="leaderboard-cell-label" aria-hidden="true">{{ __('leaderboard.best') }}</span>{{ $days($row['metrics']['bestTicks'] ?? null) }}</td>
                    </tr>
                @endforeach
                </tbody>
            </table>
            </div>
        @endif
        <nav class="leaderboard-tabs" aria-label="{{ __('leaderboard.pages') }}">
            @if($data['previousCursor']) <a href="{{ $link([$cursorParam => $data['previousCursor']]) }}">{{ __('leaderboard.previous') }}</a> @endif
            @if($data['nextCursor']) <a href="{{ $link([$cursorParam => $data['nextCursor']]) }}">{{ __('leaderboard.next') }}</a> @endif
            @if($query['view'] === 'friends') <a href="/account/friends?lang={{ $locale }}">{{ __('leaderboard.findFriends') }}</a> @endif
            @if($query['view'] === 'global' && $data['me']['globalRank'] === null) <a href="{{ $link(['view' => 'top']) }}">{{ __('leaderboard.top') }}</a> @endif
        </nav>
        @unless($guestTop)
        <details id="participation" @if($data['me']['state'] === 'opted_out' || session('leaderboard_guest_visibility_changed')) open @endif>
            <summary>{{ __('leaderboard.participation') }}</summary>
            <p>{{ __('leaderboard.consent') }}</p>
            @if($data['me']['state'] !== 'banned' || $canWithdraw)
                <form method="post" action="{{ $base }}/participation?{{ http_build_query(array_replace($query, ['cursor' => null])) }}">
                    @csrf
                    <button name="enabled" value="{{ $canWithdraw ? '0' : '1' }}">{{ __('leaderboard.'.($canWithdraw ? 'leave' : 'join')) }}</button>
                </form>
            @endif
            @if($canWithdraw && ($data['me']['state'] !== 'banned' || $guestPublishing))
                <h3>{{ __('leaderboard.guestTitle') }}</h3>
                <p>{{ __('leaderboard.guestConsent') }}</p>
                <form method="post" action="{{ $base }}/guest-visibility?{{ http_build_query(array_replace($query, ['cursor' => null])) }}">
                    @csrf
                    <button name="enabled" value="{{ $guestPublishing ? '0' : '1' }}">{{ __('leaderboard.'.($guestPublishing ? 'guestHide' : 'guestPublish')) }}</button>
                </form>
            @endif
        </details>
        @endunless
        <details><summary>{{ __('leaderboard.rules') }}</summary><p>{{ __('leaderboard.explain') }}</p></details>
    @endif
</div>
@endsection
@push('scripts')
<script type="module" src="{{ \App\Support\PortalAssets::url('leaderboard.js') }}"></script>
@endpush
