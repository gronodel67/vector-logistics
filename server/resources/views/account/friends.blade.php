@extends('layout')
@php
    $ru = app()->getLocale() === 'ru';
    $states = ['accepted' => $ru ? 'Друзья' : 'Friends', 'inbound' => $ru ? 'Входящие' : 'Incoming', 'outbound' => $ru ? 'Исходящие' : 'Outgoing'];
    $state = request('state', 'accepted');
@endphp
@section('title', $states['accepted'])
@section('body')
<h1>{{ $states['accepted'] }}</h1>
@include('account.nav')
<div class="panel">
    <nav class="tabs">@foreach($states as $key => $label)
        <a class="button {{ $state === $key ? 'selected' : '' }}" @if($state === $key) aria-current="true" @endif href="?state={{ $key }}">{{ $label }}</a>
    @endforeach</nav>
    @forelse($relations['items'] as $entry)
        <article>
            <h2 class="player-identity">@include('account.avatar', ['avatarKey' => $entry['player']['avatarKey'], 'playerName' => $entry['player']['displayName']])<a href="/account/portal/profile/{{ $entry['player']['handle'] }}">{{ $entry['player']['displayName'] }}</a></h2>
            <p>{{ '@'.$entry['player']['handle'] }}</p>
            @if($state === 'accepted')
                @include('account.action', ['url' => '/account/ops/friends/'.$entry['id'], 'method' => 'DELETE', 'label' => $ru ? 'Удалить из друзей' : 'Remove friend', 'next' => 'reload'])
            @else
                @foreach($state === 'inbound' ? ['accept' => $ru ? 'Принять' : 'Accept', 'decline' => $ru ? 'Отклонить' : 'Decline'] : ['cancel' => $ru ? 'Отменить' : 'Cancel'] as $action => $label)
                    @include('account.action', ['url' => '/account/ops/friend-requests/'.$entry['id'].'/'.$action, 'label' => $label, 'next' => 'reload'])
                @endforeach
            @endif
        </article>
    @empty
        <p>{{ $state === 'accepted' ? ($ru ? 'Друзей пока нет.' : 'No friends yet.') : ($ru ? 'Заявок нет.' : 'No requests.') }}</p>
    @endforelse
    @if($relations['nextCursor'])<a href="?{{ http_build_query(['state' => $state, 'cursor' => $relations['nextCursor']]) }}">{{ $ru ? 'Следующая страница' : 'Next page' }}</a>@endif
</div>
<section class="panel">
    <h2>{{ $ru ? 'Заблокированные' : 'Blocked players' }}</h2>
    @forelse($blocks as $blocked)
        <p class="player-identity">@include('account.avatar', ['avatarKey' => $blocked['avatarKey'], 'playerName' => $blocked['displayName']]){{ $blocked['displayName'] }} {{ '@'.$blocked['handle'] }}</p>
        @include('account.action', ['url' => '/account/ops/blocks/'.$blocked['id'], 'method' => 'DELETE', 'label' => $ru ? 'Снять блокировку' : 'Unblock', 'next' => 'reload'])
    @empty
        <p>{{ $ru ? 'Список пуст.' : 'No blocked players.' }}</p>
    @endforelse
</section>
@endsection
@push('scripts')<script type="module" src="{{ \App\Support\PortalAssets::url('account.js') }}"></script>@endpush
