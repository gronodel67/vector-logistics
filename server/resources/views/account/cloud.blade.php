@extends('layout')
@php
    $ru = app()->getLocale() === 'ru';
    $current = $versions[0] ?? null;
    $slot = $current['cloudSlotId'] ?? $newId;
    $base = '/account/ops/cloud/'.$slot;
    $quota = $slots['quota'];
@endphp
@section('title', $ru ? 'Облачные слоты' : 'Cloud saves')
@section('body')
<h1>{{ $ru ? 'Облачные слоты' : 'Cloud saves' }}</h1>
@include('account.nav')
<p>{{ $ru ? 'Слоты' : 'Slots' }} {{ $quota['slots'] }} / {{ $quota['slotLimit'] }} · {{ $ru ? 'Байты' : 'Bytes' }} {{ $quota['bytes'] }} / {{ $quota['byteLimit'] }}</p>
<div class="catalog-grid">
    @forelse($slots['items'] as $entry)
        <article class="panel">
            <h2><a href="/account/portal/cloud/{{ $entry['cloudSlotId'] }}">{{ $entry['metadata']['displayName'] }}</a></h2>
            <p>{{ $ru ? 'Ревизия' : 'Revision' }} {{ $entry['revision'] }} · {{ $entry['deleted'] ? ($ru ? 'Удалён' : 'Deleted') : ($entry['bytes'].' B') }}</p>
        </article>
    @empty
        <p>{{ $ru ? 'Слотов пока нет.' : 'No cloud saves yet.' }}</p>
    @endforelse
</div>
@if($slots['nextCursor'])<p><a href="?{{ http_build_query(['cursor' => $slots['nextCursor']]) }}">{{ $ru ? 'Следующая страница' : 'Next page' }}</a></p>@endif
@if($current)
    <article class="panel">
        <h2>{{ $current['metadata']['displayName'] }}</h2>
        <h3>{{ $ru ? 'История' : 'Version history' }}</h3>
        <div class="table-wrap" tabindex="0">
            <table><thead><tr><th scope="col">{{ $ru ? 'Версия' : 'Revision' }}</th><th scope="col">{{ $ru ? 'Дата' : 'Date' }}</th><th scope="col">{{ $ru ? 'Действия' : 'Actions' }}</th></tr></thead>
            <tbody>@foreach($versions as $version)
                <tr><th scope="row">{{ $version['revision'] }} @if($loop->first)· {{ $ru ? 'Текущая' : 'Current' }}@endif</th>
                    <td><time datetime="{{ $version['createdAt'] }}">{{ $version['createdAt'] }}</time></td>
                    <td>@if($version['deleted']) {{ $ru ? 'Удалён' : 'Deleted' }} @else
                        <a class="button" href="{{ $base.'/versions/'.$version['revision'].'/content' }}">{{ $ru ? 'Скачать файл' : 'Download file' }}</a>
                        @unless($loop->first)
                            @include('account.action', ['url' => $base.'/restore', 'fields' => ['revision' => $version['revision'], 'etag' => $current['etag']], 'label' => $ru ? 'Восстановить' : 'Restore', 'confirmation' => $ru ? 'Подтверждаю замену' : 'Confirm replacement', 'next' => 'reload'])
                        @endunless
                    @endif</td>
                </tr>
            @endforeach</tbody></table>
        </div>
        @unless($current['deleted'])
            @include('account.action', ['url' => $base, 'method' => 'DELETE', 'fields' => ['etag' => $current['etag']], 'label' => $ru ? 'Удалить слот' : 'Delete slot', 'confirmation' => $ru ? 'Подтверждаю удаление' : 'Confirm deletion', 'next' => 'reload'])
        @endunless
    </article>
    <p><a href="/account/portal/cloud">{{ $ru ? 'Новый слот' : 'New slot' }}</a></p>
@endif
<form class="form-grid panel" method="post" enctype="multipart/form-data" action="{{ $base }}" data-cloud data-etag="{{ $current['etag'] ?? '' }}" data-max="{{ \App\Cloud\SaveEnvelope::MAX_REQUEST }}">
    <h2>{{ $current ? ($ru ? 'Заменить файл' : 'Replace file') : ($ru ? 'Новый слот' : 'New slot') }}</h2>
    <p>{{ $ru ? 'Выберите файл .vlsave. Укажите параметры сохранённой партии.' : 'Choose a .vlsave file. Enter the saved game metadata.' }}</p>
    <label>{{ $ru ? 'Файл сохранения' : 'Save file' }} <input name="file" type="file" accept=".vlsave,application/octet-stream" required></label>
    <label>{{ $ru ? 'Имя слота' : 'Slot name' }} <input name="displayName" maxlength="32" value="{{ $current['metadata']['displayName'] ?? '' }}" required></label>
    <label>{{ $ru ? 'Правила' : 'Ruleset' }} <select name="ruleset" required>@foreach(config('online.rulesets') as $rules)<option @selected(($current['metadata']['ruleset'] ?? 'm4.1') === $rules)>{{ $rules }}</option>@endforeach</select></label>
    <label>{{ $ru ? 'Последний такт' : 'Last tick' }} <input type="number" name="lastTick" min="0" max="1000000000" value="{{ $current['metadata']['lastTick'] ?? '' }}" required></label>
    <label>Build ID <input name="clientBuild" pattern="[a-zA-Z0-9._\-]{1,90}" value="{{ $current['metadata']['clientBuild'] ?? '' }}" required></label>
    @if($current)<label class="check"><input type="checkbox" required> {{ $ru ? 'Подтверждаю замену файла' : 'Confirm file replacement' }}</label>@endif
    <div class="actions">
        <button type="submit" class="button primary">{{ $ru ? 'Загрузить файл' : 'Upload file' }}</button>
        <button type="button" class="button" data-abort hidden>{{ $ru ? 'Отменить' : 'Cancel' }}</button>
    </div>
    <progress max="100" value="0" hidden aria-label="{{ $ru ? 'Загрузка файла' : 'File upload' }}"></progress>
    <p class="operation-status" role="status" tabindex="-1"></p>
    <div data-conflict hidden><p data-revision></p><button type="button" class="button" data-use-latest>{{ $ru ? 'Использовать новую версию' : 'Use current version' }}</button></div>
</form>
@endsection
@push('scripts')
    <script type="module" src="{{ \App\Support\PortalAssets::url('account.js') }}"></script>
    <script type="module" src="{{ \App\Support\PortalAssets::url('cloud.js') }}"></script>
@endpush
