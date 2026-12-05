@extends('forum.layout')
@section('title', $title)
@section('forum')
<div class="forum-heading">
    <div><h1>{{ $title }}</h1>@if($category)<p>{{ $category->{'description_'.app()->getLocale()} }}</p>@endif</div>
    @if(config('online.features.forum_write'))
    <div class="forum-actions">
        @if($category?->key === 'help')<a class="button" href="{{ route('forum.new', ['section' => 'help', 'kind' => 'bug']) }}">{{ __('forum.bug') }}</a>@endif
        <a class="button primary" href="{{ route('forum.new', array_filter(['section' => $category?->key, 'kind' => $mode === 'polls' ? 'poll' : null])) }}">{{ __('forum.new') }}</a>
    </div>
    @endif
</div>
<form class="forum-panel forum-filters" method="get">
    @if($mode === 'search')
        <label>{{ __('forum.search') }}<input type="search" name="q" minlength="2" maxlength="120" value="{{ $filters['q'] ?? '' }}"></label>
    @endif
    @if(! $category && $mode !== 'subscriptions')
        <label>{{ __('forum.section') }}<select name="section"><option value="">{{ __('forum.all') }}</option>
        @foreach($categories as $entry)<option value="{{ $entry->key }}" @selected(($filters['section'] ?? '') === $entry->key)>{{ $entry->{app()->getLocale()} }}</option>@endforeach
        </select></label>
    @endif
    @unless($mode === 'tag')
        <label>{{ __('forum.tag') }}<select name="tag"><option value="">{{ __('forum.all') }}</option>
        @foreach($catalog as $entry)<option value="{{ $entry->key }}" @selected(($filters['tag'] ?? '') === $entry->key)>{{ $entry->{app()->getLocale()} }}</option>@endforeach
        </select></label>
    @endunless
    <label>{{ __('forum.language') }}<select name="language"><option value="">{{ __('forum.all') }}</option>
        @foreach(['ru' => 'Русский','en' => 'English'] as $locale => $label)<option value="{{ $locale }}" @selected(($filters['language'] ?? '') === $locale)>{{ $label }}</option>@endforeach
    </select></label>
    @if($mode === 'tracker' && request()->user())
        <label>{{ __('forum.tracker') }}<select name="scope">
            @foreach(['all' => 'all','unread' => 'unread','subscriptions' => 'subscriptions'] as $value => $label)
                <option value="{{ $value }}" @selected(($filters['scope'] ?? '') === $value)>{{ __('forum.'.$label) }}</option>
            @endforeach
        </select></label>
    @elseif($mode === 'category')
        <label>{{ __('forum.kind') }}<select name="kind"><option value="">{{ __('forum.all') }}</option>
            @foreach(['topic' => 'topic','bug' => 'bug_type','poll' => 'poll'] as $value => $label)
            <option value="{{ $value }}" @selected(($filters['kind'] ?? '') === $value)>{{ __('forum.'.$label) }}</option>@endforeach
        </select></label>
        <label>{{ __('forum.solved') }}<select name="solved"><option value="">{{ __('forum.all') }}</option>
            <option value="yes" @selected(($filters['solved'] ?? '') === 'yes')>{{ __('forum.solved') }}</option>
            <option value="no" @selected(($filters['solved'] ?? '') === 'no')>{{ __('forum.unsolved') }}</option>
        </select></label>
    @elseif($mode === 'polls')
        <label>{{ __('forum.polls') }}<select name="state">
            <option value="open" @selected($filters['state'] === 'open')>{{ __('forum.open_polls') }}</option>
            <option value="closed" @selected($filters['state'] === 'closed')>{{ __('forum.closed_polls') }}</option>
        </select></label>
    @endif
    @if($mode === 'search')
        <label>{{ __('forum.author') }}<input name="author" maxlength="24" value="{{ $filters['author'] ?? '' }}"></label>
        <label>{{ __('forum.from') }}<input type="date" name="from" value="{{ $filters['from'] ?? '' }}"></label>
        <label>{{ __('forum.to') }}<input type="date" name="to" value="{{ $filters['to'] ?? '' }}"></label>
        <label>{{ __('forum.sort') }}<select name="sort"><option value="relevance">{{ __('forum.relevance') }}</option>
            <option value="new" @selected(($filters['sort'] ?? '') === 'new')>{{ __('forum.fresh') }}</option></select></label>
        <label class="forum-check"><input type="checkbox" name="titles" value="1" @checked(! empty($filters['titles']))>{{ __('forum.title_only') }}</label>
    @endif
    <button>{{ __('forum.filter') }}</button>
</form>
@if($mode === 'tracker' && request()->has('cursor'))
<p><a href="{{ request()->fullUrlWithoutQuery('cursor') }}">{{ __('forum.update') }}</a></p>
@endif
@if($mode === 'tracker' && !request()->has('cursor') && ($front = $rows->first()))
<p role="status"><a hidden href="{{ request()->fullUrl() }}" data-forum-latest="{{ route('forum.latest', array_diff_key($filters, ['cursor' => true])) }}"
    data-front-id="{{ $front->id }}" data-front-at="{{ $front->last_at }}">{{ __('forum.new_replies') }}</a></p>
@endif
<div class="forum-panel forum-rows">
    @forelse($rows as $topic)
    <article @class(['forum-list-row', 'forum-unread' => !empty($topic->unread_id)])>
        <div>
            <h2><a href="{{ isset($topic->match_id) ? route('forum.post', ['id' => $topic->match_id]) : route('forum.topic', ['id' => $topic->id, 'slug' => $topic->slug]) }}">{{ $topic->title }}</a></h2>
            @if(! empty($topic->snippet))<p class="forum-snippet">{{ $topic->snippet }}</p>@endif
            <div class="forum-actions">
                <span class="forum-chip">{{ strtoupper($topic->language) }}</span>
                @if(!empty($topic->unread_id))<span class="forum-chip">{{ __('forum.unread_label') }}</span>@endif
                @if($topic->pinned_at)<span class="forum-chip">{{ __('forum.pinned') }}</span>@endif
                @if($topic->solution_id)<span class="forum-chip">{{ __('forum.solved') }}</span>@endif
                @if($topic->kind === 'poll')<span class="forum-chip">{{ __('forum.poll') }}</span>@endif
                @foreach($tags->get($topic->id, collect()) as $tag)<a class="forum-tag" href="{{ route('forum.tag', ['key' => $tag->key]) }}">{{ $tag->{app()->getLocale()} }}</a>@endforeach
            </div>
        </div>
        <div class="forum-last">
            @if(isset($topic->last_id))
                <a href="{{ route('forum.post', ['id' => $topic->last_id]) }}">{{ __('forum.last') }}</a>
                <span>@include('forum.author', ['handle' => $topic->author_handle, 'name' => $topic->author_name, 'avatarKey' => $topic->author_avatar_key]) · @include('forum.time', ['value' => $topic->last_at])</span>
                <small>{{ __('forum.replies_count', ['count' => $topic->replies]) }}</small>
                @if(! empty($topic->unread_id))<a href="{{ route('forum.post', ['id' => $topic->unread_id]) }}">{{ __('forum.first_unread') }}</a>@endif
            @else @include('forum.time', ['value' => $topic->published_at]) @endif
        </div>
    </article>
    @empty <p>{{ __('forum.empty') }}</p> @endforelse
</div>
@include('forum.pager', ['rows' => $rows])
@endsection
