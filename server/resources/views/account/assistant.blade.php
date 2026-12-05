@extends('layout')
@php($ru = app()->getLocale() === 'ru')
@section('title', $ru ? 'Помощник' : 'Assistant')
@section('body')
<h1>{{ $ru ? 'Помощник' : 'Assistant' }}</h1>
@include('account.nav')
<p><a href="/{{ app()->getLocale() }}/help">{{ $ru ? 'Поиск по энциклопедии' : 'Search the encyclopedia' }}</a></p>
@unless($configured)<p class="notice">{{ $ru ? 'Сейчас доступен подбор статей.' : 'Article suggestions are currently available.' }}</p>@endunless
@include('account.assistant-form', ['ruleset' => 'm4.1'])
@endsection
