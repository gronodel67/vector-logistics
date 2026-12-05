@extends('layout')
@php
    $ru = $locale === 'ru';
    $title = $kind === 'help' ? ($ru ? 'Энциклопедия' : 'Encyclopedia') : ($ru ? 'Новости' : 'News');
@endphp
@section('title', $title)
@section('body')
<h1>{{ $title }}</h1>
@if($kind === 'help')<p><a class="button" href="/{{ $locale }}/help/first-contract">{{ $ru ? 'Первый контракт' : 'Your first contract' }}</a></p>@endif
<form method="get" role="search" class="filters panel">
    <label for="q">{{ $locale === 'ru' ? 'Поиск' : 'Search' }}</label>
    <input id="q" name="q" value="{{ $text }}" minlength="2" maxlength="100">
    <label>{{ $ru ? 'Раздел' : 'Category' }} <select name="category">
        <option value="">{{ $ru ? 'Все разделы' : 'All categories' }}</option>
        @foreach($categories as $category)<option value="{{ $category }}" @selected(request('category') === $category)>{{ __("portal.category.$category") }}</option>@endforeach
    </select></label>
    @if($kind === 'help')
    <label>{{ $ru ? 'Правила' : 'Ruleset' }} <select name="ruleset">
        @foreach(config('online.rulesets') as $rules)<option @selected(request('ruleset', 'm4.1') === $rules)>{{ $rules }}</option>@endforeach
    </select></label>
    <label>Build ID <input name="build" maxlength="90" value="{{ request('build') }}"></label>
    @endif
    <button class="button primary">{{ $ru ? 'Найти' : 'Find' }}</button>
</form>
<div class="catalog-grid">
@forelse($items as $item)
    <article class="panel">
        @if($item['cover'])<img src="{{ route('content.media', $item['cover']['mediaId']) }}" alt="{{ $item['cover']['alt'] }}" loading="lazy">@endif
        <p class="eyebrow">{{ __("portal.category.{$item['category']}") }}</p>
        <h2><a href="{{ route('content.detail', ['locale' => $locale, 'kind' => $kind, 'key' => $item['key']]) }}">{{ $item['title'] }}</a></h2>
        <time datetime="{{ $item['publishedAt'] }}">{{ substr($item['publishedAt'], 0, 10) }}</time>
        <p>{{ $item['summary'] }}</p>
    </article>
@empty
    <p>{{ $ru ? 'Материалы не найдены.' : 'No materials found.' }} <a href="{{ url()->current() }}">{{ $ru ? 'Сбросить фильтры' : 'Clear filters' }}</a></p>
@endforelse
</div>
{{ $items->links('content.pagination') }}
@endsection
