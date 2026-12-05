@extends('account.access')
@section('title', __('security.login_code'))
@section('access-form')
<h1>{{ __('security.login_code') }}</h1>
@if($challenge)
    <p>{{ __('security.login_explanation') }}</p>
    <form class="panel form-grid" method="post" action="/account/login/code">
        @csrf
        <label>{{ __('security.email_code') }} <input name="code" inputmode="numeric" pattern="[0-9]{6}" minlength="6" maxlength="6" autocomplete="one-time-code" required autofocus></label>
        @if($challenge['totp'])
            <label>{{ __('security.factor') }} <input name="factor" maxlength="20" autocomplete="off" required></label>
        @endif
        <button class="button primary">{{ __('security.confirm') }}</button>
    </form>
@else
    <p>{{ __('security.invalid_code') }}</p>
@endif
<a href="{{ ($challenge['role'] ?? 'player') === 'player' ? '/account/login' : '/admin/login' }}">{{ __('security.restart_login') }}</a>
@endsection
