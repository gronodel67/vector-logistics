@extends('mail.layout')
@php($accent = $purpose === 'reset' ? '#f6ad72' : '#42bfc1')

@section('title', $copy['subject'])
@section('preview', $copy['intro'])

@section('art')
    <tr>
        <td bgcolor="#14212b" style="padding:0;border-top:1px solid #4a626f;">
            <img src="{{ $message->embed(resource_path('mail/harbor.jpg')) }}" width="598" alt="" style="display:block;width:100%;max-width:598px;height:auto;border:0;">
        </td>
    </tr>
@endsection

@section('body')
    <tr>
        <td class="mail-pad" style="padding:28px 34px 26px;color:#e6e9e5;">
            <h1 class="mail-heading" style="margin:0 0 12px;font-size:34px;line-height:40px;font-weight:bold;color:#e6e9e5;">{{ $copy['title'] }}</h1>
            <p style="margin:0 0 21px;color:#e6e9e5;font-size:16px;line-height:25px;">{{ $copy['intro'] }}</p>
            <table role="presentation" cellpadding="0" cellspacing="0" border="0">
                <tr>
                    <td bgcolor="{{ $accent }}" style="border-radius:6px;mso-padding-alt:13px 22px;">
                        <a href="{{ $url }}" style="display:inline-block;padding:13px 22px;mso-padding-alt:0;color:#101d27;font-size:16px;line-height:20px;font-weight:bold;text-decoration:none;">{{ $copy['action'] }}</a>
                    </td>
                </tr>
            </table>
            <p style="margin:14px 0 0;color:#a8bdc5;font-size:14px;line-height:21px;">{{ $copy['expires'] }}</p>
        </td>
    </tr>
    <tr>
        <td class="mail-pad" style="padding:0 34px 27px;color:#a8bdc5;">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="#14212b" style="border:1px solid #4a626f;border-radius:6px;table-layout:fixed;">
                <tr>
                    <td style="padding:14px 15px;font-size:13px;line-height:20px;">
                        {{ __('account-mail.fallback', [], $locale) }}<br>
                        <a href="{{ $url }}" style="color:#82e0dd;text-decoration:underline;overflow-wrap:anywhere;word-break:break-all;">{{ $url }}</a>
                    </td>
                </tr>
            </table>
            <p style="margin:15px 0 0;font-size:13px;line-height:20px;color:#a8bdc5;">{{ $copy['ignore'] }}</p>
        </td>
    </tr>
@endsection
