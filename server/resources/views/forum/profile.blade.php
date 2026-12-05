@extends('forum.layout')
@section('title', $profile->display_name)
@section('forum')
<section class="forum-panel">
    <div class="forum-heading">
        <div>
            <h1>{{ $profile->display_name }}</h1>
            <small>@ {{ $profile->handle }}</small>
            @if($selected = $titles->firstWhere('id', $profile->selected_title))<p class="forum-chip">{{ $selected->{app()->getLocale()} }}</p>@endif
        </div>
        @include('account.avatar', ['avatarKey' => $profile->avatar_key, 'playerName' => $profile->display_name, 'large' => true])
    </div>
    <p>{{ $profile->bio }}</p>
    @if($showAbout)@include('account.about', ['about' => $profile->about, 'birthDate' => $birthDate, 'website' => $profile->website])@endif
    <p>{{ __('forum.joined') }} @include('forum.time', ['value' => $profile->created_at]) · {{ __('forum.reputation') }} {{ $profile->reputation }}</p>
    @if($titles->isNotEmpty())
    <ul class="forum-flat">
        @foreach($titles->take(5) as $title)<li>{{ $title->{app()->getLocale()} }} · {{ $title->{'description_'.app()->getLocale()} }}
            @if($title->public_reason)<p>{{ $title->public_reason }}</p>@endif</li>@endforeach
    </ul>
    @if($titles->count() > 5)
        <details><summary>{{ __('forum.more') }}</summary><ul class="forum-flat">@foreach($titles->skip(5) as $title)<li>{{ $title->{app()->getLocale()} }}</li>@endforeach</ul></details>
    @endif
    @endif
</section>
@include('account.activity')
<nav class="forum-actions forum-personal" aria-label="{{ __('forum.profile') }}">
    @foreach(['topics','replies'] as $name)
        <a @if($name === $tab) aria-current="page" @endif href="{{ route('forum.profile', ['handle' => $profile->handle, 'tab' => $name]) }}">{{ __('forum.'.$name) }}</a>
    @endforeach
</nav>
<div class="forum-panel forum-rows">
    @forelse($posts as $post)
        <article class="forum-list-row"><h2><a href="{{ route('forum.post', ['id' => $post->id]) }}">{{ $post->title }}</a></h2>@include('forum.time', ['value' => $post->published_at])</article>
    @empty <p>{{ __('forum.empty') }}</p> @endforelse
</div>
@include('forum.pager', ['rows' => $posts])
@endsection
