@extends('layout')
@php($ru = app()->getLocale() === 'ru')
@section('title', $profile['displayName'])
@section('body')
@include('account.nav')
<div class="player-identity">
    @include('account.avatar', ['avatarKey' => $profile['avatarKey'], 'playerName' => $profile['displayName'], 'large' => true])
    <h1>{{ $profile['displayName'] }}</h1>
</div>
<p>{{ '@'.$profile['handle'] }}</p>
<p>{{ $profile['bio'] }}</p>
@include('account.about', ['about' => $profile['about'], 'birthDate' => $profile['birthDate'], 'website' => $profile['website']])
@if($heatmap)@include('account.activity')@endif
<div class="actions">
    @if($profile['canSeeStatistics'] && config('online.features.statistics'))<a class="button" href="/account/portal/statistics/{{ $profile['id'] }}">{{ $ru ? 'Статистика' : 'Statistics' }}</a>@endif
    @unless($own)
        @include('account.action', ['url' => '/account/ops/friend-requests', 'fields' => ['handle' => $profile['handle']], 'label' => $ru ? 'Отправить заявку' : 'Send friend request'])
        @include('account.action', ['url' => '/account/ops/blocks', 'fields' => ['handle' => $profile['handle']], 'label' => $ru ? 'Заблокировать' : 'Block player', 'confirmation' => $ru ? 'Подтверждаю блокировку' : 'Confirm blocking', 'next' => '/account/portal/friends'])
    @endunless
</div>
<section class="panel" id="wall">
    <h2>{{ $ru ? 'Стена' : 'Wall' }}</h2>
    @if($profile['canWrite'])
        <form method="post" class="form-grid" data-operation="POST" data-next="reload" action="/account/ops/profiles/{{ $profile['id'] }}/comments">
            @csrf
            <label>{{ $ru ? 'Сообщение' : 'Comment' }} <textarea name="body" required maxlength="600"></textarea></label>
            <button class="button primary">{{ $ru ? 'Отправить' : 'Post' }}</button>
            <p class="operation-status" role="status" tabindex="-1"></p>
        </form>
    @endif
    @forelse($wall['items'] as $comment)
        <article>
            <p class="player-identity">@include('account.avatar', ['avatarKey' => $comment['author']['avatarKey'], 'playerName' => $comment['author']['displayName']])<a href="/account/portal/profile/{{ $comment['author']['handle'] }}">{{ $comment['author']['displayName'] }}</a> · <time datetime="{{ $comment['createdAt'] }}">{{ substr($comment['createdAt'], 0, 10) }}</time></p>
            <p class="plain-text">{{ $comment['body'] }}</p>
            @if($comment['canEdit'])
            <details><summary>{{ $ru ? 'Изменить' : 'Edit' }}</summary>
                <form method="post" class="form-grid" data-operation="PATCH" data-next="reload" action="/account/ops/comments/{{ $comment['id'] }}">
                    @csrf
                    <label>{{ $ru ? 'Сообщение' : 'Comment' }} <textarea name="body" required maxlength="600">{{ $comment['body'] }}</textarea></label>
                    <button class="button">{{ $ru ? 'Сохранить' : 'Save' }}</button><span class="operation-status" role="status" tabindex="-1"></span>
                </form>
            </details>
            @endif
            @if($comment['canEdit'] || $comment['canHide'] || $own)
                @include('account.action', ['url' => '/account/ops/comments/'.$comment['id'], 'method' => 'DELETE', 'label' => $ru ? 'Удалить' : 'Delete', 'confirmation' => $ru ? 'Подтверждаю удаление' : 'Confirm deletion', 'next' => 'reload'])
            @endif
            @if($comment['canHide'])
                @include('account.action', ['url' => '/account/ops/comments/'.$comment['id'], 'method' => 'PATCH', 'fields' => ['hidden' => 1], 'label' => $ru ? 'Скрыть запись' : 'Hide comment', 'next' => 'reload'])
            @endif
            @unless($comment['canEdit'])
            <details><summary>{{ $ru ? 'Пожаловаться' : 'Report' }}</summary>
                <form method="post" data-operation="POST" action="/account/ops/comments/{{ $comment['id'] }}/reports">
                    @csrf
                    <label>{{ $ru ? 'Причина' : 'Reason' }} <select name="reason">
                        @foreach(['spam' => $ru ? 'Спам' : 'Spam', 'harassment' => $ru ? 'Оскорбления' : 'Harassment', 'privacy' => $ru ? 'Личные данные' : 'Privacy', 'other' => $ru ? 'Другое' : 'Other'] as $value => $label)<option value="{{ $value }}">{{ $label }}</option>@endforeach
                    </select></label>
                    <button class="button">{{ $ru ? 'Отправить жалобу' : 'Submit report' }}</button><span class="operation-status" role="status" tabindex="-1"></span>
                </form>
            </details>
            @endunless
        </article>
    @empty
        <p>{{ $ru ? 'Записей пока нет.' : 'No comments yet.' }}</p>
    @endforelse
    @if($wall['nextCursor'])<a href="?{{ http_build_query(['cursor' => $wall['nextCursor']]) }}#wall">{{ $ru ? 'Следующая страница' : 'Next page' }}</a>@endif
</section>
@endsection
@push('scripts')<script type="module" src="{{ \App\Support\PortalAssets::url('account.js') }}"></script>@endpush
