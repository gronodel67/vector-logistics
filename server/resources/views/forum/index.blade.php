@extends('forum.layout')
@section('title', __('forum.name'))
@section('forum')
<div class="forum-heading">
    <h1>{{ __('forum.sections') }}</h1>
    @if(config('online.features.forum_write'))<a class="button primary" href="{{ route('forum.new') }}">{{ __('forum.new') }}</a>@endif
</div>
<div class="forum-columns">
    <div class="forum-panel forum-rows">
        @forelse($categories as $category)
        <article class="forum-section-row">
            <div class="forum-section-title">
                <span class="forum-section-icon">@include('portal.icon', ['icon' => match($category->key) {
                    'announcements', 'ideas' => 'news', 'transport' => 'station', 'industry' => 'production',
                    'contracts' => 'delivery', 'general' => 'account', default => 'help'
                }])</span>
                <div><h2><a href="{{ route('forum.category', ['key' => $category->key]) }}">{{ $category->{app()->getLocale()} }}</a></h2>
                <p>{{ $category->{'description_'.app()->getLocale()} }}</p></div>
            </div>
            <small>{{ __('forum.topics_count', ['count' => $category->topic_count]) }}</small>
            <div class="forum-last">
                @if($category->last_id)
                <a href="{{ route('forum.post', ['id' => $category->last_id]) }}">{{ $category->last_title }}</a>
                <span>@include('forum.author', ['handle' => $category->author_handle, 'name' => $category->author_name, 'avatarKey' => $category->author_avatar_key]) · @include('forum.time', ['value' => $category->last_at])</span>
                @else <small>{{ __('forum.empty') }}</small> @endif
            </div>
        </article>
        @empty <p>{{ __('forum.empty') }}</p> @endforelse
    </div>
    <aside class="forum-side">
        <section class="forum-panel">
            <h2>{{ __('forum.popular') }}</h2>
            @if($popular)
            <ol>
            @foreach($popular as $topic)
                <li><a href="{{ route('forum.topic', ['id' => $topic->id, 'slug' => $topic->slug]) }}">{{ $topic->title }}</a>
                    <small>{{ __('forum.week_replies', ['count' => $topic->replies]) }}</small></li>
            @endforeach
            </ol>
            @else <p><a href="{{ route('forum.tracker') }}">{{ __('forum.few') }}</a></p> @endif
        </section>
        <section class="forum-panel">
            <h2>{{ __('forum.cloud') }}</h2>
            <div class="forum-actions">
            @forelse($cloud as $tag)
                <a class="forum-tag forum-tag-{{ $tag->level }}" href="{{ route('forum.tag', ['key' => $tag->key]) }}">
                    {{ $tag->{app()->getLocale()} }} <span class="forum-sr">{{ __('forum.topics_count', ['count' => $tag->topics]) }}</span>
                </a>
            @empty <p>{{ __('forum.empty') }}</p> @endforelse
            </div>
        </section>
    </aside>
</div>
@endsection
