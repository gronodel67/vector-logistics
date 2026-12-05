@extends('account.access')
@php($title = __('security.'.$action))
@section('title', $title)
@section('access-form')
<h1>{{ $title }}</h1>
@if($action === 'sign-out')<p>{{ __('security.signout_hint') }}</p>@endif
<form class="panel form-grid" method="post" action="{{ $action === 'support-reset' ? '/account/support-reset' : '/account/security/'.$action }}">
    @csrf
    <input type="hidden" name="token" value="{{ $token }}">
    @if($action !== 'sign-out')
        <label>{{ __('security.new_password') }} <input name="password" type="password" minlength="12" maxlength="128" autocomplete="new-password" required></label>
        <label>{{ __('security.repeat_password') }} <input name="password_confirmation" type="password" minlength="12" maxlength="128" autocomplete="new-password" required></label>
    @endif
    <button class="button primary">{{ __('security.confirm') }}</button>
</form>
@endsection
