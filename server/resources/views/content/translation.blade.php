@extends('layout')
@php($ru = app()->isLocale('ru'))
@section('title', $ru ? 'Перевод недоступен' : 'Translation unavailable')
@section('body')
<h1>{{ $ru ? 'Перевод недоступен' : 'Translation unavailable' }}</h1>
<a class="button" href="{{ route('content.detail', ['locale' => $fallback, 'kind' => $kind, 'key' => $key] + $input) }}">{{ $ru ? 'Читать по-английски' : 'Read in Russian' }}</a>
@endsection
