@extends('layout')
@section('title', __('leaderboard.moderation.title'))
@section('body')
<h1>{{ __('leaderboard.moderation.title') }}</h1>
<p><a href="/admin/reports?lang={{ app()->getLocale() }}">{{ __('security.reports') }}</a></p>
<form class="form-grid" method="get" action="{{ route('leaderboard.moderation.index') }}">
    <input type="hidden" name="lang" value="{{ app()->getLocale() }}">
    <label for="leaderboard-handle">{{ __('leaderboard.moderation.handle') }}</label>
    <input id="leaderboard-handle" name="handle" value="{{ $handle }}" maxlength="24">
    <div>
        <button>{{ __('leaderboard.moderation.search') }}</button>
        @if($handle !== '') <a href="{{ route('leaderboard.moderation.index', ['lang' => app()->getLocale()]) }}">{{ __('leaderboard.moderation.active') }}</a> @endif
    </div>
</form>
@forelse($players as $player)
    <article class="panel">
        <h2>{{ $player->display_name }} <small>{{ '@'.$player->handle }}</small></h2>
        @if($player->reason !== null)
            <p><strong>{{ __('leaderboard.banned') }}</strong></p>
            <p>{{ $player->reason }}</p>
        @else
            <p>{{ __('leaderboard.moderation.effect') }}</p>
        @endif
        <form class="form-grid" method="post" action="{{ route('leaderboard.moderation.change', ['profile' => $player->id, 'lang' => app()->getLocale()]) }}">
            @csrf
            <label for="reason-{{ $player->id }}">{{ __('leaderboard.moderation.reason') }}</label>
            <input id="reason-{{ $player->id }}" name="reason" maxlength="160" required>
            <button name="action" value="{{ $player->reason === null ? 'ban' : 'lift' }}">
                {{ __('leaderboard.moderation.'.($player->reason === null ? 'ban' : 'lift')) }}
            </button>
        </form>
    </article>
@empty
    <p>{{ __('leaderboard.moderation.'.($handle === '' ? 'empty' : 'missing')) }}</p>
@endforelse
{{ $players->links('content.pagination') }}
@endsection
