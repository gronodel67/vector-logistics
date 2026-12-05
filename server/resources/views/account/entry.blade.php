@extends('account.access')
@php
    $ru = app()->getLocale() === 'ru';
    $register = $purpose === 'register';
    $title = $register ? ($ru ? 'Регистрация' : 'Create account') : ($ru ? 'Восстановление пароля' : 'Recover password');
@endphp
@section('title', $title)
@section('access-form')
<h1>{{ $title }}</h1>
<form class="form-grid panel" method="post" action="/account/{{ $purpose }}">
    @csrf
    <label>{{ $ru ? 'Электронная почта' : 'Email' }} <input name="email" type="email" maxlength="254" value="{{ old('email') }}" autocomplete="email" required></label>
    @if($register)
        <label>{{ $ru ? 'Имя игрока' : 'Display name' }} <input name="displayName" maxlength="32" value="{{ old('displayName') }}" required></label>
        <label>{{ $ru ? 'Псевдоним' : 'Handle' }} <input name="handle" pattern="[A-Za-z0-9_]{3,24}" maxlength="24" autocomplete="username" value="{{ old('handle') }}" required></label>
        <label>{{ $ru ? 'Пароль' : 'Password' }} <input name="password" type="password" minlength="12" maxlength="128" autocomplete="new-password" aria-describedby="password-hint" required></label>
        <p class="field-hint" id="password-hint">{{ __('profile.password_hint') }}</p>
        <div class="password-strength" data-password-strength data-low="{{ __('profile.low') }}" data-medium="{{ __('profile.medium') }}" data-strong="{{ __('profile.strong') }}" hidden>
            <span id="password-strength-label">{{ __('profile.strength') }}</span>
            <meter min="0" max="3" low="2" high="3" optimum="3" value="0" aria-labelledby="password-strength-label"></meter>
            <output aria-live="polite"></output>
        </div>
    @endif
    @unless($register)
        <label class="check"><input type="checkbox" name="reserve" value="1"> {{ __('security.use_backup') }}</label>
    @endunless
    <button class="button primary">{{ $register ? ($ru ? 'Создать аккаунт' : 'Create account') : ($ru ? 'Отправить письмо' : 'Send email') }}</button>
</form>
<a href="/account/login">{{ $ru ? 'Вернуться ко входу' : 'Back to sign in' }}</a>
@unless($register)<p><a href="/account/support">{{ __('security.support') }}</a></p>@endunless
@endsection
@if($register)
@push('scripts')<script type="module" src="{{ \App\Support\PortalAssets::url('account.js') }}"></script>@endpush
@endif
