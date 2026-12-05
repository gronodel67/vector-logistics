@if($avatarKey)
    <img class="player-avatar @if($large ?? false) player-avatar-large @endif" src="{{ route('player.avatar', ['key' => $avatarKey], false) }}" width="36" height="36" alt="" loading="lazy" decoding="async">
@else
    <span class="player-avatar @if($large ?? false) player-avatar-large @endif" aria-hidden="true">{{ mb_strtoupper(mb_substr($playerName ?? '', 0, 2)) }}</span>
@endif
