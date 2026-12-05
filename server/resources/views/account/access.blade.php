@extends('layout')
@section('wide', 'shell inner-page account-access')
@section('body')
<div class="account-access-grid">
    <picture class="account-diorama" aria-hidden="true">
        <source media="(min-width: 62rem)" srcset="{{ \App\Support\PortalAssets::url('harbor.webp') }}">
        <img width="1390" height="970" alt="" decoding="async">
    </picture>
    <div class="account-access-form">
        @yield('access-form')
    </div>
</div>
@endsection
