@extends('layout')
@php($ru = app()->isLocale('ru'))
@section('title', $ru ? 'Вход в редакцию' : 'Editorial sign in')
@section('body')
<h1>{{ $ru ? 'Вход в редакцию' : 'Editorial sign in' }}</h1>
<form class="panel form-grid" method="post">
    @csrf
    <label>{{ $ru ? 'Почта' : 'Email' }} <input type="email" name="email" value="{{ old('email') }}" autocomplete="username" required></label>
    <label>{{ $ru ? 'Пароль' : 'Password' }} <input type="password" name="password" autocomplete="current-password" maxlength="128" required></label>
    <label>{{ $ru ? 'Одноразовый код' : 'One-time code' }} <input name="otp" inputmode="numeric" autocomplete="one-time-code" pattern="[0-9]{6}" required></label>
    <button class="button primary">{{ $ru ? 'Войти' : 'Sign in' }}</button>
</form>
@endsection
