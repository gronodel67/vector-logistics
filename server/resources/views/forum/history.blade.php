@extends('forum.layout')
@section('title', __('forum.history'))
@section('forum')
<h1>{{ __('forum.history') }}</h1>
@foreach($revisions as $revision)
<article class="forum-panel">
    <h2>{{ __('forum.revision') }} {{ $revision->revision }}</h2>
    @include('forum.time', ['value' => $revision->created_at])
    @if($revision->title)<p>{{ $revision->title }}</p>@endif
    <pre>{{ $revision->body }}</pre>
</article>
@endforeach
@include('forum.pager', ['rows' => $revisions])
@endsection
