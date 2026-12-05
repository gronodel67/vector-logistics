@extends('layout')
@section('wide', 'shell inner-page forum')
@push('styles')
<link rel="stylesheet" href="{{ \App\Support\PortalAssets::url('forum.css') }}">
<link rel="stylesheet" href="{{ \App\Support\PortalAssets::url('editor.css') }}">
@endpush
@section('body')
<span hidden data-csrf="{{ csrf_token() }}"></span>
<nav class="forum-nav" aria-label="{{ __('forum.name') }}">
    <a class="forum-home" href="{{ route('forum.index') }}">{{ __('forum.name') }}</a>
    <div class="forum-nav-links">
    @foreach(['index' => 'sections', 'tracker' => 'tracker', 'polls' => 'polls', 'rules' => 'rules'] as $page => $label)
        <a @if(request()->routeIs('forum.'.$page)) aria-current="page" @endif href="{{ route('forum.'.$page) }}">{{ __('forum.'.$label) }}</a>
    @endforeach
    @if(request()->user()?->email_verified_at)
        <a href="{{ route('forum.notifications') }}" @if(request()->routeIs('forum.notifications')) aria-current="page" @endif>
            {{ __('forum.notifications') }} <span data-forum-unread="{{ route('forum.unread') }}" aria-live="polite">{{ $forumUnread ?? 0 }}</span>
        </a>
        <a href="{{ route('forum.me') }}" @if(request()->routeIs('forum.me')) aria-current="page" @endif>{{ __('forum.me') }}</a>
        @if(request()->session()->has('editorial_epoch'))<a href="{{ route('forum.admin.index') }}">{{ __('forum.moderation') }}</a>@endif
    @endif
    </div>
    <form method="get" action="{{ route('forum.search') }}" role="search" class="forum-search">
        <label class="forum-sr" for="forum-search">{{ __('forum.search') }}</label>
        <input id="forum-search" type="search" name="q" minlength="2" maxlength="120" value="{{ request()->routeIs('forum.search') ? request('q', '') : '' }}" placeholder="{{ __('forum.search') }}">
        <button>{{ __('forum.search') }}</button>
    </form>
</nav>
@yield('forum')
@endsection
@push('scripts')
<script type="module" src="{{ \App\Support\PortalAssets::url('forum.js') }}"></script>
@endpush
