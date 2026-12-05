<form class="device-row" action="{{ $action }}" method="post">
    @csrf
    <div>
        <strong>{{ $device['device'] ?? __('profile.browser') }}</strong>
        @if($device['current']) <span class="device-current">{{ __('profile.current') }}</span>@endif
        @if($seen = $device['lastUsedAt'] ?? $device['issuedAt'] ?? null)
            <div class="field-hint">{{ __('profile.last_active') }} · <time data-device-time datetime="{{ $seen }}">{{ $seen }}</time></div>
        @endif
    </div>
    <button class="button">{{ __('profile.sign_out') }}</button>
</form>
