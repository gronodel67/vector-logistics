@extends('forum.layout')
@section('title', __('forum.sanctions'))
@section('forum')
@include('forum.me-nav')
<h1>{{ __('forum.sanctions') }}</h1>
<div class="forum-panel forum-rows">
@forelse($sanctions as $sanction)
    <article class="forum-list-row">
        <div><h2>{{ __('forum.'.$sanction->kind) }}</h2><p>{{ $sanction->reason }}</p><small>{{ $sanction->category ?? __('forum.global') }}</small></div>
        <div>@include('forum.time', ['value' => $sanction->starts_at]) · @if($sanction->ends_at) @include('forum.time', ['value' => $sanction->ends_at]) @else {{ __('forum.forever') }} @endif</div>
    </article>
@empty <p>{{ __('forum.empty') }}</p> @endforelse
</div>
@include('forum.support')
@endsection
