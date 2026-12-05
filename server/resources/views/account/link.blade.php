@extends('layout')
@php($title = $purpose === 'verify' ? ($locale === 'ru' ? 'Подтверждение почты' : 'Confirm your email') : ($locale === 'ru' ? 'Новый пароль' : 'New password'))
@section('title', $title)
@section('body')
<h1>{{ $title }}</h1>
<form method="post" action="/account/{{ $purpose }}">
    @csrf
    <input type="hidden" name="token" value="{{ $token }}">
    <input type="hidden" name="locale" value="{{ $locale }}">
    @if($purpose === 'reset')
        <label>{{ $locale === 'ru' ? 'Пароль' : 'Password' }} <input type="password" name="password" autocomplete="new-password" minlength="12" maxlength="128" required></label>
        <label>{{ $locale === 'ru' ? 'Повторите пароль' : 'Repeat password' }} <input type="password" name="password_confirmation" autocomplete="new-password" minlength="12" maxlength="128" required></label>
    @endif
    <button>{{ $locale === 'ru' ? 'Подтвердить' : 'Confirm' }}</button>
</form>
@endsection
