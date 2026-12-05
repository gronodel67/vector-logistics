<nav class="forum-actions forum-personal" aria-label="{{ __('forum.me') }}">
    @foreach(['me' => 'profile', 'drafts' => 'drafts', 'notifications' => 'notifications', 'subscriptions' => 'subscriptions', 'sanctions' => 'sanctions'] as $name => $label)
        @if($name === 'sanctions' || ! request()->routeIs('forum.sanctions'))
        <a @if(request()->routeIs('forum.'.$name)) aria-current="page" @endif href="{{ route('forum.'.$name) }}">{{ __('forum.'.$label) }}</a>
        @endif
    @endforeach
</nav>
