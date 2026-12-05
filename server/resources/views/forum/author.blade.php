@if($handle)
<a class="player-identity" href="{{ route('forum.profile', ['handle' => $handle]) }}">@include('account.avatar', ['avatarKey' => $avatarKey ?? null, 'playerName' => $name]){{ $name }}</a>
@else
{{ __('forum.deleted') }}
@endif
