@extends('forum.layout')
@php
    $editing = $post !== null;
    $pending = $poll?->state === 'pending';
    $pageTitle = $poll ? __('forum.your_poll') : ($editing ? __('forum.edit') : __('forum.new'));
    $action = $poll ? route('forum.poll_action', ['id' => $topic->id, 'action' => 'edit'])
        : ($editing ? route('forum.save_edit', ['id' => $post->id]) : route('forum.create'));
@endphp
@section('title', $pageTitle)
@section('forum')
<div class="forum-heading"><h1>{{ $pageTitle }}</h1><a class="button" href="{{ route('forum.drafts') }}">{{ __('forum.drafts') }}</a></div>
@if($poll)
    <p class="forum-chip">{{ __('forum.'.$poll->state) }}</p>
    @if($poll->reason)<p class="notice">{{ $poll->reason }}</p>@endif
@endif
@if(!config('online.features.forum_write'))
<p class="notice">{{ __('forum.read_only') }}</p>
@endif
<form class="forum-panel forum-compose" method="post" action="{{ $action }}">
    @csrf
    @if($editing && !$poll) @method('PATCH') @endif
    @if($editing)<input type="hidden" name="expected_revision" value="{{ old('expected_revision', $poll?->revision ?? $post->revision) }}">@endif
    @unless($editing)
        <input type="hidden" name="operation" value="{{ old('operation', (string) \Illuminate\Support\Str::uuid()) }}">
        <input type="hidden" name="draft_id" value="{{ old('draft_id', $draftId) }}">
        <input type="hidden" name="draft_revision" value="{{ old('draft_revision', $draft?->revision ?? 0) }}">
    @endunless
    <fieldset @disabled($pending || !config('online.features.forum_write'))>
    @if(!$editing || $post->seq === 1)
        <label>{{ __('forum.title') }}<input name="title" minlength="10" maxlength="120" value="{{ old('title', $values['title'] ?? '') }}" required></label>
    @endif
    @unless($editing)
        <div class="forum-filters">
            <label>{{ __('forum.section') }}<select name="category" required>
                <option value="">{{ __('forum.section') }}</option>
                @foreach($categories as $category)<option value="{{ $category->key }}" @selected(old('category', $values['category'] ?? '') === $category->key)>{{ $category->{app()->getLocale()} }}</option>@endforeach
            </select></label>
            <label>{{ __('forum.language') }}<select name="language">
                @foreach(['ru' => 'Русский','en' => 'English'] as $locale => $label)<option value="{{ $locale }}" @selected(old('language', $values['language'] ?? app()->getLocale()) === $locale)>{{ $label }}</option>@endforeach
            </select></label>
            <label>{{ __('forum.kind') }}<select name="kind">
                @foreach(['topic' => 'topic','bug' => 'bug_type','poll' => 'poll'] as $kind => $label)
                    <option value="{{ $kind }}" @selected(old('kind', $values['kind'] ?? '') === $kind)>{{ __('forum.'.$label) }}</option>
                @endforeach
            </select></label>
        </div>
    @endunless
    @if(!$editing || $post->seq === 1)
        <details @if(old('tags', $values['tags'] ?? [])) open @endif>
            <summary>{{ __('forum.tags') }}</summary>
            <div class="forum-actions">
            @foreach($tags as $tag)
                <label class="forum-check"><input type="checkbox" name="tags[]" value="{{ $tag->key }}" @checked(in_array($tag->key, old('tags', $values['tags'] ?? [])))>{{ $tag->{app()->getLocale()} }}</label>
            @endforeach
            </div>
        </details>
    @endif
    @if(!$editing || $poll)
    <details data-forum-poll-fields @if($poll || old('kind', $values['kind'] ?? '') === 'poll') open @endif>
        <summary>{{ __('forum.poll') }}</summary>
        <label>{{ __('forum.question') }}<input name="question" maxlength="180" value="{{ old('question', $values['question'] ?? '') }}"></label>
        <div class="forum-options">
        @for($i = 0; $i < 8; $i++)
            <label>{{ __('forum.option', ['number' => $i + 1]) }}<input name="options[]" maxlength="80" value="{{ old('options.'.$i, $values['options'][$i] ?? '') }}"></label>
        @endfor
        </div>
        <label>{{ __('forum.duration') }}<input name="duration" type="number" min="1" max="30" value="{{ old('duration', $values['duration'] ?? 7) }}"></label>
    </details>
    @endif
    @include('forum.editor', ['body' => $values['body'] ?? ''])
    <div class="forum-actions">
        <button class="primary">{{ $editing || old('kind', $values['kind'] ?? '') === 'poll' ? __('forum.save') : __('forum.publish') }}</button>
        @if(!$poll)<button name="intent" value="preview" type="submit" formnovalidate>{{ __('forum.preview') }}</button>@endif
        @unless($editing)<button name="intent" value="draft" type="submit" formnovalidate>{{ __('forum.save_draft') }}</button>@endunless
        <a href="{{ route('forum.rules') }}">{{ __('forum.rules') }}</a>
    </div>
    </fieldset>
</form>
@if($poll && config('online.features.forum_write'))
<form class="forum-actions" method="post" action="{{ route('forum.poll_action',['id' => $topic->id,'action' => $pending ? 'withdraw' : 'submit']) }}">
    @csrf
    <input type="hidden" name="operation" value="{{ (string) \Illuminate\Support\Str::uuid() }}">
    <input type="hidden" name="expected_revision" value="{{ $poll->revision }}">
    <button class="primary">{{ $pending ? __('forum.withdraw') : __('forum.submit_poll') }}</button>
</form>
@endif
@endsection
