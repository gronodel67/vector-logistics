@extends('layout')
@php
    $ru = app()->getLocale() === 'ru';
    $profile = $account['profile'];
@endphp
@section('title', $ru ? 'Кабинет' : 'Account')
@section('body')
<h1>{{ $ru ? 'Кабинет' : 'Account' }}</h1>
@if($account['verified'])
    @include('account.nav')
    <p><a class="button" href="/account/security">{{ __('security.title') }}</a></p>
@else
    <div class="notice">
        <p>{{ $ru ? 'Подтвердите адрес, чтобы открыть онлайн-сервисы.' : 'Verify your email address to access online services.' }}</p>
        <form method="post" action="/account/resend">@csrf<button class="button">{{ $ru ? 'Повторить письмо' : 'Resend email' }}</button></form>
    </div>
@endif
<div class="panel">
    <div class="player-identity">
        @if($profile)@include('account.avatar', ['avatarKey' => $profile['avatarKey'], 'playerName' => $profile['displayName']])@endif
        <h2>{{ $profile['displayName'] ?? '' }}</h2>
    </div>
    @if($profile)<p>{{ '@'.$profile['handle'] }}</p>@endif
    <p>{{ $account['email'] }}</p>
    @if($account['verified'] && $profile && config('online.features.social'))
        <a href="/account/portal/profile/{{ $profile['handle'] }}">{{ $ru ? 'Открыть стену' : 'Open your wall' }}</a>
        <form method="post" class="form-grid" data-operation="PATCH" action="/account/ops/profile">
            @csrf
            <label>{{ $ru ? 'Имя игрока' : 'Display name' }} <input name="displayName" maxlength="32" value="{{ $profile['displayName'] }}" required></label>
            <label>{{ $ru ? 'Описание' : 'Bio' }} <textarea name="bio" maxlength="160">{{ $profile['bio'] }}</textarea></label>
            @foreach(['profileVisibility' => [$ru ? 'Профиль виден' : 'Profile visibility', ['private' => $ru ? 'Только мне' : 'Only me', 'friends' => $ru ? 'Друзьям' : 'Friends', 'players' => $ru ? 'Игрокам' : 'Players']],
                'statisticsVisibility' => [$ru ? 'Статистика видна' : 'Statistics visibility', ['private' => $ru ? 'Только мне' : 'Only me', 'friends' => $ru ? 'Друзьям' : 'Friends', 'players' => $ru ? 'Игрокам' : 'Players']],
                'commentAccess' => [$ru ? 'Запись на стене' : 'Wall posting', ['owner' => $ru ? 'Только я' : 'Only me', 'friends' => $ru ? 'Друзья' : 'Friends']]] as $field => [$label, $options])
                <label>{{ $label }} <select name="{{ $field }}">@foreach($options as $value => $option)<option value="{{ $value }}" @selected($profile[$field] === $value)>{{ $option }}</option>@endforeach</select></label>
            @endforeach
            <label class="check"><input name="searchable" type="checkbox" @checked($profile['searchable'])> {{ $ru ? 'Разрешить поиск' : 'Allow player search' }}</label>
            <button class="button primary">{{ $ru ? 'Сохранить профиль' : 'Save profile' }}</button><p class="operation-status" role="status" tabindex="-1"></p>
        </form>
    @endif
</div>
@if($account['verified'] && $profile)@include('account.profile-details')@endif
@if($heatmap)@include('account.activity')@endif
@include('account.devices')
<section class="panel">
    <h2>{{ $ru ? 'Мои данные' : 'My data' }}</h2>
    <details>
        <summary>{{ $ru ? 'Экспорт данных' : 'Export data' }}</summary>
        <form class="form-grid" method="post" action="/account/export">
            @csrf
            <label>{{ $ru ? 'Пароль' : 'Password' }} <input name="password" type="password" autocomplete="current-password" maxlength="128" required></label>
            <button class="button">{{ $ru ? 'Скачать JSON' : 'Download JSON' }}</button>
        </form>
    </details>
    <details>
        <summary>{{ $ru ? 'Закрыть аккаунт' : 'Close account' }}</summary>
        <form class="form-grid" method="post" action="/account/close">
            @csrf
            <label>{{ $ru ? 'Пароль' : 'Password' }} <input name="password" type="password" autocomplete="current-password" required></label>
            <label class="check"><input type="checkbox" name="confirm" value="1" required> {{ $ru ? 'Закрыть аккаунт и отозвать сеансы' : 'Close the account and revoke sessions' }}</label>
            <button class="button">{{ $ru ? 'Закрыть аккаунт' : 'Close account' }}</button>
        </form>
    </details>
</section>
<form method="post" action="/account/logout">@csrf<button class="button">{{ $ru ? 'Выйти' : 'Sign out' }}</button></form>
@endsection
@push('scripts')
    <script type="module" src="{{ \App\Support\PortalAssets::url('account.js') }}"></script>
@endpush
