@extends('layout')
@section('title', __('forum.name'))
@section('body')
<h1>{{ __('forum.name') }}</h1>
<p role="alert">{{ $message }}</p>
<p><a class="button" href="/{{ app()->getLocale() }}/forum">{{ __('forum.back') }}</a></p>
@if($status === 403)
<p><a href="/{{ app()->getLocale() }}/forum/rules">{{ __('forum.rules') }}</a> · <a href="/{{ app()->getLocale() }}/forum/me/sanctions">{{ __('forum.sanctions') }}</a></p>
@include('forum.support')
@endif
@endsection
