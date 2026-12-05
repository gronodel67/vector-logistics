@extends('forum.layout')
@section('title', __('forum.profile'))
@section('forum')
@include('forum.me-nav')
<div class="player-identity">
    @if($profile || $avatarKey)@include('account.avatar', ['avatarKey' => $avatarKey, 'playerName' => $profile?->display_name, 'large' => true])@endif
    <h1>{{ __('forum.profile') }}</h1>
</div>
<p><a href="/account?lang={{ app()->getLocale() }}#avatar">{{ __('profile.avatar') }}</a></p>
@if($profile)<p><a href="{{ route('forum.profile', ['handle' => $profile->handle]) }}">@ {{ $profile->handle }}</a></p>@endif
@if(config('online.features.forum_write'))
<form class="forum-panel forum-compose" method="post" action="{{ route('forum.save_profile') }}">
    @csrf
    @unless($profile)
    <label>{{ __('forum.handle') }} · a–z, 0–9, _<input name="handle" value="{{ old('handle') }}" required minlength="3" maxlength="24" autocomplete="nickname" pattern="[A-Za-z0-9_]{3,24}"></label>
    @endunless
    <label>{{ __('forum.display') }}<input name="display_name" required minlength="2" maxlength="80" value="{{ old('display_name', $profile?->display_name) }}"></label>
    <label>{{ __('forum.bio') }}<textarea name="bio" maxlength="240" rows="3">{{ old('bio', $profile?->bio) }}</textarea></label>
    @foreach(['auto_subscribe','notify_replies','notify_subscriptions'] as $pref)
        <input type="hidden" name="{{ $pref }}" value="0">
        <label class="forum-check"><input name="{{ $pref }}" type="checkbox" value="1" @checked(old($pref, $profile?->$pref ?? true))>{{ __('forum.'.$pref) }}</label>
    @endforeach
    <button class="primary">{{ __('forum.save') }}</button>
</form>
@endif
@if($profile)
<section class="forum-panel">
    <h2>{{ __('forum.titles') }}</h2>
    @if(config('online.features.forum_write'))
    <form method="post" action="{{ route('forum.select_title') }}" class="forum-actions">
        @csrf
        <label>{{ __('forum.selected_title') }}<select name="title">
            <option value="">{{ __('forum.remove') }}</option>
            @foreach($titles as $title)<option value="{{ $title->id }}" @selected($profile->selected_title === $title->id)>{{ $title->{app()->getLocale()} }}</option>@endforeach
        </select></label>
        <button>{{ __('forum.save') }}</button>
    </form>
    @endif
</section>
<section class="forum-panel">
    <h2>{{ __('forum.reputation') }} · {{ $profile->reputation }}</h2>
    <ul class="forum-flat">
    @foreach($ledger as $entry)
        <li><a href="{{ route('forum.post', ['id' => $entry->post_id]) }}">{{ __('forum.post') }}</a> · {{ sprintf('%+d', $entry->points) }} · {{ $entry->earned_on }}
        @if($entry->reason) <p>{{ $entry->reason }}</p> @endif</li>
    @endforeach
    </ul>
</section>
@endif
@endsection
