<span class="leaderboard-avatar @if($large ?? false) leaderboard-avatar-large @endif" aria-hidden="true">
    @include('portal.icon', ['icon' => 'account'])
    @if($player['avatarKey'])
        <img src="{{ $base }}/avatars/{{ $player['profileId'] }}/{{ $player['avatarKey'] }}" alt="" loading="lazy" decoding="async">
    @endif
</span>
