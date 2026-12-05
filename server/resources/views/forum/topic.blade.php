@extends('forum.layout')
@section('title', $topic->title)
@section('forum')
<a href="{{ route('forum.category', ['key' => $category->key]) }}">{{ $category->{app()->getLocale()} }}</a>
<div class="forum-heading"><h1 lang="{{ $topic->language }}">{{ $topic->title }}</h1></div>
<div class="forum-actions">
    @if($topic->locked_at)<span class="forum-chip">{{ __('forum.lock') }}</span>@endif
    @foreach($tags as $tag)<a class="forum-tag" href="{{ route('forum.tag', ['key' => $tag->key]) }}">{{ $tag->{app()->getLocale()} }}</a>@endforeach
    @if($topic->solution_id)<a class="button" href="{{ route('forum.post', ['id' => $topic->solution_id]) }}">{{ __('forum.to_solution') }}</a>@endif
    @if($unread)<a href="{{ route('forum.post', ['id' => $unread]) }}">{{ __('forum.first_unread') }}</a>@endif
    @if($staff)<a href="{{ route('forum.admin.index', ['tab' => 'topic', 'item' => $topic->id]) }}">{{ __('forum.moderation') }}</a>@endif
    @if($member && config('online.features.forum_write'))
        <form method="post" action="{{ route('forum.subscription', ['id' => $topic->id]) }}">
            @csrf @method($subscribed ? 'DELETE' : 'PUT')
            <button>{{ $subscribed ? __('forum.unsubscribe') : __('forum.subscribe') }}</button>
        </form>
    @endif
</div>
<div class="forum-thread">
@foreach($posts as $post)
    @include('forum.post-card')
    @if($post->seq === 1 && $poll) @include('forum.poll') @endif
@endforeach
</div>
@include('forum.pager', ['rows' => $posts])
@if(request()->user()?->email_verified_at && $posts->last()->seq > $read)
<form method="post" action="{{ route('forum.read', ['id' => $topic->id]) }}">
    @csrf @method('PUT')
    <input type="hidden" name="seq" value="{{ $posts->last()->seq }}">
    <button>{{ __('forum.read') }}</button>
</form>
@endif
@if($member && config('online.features.forum_write'))
<form class="forum-panel forum-compose" id="reply" method="post" action="{{ route('forum.reply', ['id' => $topic->id]) }}">
    <h2>{{ __('forum.reply') }}</h2>
    @csrf
    <input type="hidden" name="operation" value="{{ old('operation', (string) \Illuminate\Support\Str::uuid()) }}">
    <input type="hidden" name="draft_id" value="{{ old('draft_id', $draft?->id ?? (string) \Illuminate\Support\Str::uuid()) }}">
    <input type="hidden" name="draft_revision" value="{{ old('draft_revision', $draft?->revision ?? 0) }}">
    <input type="hidden" name="topic_id" value="{{ $topic->id }}">
    <input type="hidden" name="reply_to" value="{{ $reply?->id ?? ($draftData['reply_to'] ?? '') }}">
    @if($reply)
        <p>{{ __('forum.reply_to') }} <a href="{{ route('forum.post', ['id' => $reply->id]) }}">{{ $reply->author_name ?? __('forum.deleted') }}</a> ·
        <a href="{{ request()->fullUrlWithoutQuery('reply') }}#reply">{{ __('forum.remove') }}</a></p>
    @endif
    @include('forum.editor', ['body' => $draftData['body'] ?? '', 'lines' => 6])
    <div class="forum-actions">
        @if($canWrite)<button class="primary">{{ __('forum.reply') }}</button>@else <p>{{ __('forum.read_only') }}</p> @endif
        <button name="intent" value="preview" formnovalidate>{{ __('forum.preview') }}</button>
        <button name="intent" value="draft" formnovalidate>{{ __('forum.save_draft') }}</button>
        <a href="{{ route('forum.rules') }}">{{ __('forum.rules') }}</a>
    </div>
</form>
@elseif(!$member && config('online.features.forum_write'))
<p><a class="button" href="{{ route('forum.reply_form', ['id' => $topic->id]) }}">{{ request()->user()?->email_verified_at ? __('forum.profile_first') : __('forum.sign_in') }}</a></p>
@else
<p>{{ __('forum.read_only') }} <a href="{{ route('forum.sanctions') }}">{{ __('forum.sanctions') }}</a></p>
@endif
@endsection
