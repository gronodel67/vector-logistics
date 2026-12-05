@extends('forum.layout')
@section('title', __('forum.draft'))
@section('forum')
<h1>{{ $message ?: __('forum.conflict') }}</h1>
<div class="forum-columns">
    @if($draft)
    <section class="forum-panel">
        <h2>{{ __('forum.current') }}</h2>
        <pre>{{ json_decode($draft->payload, true)['body'] ?? '' }}</pre>
    </section>
    @endif
    <section class="forum-panel">
        <h2>{{ __('forum.yours') }}</h2>
        <label>{{ __('forum.body') }}<textarea rows="12" readonly>{{ $values['body'] ?? '' }}</textarea></label>
        <a href="{{ !$draft ? route('forum.drafts') : ($topic ? route('forum.topic',['id' => $topic]).'#reply' : route('forum.new',['draft' => $draft->id])) }}">{{ __('forum.reload') }}</a>
    </section>
</div>
@endsection
