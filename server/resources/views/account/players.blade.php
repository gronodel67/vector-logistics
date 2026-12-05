@extends('layout')
@php($ru = app()->getLocale() === 'ru')
@section('title', $ru ? 'Поиск игроков' : 'Find players')
@section('body')
<h1>{{ $ru ? 'Поиск игроков' : 'Find players' }}</h1>
@include('account.nav')
<form method="get" role="search" class="panel">
    <label>{{ $ru ? 'Имя или псевдоним' : 'Name or handle' }} <input name="q" minlength="3" maxlength="32" value="{{ request('q') }}" required></label>
    <button class="button primary">{{ $ru ? 'Найти' : 'Search' }}</button>
</form>
@if($items !== null)
    @forelse($items as $player)
        <article class="panel">
            <h2 class="player-identity">@include('account.avatar', ['avatarKey' => $player['avatarKey'], 'playerName' => $player['displayName']])<a href="/account/portal/profile/{{ $player['handle'] }}">{{ $player['displayName'] }}</a></h2>
            <p>{{ '@'.$player['handle'] }}</p>
            @include('account.action', ['url' => '/account/ops/friend-requests', 'fields' => ['handle' => $player['handle']], 'label' => $ru ? 'Отправить заявку' : 'Send friend request'])
        </article>
    @empty
        <p>{{ $ru ? 'Доступные игроки не найдены.' : 'No available players match the search.' }}</p>
    @endforelse
@endif
@endsection
@push('scripts')<script type="module" src="{{ \App\Support\PortalAssets::url('account.js') }}"></script>@endpush
