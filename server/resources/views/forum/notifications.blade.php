@extends('forum.layout')
@section('title', __('forum.notifications'))
@section('forum')
@include('forum.me-nav')
<div class="forum-heading">
    <h1>{{ __('forum.notifications') }}</h1>
    @if($through)
    <form method="post" action="{{ route('forum.read_notification') }}">
        @csrf <input type="hidden" name="through" value="{{ $through }}"><button>{{ __('forum.read_all') }}</button>
    </form>
    @endif
</div>
<nav class="forum-actions forum-personal" aria-label="{{ __('forum.notifications') }}">
    <a @unless($onlyUnread) aria-current="page" @endunless href="{{ route('forum.notifications') }}">{{ __('forum.all') }}</a>
    <a @if($onlyUnread) aria-current="page" @endif href="{{ route('forum.notifications', ['scope' => 'unread']) }}">{{ __('forum.unread') }}</a>
</nav>
<div class="forum-panel forum-rows">
@forelse($rows as $item)
    <article @class(['forum-list-row','forum-unread' => !$item->read_at])>
        <div>
            <h2>{{ __('forum.event_'.$item->kind) }}</h2>
            @if($subject = $subjects->get($item->topic_id))<p>{{ $subject }}</p>@endif
            @if($item->reason)<p>{{ $item->reason }}</p>@endif
            @if(!$item->read_at)<span class="forum-chip">{{ __('forum.unread_label') }}</span>@endif
            @include('forum.time', ['value' => $item->created_at])
        </div>
        <form class="forum-actions" method="post" action="{{ route('forum.read_notification') }}">
            @csrf
            <input type="hidden" name="id" value="{{ $item->id }}">
            <button type="submit" name="open" value="1">{{ __('forum.open') }}</button>
            @if(!$item->read_at)<button type="submit">{{ __('forum.read_notification') }}</button>@endif
        </form>
    </article>
@empty <p>{{ __('forum.empty') }}</p> @endforelse
</div>
@include('forum.pager', ['rows' => $rows])
@endsection
