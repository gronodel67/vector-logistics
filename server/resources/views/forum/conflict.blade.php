@extends('forum.layout')
@section('title', __('forum.conflict'))
@section('forum')
<h1>{{ __('forum.conflict') }}</h1>
<div class="forum-columns">
    <section class="forum-panel"><h2>{{ __('forum.current') }}</h2><pre>{{ $current }}</pre></section>
    <form class="forum-panel forum-compose" method="post" action="{{ route('forum.save_edit', ['id' => $id]) }}">
        @csrf @method('PATCH')
        <input type="hidden" name="expected_revision" value="{{ $revision }}">
        @if(isset($values['title']))<input type="hidden" name="title" value="{{ $values['title'] }}">@endif
        @foreach($values['tags'] ?? [] as $tag)<input type="hidden" name="tags[]" value="{{ $tag }}">@endforeach
        <label>{{ __('forum.yours') }}<textarea name="body" rows="10" required>{{ $values['body'] }}</textarea></label>
        <div class="forum-actions"><button class="primary">{{ __('forum.retry') }}</button><a href="{{ route('forum.edit', ['id' => $id]) }}">{{ __('forum.reload') }}</a></div>
    </form>
</div>
@endsection
