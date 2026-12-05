@extends('forum.layout')
@section('title', __('forum.rules'))
@section('forum')
<h1>{{ __('forum.rules') }}</h1>
<section class="forum-panel">
    @if($rules)
        <p>{{ $rules->{app()->getLocale()} }}</p>
        @if(request()->user()?->email_verified_at && config('online.features.forum_write'))
            <form method="post" action="{{ route('forum.accept') }}">
                @csrf
                <input type="hidden" name="version" value="{{ $rules->id }}">
                <button class="primary">{{ __('forum.accept') }}</button>
            </form>
        @endif
    @else <p>{{ __('forum.empty') }}</p> @endif
    @include('forum.support')
</section>
@endsection
