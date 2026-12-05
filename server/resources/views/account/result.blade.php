@extends('layout')
@php($title = $complete ? (app()->isLocale('ru') ? 'Готово' : 'Complete') : (app()->isLocale('ru') ? 'Ссылка недействительна' : 'Link expired'))
@section('title', $title)
@section('body')
<h1>{{ $title }}</h1>
<p>{{ app()->isLocale('ru') ? 'Продолжите в игре или в браузере.' : 'Continue in the game or in your browser.' }}</p>
<a class="button primary" href="/account/login?lang={{ app()->getLocale() }}">{{ app()->isLocale('ru') ? 'Перейти ко входу' : 'Go to sign in' }}</a>
@endsection
