@extends('layout')
@php
    $locale = app()->getLocale();
    $ru = $locale === 'ru';
    $headings = array_filter($document['blocks'], fn ($block) => $block['type'] === 'heading');
    $contentUrl = route('content.detail', ['locale' => $document['locale'], 'kind' => $document['kind'], 'key' => $document['key']]);
@endphp
@section('title', $document['title'])
@if(!empty($book))
    @section('wide', 'shell inner-page book-page')
@endif
@section('body')
@if(!empty($book))
    <div class="book-layout">
        @include('content.book-navigation')
        <div class="book-reading">
@elseif(!$preview)
    <nav aria-label="{{ $ru ? 'Путь' : 'Breadcrumb' }}">
        <a href="/{{ $locale }}/{{ $document['kind'] }}">{{ $document['kind'] === 'help' ? ($ru ? 'Энциклопедия' : 'Encyclopedia') : ($ru ? 'Новости' : 'News') }}</a>
        <span>{{ __("portal.category.{$document['category']}") }}</span>
    </nav>
@endif
@if($preview)
    <p class="notice">{{ $ru ? 'Предварительный просмотр' : 'Revision preview' }} #{{ $revision }} · {{ strtoupper($document['locale']) }} · <a href="{{ $contentUrl }}">{{ $contentUrl }}</a></p>
    @if(\App\Content\MarkdownBlocks::containsUnsupportedLink($document['blocks']))
        <p class="notice">{{ $ru ? 'Проверьте адреса ссылок. Допустимы HTTPS и ссылки на материалы.' : 'Check the link destinations. Use HTTPS or content references.' }}</p>
    @endif
    <div class="actions"><a class="button" href="{{ route('editor.index',['revision' => $revision]) }}">{{ $ru ? 'Редактировать' : 'Edit' }}</a><a href="{{ route('editor.index') }}">{{ $ru ? 'История' : 'History' }}</a></div>
@elseif($document['locale'] !== $locale)
    <p class="notice">{{ $ru ? 'Перевод недоступен.' : 'Translation unavailable.' }} <a href="{{ $contentUrl }}">{{ $ru ? 'Читать по-английски' : 'Read in Russian' }}</a></p>
@endif
<article class="prose reading" lang="{{ $document['locale'] }}">
    <h1>{{ $document['title'] }}</h1>
    @if(isset($document['publishedAt']))<time datetime="{{ $document['publishedAt'] }}">{{ substr($document['publishedAt'], 0, 10) }}</time>@endif
    <p class="summary">{{ $document['summary'] }}</p>
    @if(!empty($document['rulesets']) || !empty($document['clientBuilds']))<p><small>{{ $ru ? 'Применимость' : 'Applies to' }} · {{ implode(' · ', array_merge($document['rulesets'] ?? [], $document['clientBuilds'] ?? [])) }}</small></p>@endif
    @if($headings)
        <details class="panel"><summary>{{ $ru ? 'На этой странице' : 'On this page' }}</summary><ul>
        @foreach($headings as $heading)<li><a href="#{{ $heading['anchor'] }}">{{ \App\Content\MarkdownBlocks::plain($heading['children']) }}</a></li>@endforeach
        </ul></details>
    @endif
    @include('content.blocks', ['nodes' => $document['blocks'], 'locale' => $document['locale']])
</article>
@if(!empty($book))
        @include('content.book-turn')
        </div>
    </div>
    @include('content.book-assistant')
@elseif(!$preview)
    <div class="actions">
        @if($document['kind'] === 'news')<a class="button" href="/{{ $locale }}/download">{{ $ru ? 'Сборки игры' : 'Game builds' }}</a>@endif
    </div>
    @if(isset($related) && $related->isNotEmpty())
    <section class="section"><h2>{{ $ru ? 'По теме' : 'Related' }}</h2><ul>
        @foreach($related as $item)<li><a href="{{ route('content.detail', ['locale' => $item['locale'], 'kind' => $item['kind'], 'key' => $item['key']] + request()->only(['ruleset', 'build'])) }}">{{ $item['title'] }}</a></li>@endforeach
    </ul></section>
    @endif
@endif
@if($preview && auth()->user()->role === 'admin')
<form class="panel form-grid" method="post" action="{{ route('editor.act', $revision) }}" data-schedule>
    @csrf
    <label class="check"><input type="checkbox" required> {{ $ru ? 'Подтверждаю действие с указанной ревизией' : 'Confirm the action on the displayed revision' }}</label>
    <div class="actions">
        <button class="button primary" name="action" value="publish">{{ $ru ? 'Опубликовать' : 'Publish' }}</button>
        <button class="button" name="action" value="withdraw">{{ $ru ? 'Снять' : 'Withdraw' }}</button>
        <button class="button" name="action" value="restore">{{ $ru ? 'Восстановить' : 'Restore' }}</button>
    </div>
    <label for="publishAt"><span data-zone>{{ $ru ? 'Дата и время (UTC)' : 'Date and time (UTC)' }}</span> <input type="datetime-local" name="publishAt" id="publishAt"></label>
    <input type="hidden" name="publishAt" disabled>
    <button class="button" name="action" value="schedule">{{ $ru ? 'Запланировать' : 'Schedule' }}</button>
</form>
@endif
@endsection
@if($preview && auth()->user()->role === 'admin')
    @push('scripts')<script type="module" src="{{ \App\Support\PortalAssets::url('schedule.js') }}"></script>@endpush
@endif
