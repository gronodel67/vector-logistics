@extends('layout')
@section('title', __('security.title'))
@section('body')
<h1>{{ __('security.title') }}</h1>
<p><a href="/account">{{ __('security.back') }}</a></p>
<div class="security-grid">
    <section class="panel">
        <h2>{{ __('security.totp') }}</h2>
        @if($user->totp_secret)
            <p class="notice">{{ __('security.totp_enabled') }}</p>
            <p>{{ __('security.codes_warning') }}</p>
            <details class="security-option">
                <summary>{{ __('security.replace_codes') }}</summary>
                <form method="post" action="/account/security/totp/codes" class="form-grid">
                    @csrf
                    @include('account.security-proof')
                    <button class="button">{{ __('security.download_codes') }}</button>
                </form>
            </details>
            <details class="security-option">
                <summary>{{ __('security.disable_totp') }}</summary>
                <form method="post" action="/account/security/totp/disable" class="form-grid">
                    @csrf
                    @include('account.security-proof')
                    <button class="button">{{ __('security.disable_totp') }}</button>
                </form>
            </details>
        @elseif($setup)
            <p>{{ __('security.setup_hint') }}</p>
            <p class="security-secret"><code data-totp-key>{{ $setup['secret'] }}</code></p>
            <form method="post" action="/account/security/totp/confirm" class="form-grid">
                @csrf
                <label>{{ __('security.authenticator_code') }} <input name="factor" inputmode="numeric" pattern="[0-9]{6}" maxlength="6" autocomplete="off" required></label>
                <button class="button primary">{{ __('security.confirm_download') }}</button>
            </form>
        @else
            <p>{{ __('security.totp_hint') }}</p>
            <form method="post" action="/account/security/totp/start" class="form-grid">
                @csrf
                @include('account.security-proof')
                <button class="button primary">{{ __('security.enable_totp') }}</button>
            </form>
        @endif
    </section>
    <section class="panel">
        <h2>{{ __('security.backup') }}</h2>
        <p>{{ __('security.backup_hint') }}</p>
        @if($user->recovery_email)<p><strong>{{ $user->recovery_email }}</strong></p>@endif
        @if($backupPending)
            <form method="post" action="/account/security/backup/confirm" class="form-grid">
                @csrf
                <label>{{ __('security.email_code') }} <input name="code" inputmode="numeric" pattern="[0-9]{6}" maxlength="6" autocomplete="one-time-code" required></label>
                <button class="button primary">{{ __('security.confirm') }}</button>
            </form>
        @endif
        <details class="security-option" @if(!$user->recovery_email && !$backupPending) open @endif>
            <summary>{{ __('security.backup_change') }}</summary>
            <form method="post" action="/account/security/backup/start" class="form-grid">
                @csrf
                <label>{{ __('security.backup') }} <input name="email" type="email" maxlength="254" autocomplete="off" required></label>
                @include('account.security-proof')
                <button class="button">{{ __('security.send_code') }}</button>
            </form>
        </details>
        @if($user->recovery_email)
            <details class="security-option">
                <summary>{{ __('security.backup_remove') }}</summary>
                <form method="post" action="/account/security/backup/remove" class="form-grid">
                    @csrf
                    @include('account.security-proof')
                    <button class="button">{{ __('security.backup_remove') }}</button>
                </form>
            </details>
        @endif
    </section>
</div>
<section class="panel">
    <h2>{{ __('security.game_code') }}</h2>
    <p>{{ __('security.game_hint') }}</p>
    @if($gameCode)<p class="security-secret"><code>{{ $gameCode }}</code></p>@endif
    <form method="post" action="/account/security/game-code" class="form-grid">
        @csrf
        @include('account.security-proof')
        <button class="button">{{ __('security.game_code') }}</button>
    </form>
</section>
@endsection
