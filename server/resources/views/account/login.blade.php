@extends('account.access')
@php($ru = app()->getLocale() === 'ru')
@section('title', $ru ? 'Вход' : 'Sign in')
@section('access-form')
<h1>{{ $ru ? 'Вход' : 'Sign in' }}</h1>
<p class="lede">{{ $ru ? 'Используйте тот же аккаунт, что и в игре.' : 'Use the same account as in the game.' }}</p>
<form method="post" action="/account/login?lang={{ app()->getLocale() }}" class="form-grid panel">
    @csrf
    @if(is_string(request('chapter')))
        <input type="hidden" name="chapter" value="{{ request('chapter') }}">
    @endif
    <label>{{ $ru ? 'Электронная почта' : 'Email' }} <input name="email" type="email" value="{{ old('email') }}" autocomplete="username" required></label>
    <label>{{ $ru ? 'Пароль' : 'Password' }} <input name="password" type="password" maxlength="128" autocomplete="current-password" required></label>
    <label class="check"><input type="checkbox" name="reserve" value="1" @checked(old('reserve'))> {{ __('security.use_backup') }}</label>
    <button class="button primary">{{ $ru ? 'Войти' : 'Sign in' }}</button>
</form>
<div class="actions"><a href="/account/register">{{ $ru ? 'Создать аккаунт' : 'Create account' }}</a><a href="/account/forgot">{{ $ru ? 'Восстановить пароль' : 'Recover password' }}</a><a href="/account/support">{{ __('security.support') }}</a></div>
@endsection
