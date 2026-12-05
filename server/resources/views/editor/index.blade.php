@extends('layout')
@php
    $ru = app()->isLocale('ru');
    $title = $ru ? 'Редакция' : 'Editorial';
    $fields = [
        'key' => [$ru ? 'Ключ' : 'Key', 100, true], 'title' => [$ru ? 'Заголовок' : 'Title', 120, true],
        'summary' => [$ru ? 'Краткое описание' : 'Summary', 350, true], 'category' => [$ru ? 'Раздел' : 'Category', 48, true],
        'tags' => [$ru ? 'Теги' : 'Tags', 400, false], 'synonyms' => [$ru ? 'Синонимы' : 'Synonyms', 400, false],
        'rulesets' => [$ru ? 'Версии правил' : 'Rulesets', 200, false], 'clientBuilds' => [($ru ? 'Сборки' : 'Builds'), 1000, false],
    ];
    $statuses = ['draft' => $ru ? 'Черновик' : 'Draft', 'published' => $ru ? 'Опубликовано' : 'Published', 'scheduled' => $ru ? 'Запланировано' : 'Scheduled', 'withdrawn' => $ru ? 'Снято' : 'Withdrawn'];
    $kinds = ['help' => $ru ? 'Статья' : 'Article', 'news' => $ru ? 'Новость' : 'News'];
@endphp
@section('title', $title)
@section('body')
<h1>{{ $title }}</h1>
<div class="actions">
    @if(auth()->user()->role === 'admin')<a class="button" href="/admin/reports">{{ $ru ? 'Жалобы' : 'Reports' }}</a>@endif
    <form method="post" action="{{ route('editor.logout') }}">@csrf<button class="button">{{ $ru ? 'Выйти' : 'Sign out' }}</button></form>
</div>
<h2>{{ $editing ? ($ru ? 'Правка ревизии' : 'Edit revision').' #'.$editing->id : ($ru ? 'Новая ревизия' : 'New revision') }}</h2>
<form class="editor-form panel" method="post" action="{{ route('editor.draft') }}" data-editor data-csrf="{{ csrf_token() }}" data-render="{{ route('editor.render') }}" data-references="{{ route('editor.references') }}" data-visual-module="{{ \App\Support\PortalAssets::url('crepe.js') }}">
    @csrf
    <div class="editor-writing">
        <div class="tabs" data-modes hidden>
            <button type="button" data-mode="visual">{{ $ru ? 'Визуально' : 'Visual' }}</button>
            <button type="button" data-mode="source" aria-pressed="true">Markdown</button>
            <button type="button" data-mode="preview">{{ $ru ? 'Предпросмотр' : 'Preview' }}</button>
        </div>
        <p data-editor-status role="status" tabindex="-1"></p>
        <div data-source>
            <div class="editor-toolbar" aria-label="{{ $ru ? 'Форматирование' : 'Formatting' }}" hidden>
            @foreach([
                'p' => $ru ? 'Абзац' : 'Paragraph', 'h2' => 'H2', 'h3' => 'H3', 'h4' => 'H4',
                'bold' => $ru ? 'Жирный' : 'Bold', 'italic' => $ru ? 'Курсив' : 'Italic',
                'list' => $ru ? 'Список' : 'List', 'number' => $ru ? 'Нумерация' : 'Ordered list',
                'quote' => $ru ? 'Цитата' : 'Quote', 'code' => $ru ? 'Код' : 'Code',
                'link' => $ru ? 'Ссылка' : 'Link', 'table' => $ru ? 'Таблица' : 'Table',
                'image' => $ru ? 'Изображение' : 'Image', 'undo' => $ru ? 'Отменить' : 'Undo', 'redo' => $ru ? 'Повторить' : 'Redo',
            ] as $key => $label)<button type="button" data-insert="{{ $key }}">{{ $label }}</button>@endforeach
            </div>
            <label>Markdown <textarea name="markdown" rows="16" maxlength="30000" required>{{ old('markdown', $document['markdown'] ?? '') }}</textarea></label>
        </div>
        <div data-visual class="editor-visual" hidden></div>
        <div data-preview class="prose" hidden></div>
        <details data-reference-search hidden>
            <summary>{{ $ru ? 'Вставить ссылку на материал' : 'Insert a content link' }}</summary>
            <label>{{ $ru ? 'Поиск по каталогу' : 'Search catalog' }} <input type="search" data-reference-query minlength="2" maxlength="100"></label>
            <button type="button" data-reference-button>{{ $ru ? 'Найти' : 'Search' }}</button>
            <ul data-reference-list></ul>
        </details>
    </div>
    <div class="editor-fields form-grid">
        <label>{{ $ru ? 'Материал' : 'Type' }} <select name="kind">@foreach($kinds as $id => $label)<option value="{{ $id }}" @selected(old('kind', $document['kind'] ?? '') === $id)>{{ $label }}</option>@endforeach</select></label>
        <label>{{ $ru ? 'Локаль' : 'Language' }} <select name="locale">@foreach(['ru', 'en'] as $lang)<option @selected(old('locale', $document['locale'] ?? app()->getLocale()) === $lang)>{{ $lang }}</option>@endforeach</select></label>
        @foreach($fields as $field => [$label, $maximum, $required])
            @php($value = $document[$field] ?? '')
            <label>{{ $label }} <input name="{{ $field }}" maxlength="{{ $maximum }}" @required($required) value="{{ old($field, is_array($value) ? implode(', ', $value) : $value) }}"></label>
        @endforeach
        <button class="button primary">{{ $ru ? 'Сохранить черновик' : 'Save draft' }}</button>
        @if($editing)<a href="{{ route('editor.preview', $editing->id) }}">{{ $ru ? 'Предпросмотр сохранённой ревизии' : 'Preview saved revision' }}</a>@endif
    </div>
