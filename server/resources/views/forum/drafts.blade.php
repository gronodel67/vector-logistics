@extends('forum.layout')
@section('title', __('forum.drafts'))
@section('forum')
@include('forum.me-nav')
<h1>{{ __('forum.drafts') }}</h1>
<div class="forum-panel forum-rows">
    @forelse($drafts as $draft)
        @php($data = json_decode($draft->payload, true))
        <article class="forum-list-row">
            <div>
                <h2><a href="{{ $draft->topic_id ? route('forum.topic',['id' => $draft->topic_id]).'#reply' : route('forum.new',['draft' => $draft->id]) }}">{{ $data['title'] ?? __('forum.draft') }}</a></h2>
                @include('forum.time', ['value' => $draft->updated_at])
            </div>
            @if(config('online.features.forum_write'))
            <form method="post" action="{{ route('forum.delete_draft',['draft' => $draft->id]) }}">@csrf @method('DELETE')<button>{{ __('forum.remove_draft') }}</button></form>
            @endif
        </article>
    @empty <p>{{ __('forum.empty') }}</p> @endforelse
</div>
<h2>{{ __('forum.polls') }}</h2>
<ul class="forum-panel forum-flat">
    @forelse($requests as $item)
    <li><a href="{{ route('forum.poll_request', ['id' => $item->id]) }}">{{ $item->title }}</a> · {{ __('forum.'.$item->state) }}</li>
    @empty <li>{{ __('forum.empty') }}</li> @endforelse
</ul>
@endsection
