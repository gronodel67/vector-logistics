<label>{{ __('security.current_password') }} <input name="password" type="password" maxlength="128" autocomplete="current-password" required></label>
@if($user->totp_secret)
    <label>{{ __('security.factor') }} <input name="factor" maxlength="20" autocomplete="off" required></label>
@endif
