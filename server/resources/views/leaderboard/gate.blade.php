<div role="status">
    @if(!$enabled)
        <p>{{ __('leaderboard.disabled') }}</p>
    @elseif(!$identity)
        <a class="button" href="{{ $login }}">{{ __('leaderboard.signIn') }}</a>
    @else
        <a class="button" href="/account?lang={{ app()->getLocale() }}">{{ __('leaderboard.verify') }}</a>
    @endif
</div>
