@extends('mail.layout')
@php($accent = '#42bfc1')
@section('title', $copy['title'])
@section('preview', $copy['intro'])
@section('body')
<tr>
    <td class="mail-pad" style="padding:28px 34px 30px;color:#e6e9e5;font-size:16px;line-height:25px;">
        <h1 class="mail-heading" style="margin:0 0 12px;font-size:32px;line-height:38px;">{{ $copy['title'] }}</h1>
        <p style="margin:0 0 18px;">{{ $copy['intro'] }}</p>
        @if(isset($details['code']))
            <p style="margin:0 0 18px;padding:13px 15px;background:#14212b;border:1px solid #4a626f;overflow-wrap:anywhere;word-break:break-all;font-size:{{ $purpose === 'game_login_code' ? '16px' : '25px' }};font-weight:bold;">{{ $details['code'] }}</p>
        @endif
        @foreach($details as $key => $value)
            @unless($key === 'code')
                <p style="margin:0 0 7px;"><strong>{{ __('security-mail.fields.'.$key, [], $locale) }}</strong> · {{ $value }}</p>
            @endunless
        @endforeach
        @if($purpose === 'new_login')
            <p style="font-size:13px;"><a href="https://db-ip.com/" style="color:#82e0dd;">IP Geolocation by DB-IP</a></p>
        @endif
        @if($url)
            <p style="margin:22px 0 10px;"><a href="{{ $url }}" style="display:inline-block;padding:12px 20px;background:#42bfc1;color:#101d27;font-weight:bold;text-decoration:none;border-radius:6px;">{{ $copy['action'] ?? __('security.support_case', [], $locale) }}</a></p>
            <p style="margin:12px 0 0;font-size:13px;overflow-wrap:anywhere;word-break:break-all;"><a href="{{ $url }}" style="color:#82e0dd;">{{ $url }}</a></p>
        @endif
    </td>
</tr>
@endsection