</form>
<h2>{{ $ru ? 'Иллюстрация' : 'Image' }}</h2>
@if(session('media'))<p role="status"><code>{{ session('media') }}</code></p>@endif
<form class="panel form-grid" method="post" action="{{ route('editor.upload') }}" enctype="multipart/form-data" data-media-upload>
    @csrf
    <p>JPEG, PNG, WebP · 4096 KiB · 2560×2560 · 5 MP</p>
    <label>{{ $ru ? 'Источник и права' : 'Source and rights' }} <input name="origin" maxlength="300" required></label>
    <label>{{ $ru ? 'Альтернативный текст' : 'Alternative text' }} <input name="alt" maxlength="300" required></label>
    <label class="drop-area">{{ $ru ? 'Выберите или перетащите файл' : 'Choose or drop a file' }} <input type="file" name="image" accept="image/png,image/jpeg,image/webp" required></label>
    <div class="actions"><button class="button" type="submit">{{ $ru ? 'Загрузить' : 'Upload' }}</button><button type="button" class="button" data-media-cancel hidden>{{ $ru ? 'Отменить' : 'Cancel' }}</button></div>
    <progress max="100" value="0" hidden aria-label="{{ $ru ? 'Загрузка изображения' : 'Image upload' }}"></progress>
    <div data-media-result role="status"></div>
</form>
<h2>{{ $ru ? 'Ревизии' : 'Revisions' }}</h2>
<form method="get" class="filters panel">
    <label>{{ $ru ? 'Ключ или заголовок' : 'Key or title' }} <input type="search" name="q" value="{{ request('q') }}"></label>
    @foreach(['kind' => [$ru ? 'Тип' : 'Type', $kinds], 'locale' => [$ru ? 'Локаль' : 'Language', ['ru' => 'RU', 'en' => 'EN']], 'status' => [$ru ? 'Статус' : 'State', $statuses]] as $field => [$label, $options])
        <label>{{ $label }} <select name="{{ $field }}"><option value="">{{ $ru ? 'Все' : 'All' }}</option>
        @foreach($options as $key => $value)<option value="{{ $key }}" @selected(request($field) === $key)>{{ $value }}</option>@endforeach</select></label>
    @endforeach
    <button>{{ $ru ? 'Найти' : 'Find' }}</button>
</form>
<div class="table-wrap" tabindex="0"><table><thead><tr>
    <th scope="col">{{ $ru ? 'Материал' : 'Content' }}</th><th scope="col">{{ $ru ? 'Статус' : 'State' }}</th><th scope="col">{{ $ru ? 'Действия' : 'Actions' }}</th>
</tr></thead><tbody>@forelse($revisions as $revision)
    <tr><th scope="row">{{ $revision->title }}<br><small>{{ $revision->kind }}/{{ $revision->key }} · {{ $revision->locale }} · #{{ $revision->id }}</small></th>
        <td>{{ $statuses[$revision->status] }} @if($revision->publish_at)<br>{{ $revision->publish_at }} UTC @endif</td>
        <td><a href="{{ route('editor.preview', $revision->id) }}">{{ $ru ? 'Предпросмотр' : 'Preview' }}</a> · <a href="{{ route('editor.index',['revision' => $revision->id]) }}">{{ $ru ? 'Править' : 'Edit' }}</a>
        @if($revision->published_at) · <a href="/{{ $revision->locale }}/{{ $revision->kind }}/{{ $revision->key }}">{{ $ru ? 'Публикация' : 'Published page' }}</a>@endif</td>
    </tr>
@empty<tr><td colspan="3">{{ $ru ? 'Ревизий нет.' : 'No revisions found.' }}</td></tr>@endforelse</tbody></table></div>
{{ $revisions->links('content.pagination') }}
<h2>{{ $ru ? 'Журнал' : 'Audit history' }}</h2>
<ul>@foreach($events as $event)<li>{{ $event->created_at }} · {{ $event->action }} · {{ $event->actor_id }} · {{ $event->target_id }}</li>@endforeach</ul>
@endsection
@push('scripts')
    <link rel="stylesheet" href="{{ \App\Support\PortalAssets::url('editor.css') }}">
    <script type="module" src="{{ \App\Support\PortalAssets::url('editor.js') }}"></script>
@endpush
