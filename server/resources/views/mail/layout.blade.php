<!doctype html>
<html lang="{{ $locale }}">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <meta name="color-scheme" content="dark">
    <meta name="supported-color-schemes" content="dark">
    <title>@yield('title') · {{ __('account-mail.brand', [], $locale) }}</title>
    <style>
        :root { color-scheme: dark; supported-color-schemes: dark; }
        @media screen and (max-width: 480px) {
            .mail-shell { padding: 14px 12px !important; }
            .mail-pad { padding-right: 22px !important; padding-left: 22px !important; }
            .mail-heading { font-size: 30px !important; line-height: 36px !important; }
        }
    </style>
</head>
<body bgcolor="#101d27" style="margin:0;padding:0;background:#101d27;color:#e6e9e5;font-family:Arial,Helvetica,sans-serif;-webkit-text-size-adjust:100%;">
    <div style="display:none;font-size:1px;color:#101d27;line-height:1px;max-height:0;max-width:0;opacity:0;overflow:hidden;mso-hide:all;">@yield('preview')</div>
    <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="#101d27">
        <tr>
            <td class="mail-shell" align="center" style="padding:34px 20px;">
                <!--[if mso]><table role="presentation" width="600" align="center" cellspacing="0" cellpadding="0" border="0"><tr><td><![endif]-->
                <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" bgcolor="#202c36" style="max-width:600px;background:#202c36;border:1px solid #4a626f;border-top:4px solid {{ $accent }};border-radius:8px;">
                    <tr>
                        <td class="mail-pad" bgcolor="#14212b" style="padding:21px 34px;border-bottom:1px solid #4a626f;">
                            <span style="font-size:19px;line-height:25px;font-weight:bold;color:#e6e9e5;">{{ __('account-mail.brand', [], $locale) }}</span>
                        </td>
                    </tr>
                    @yield('body')
                    @yield('art')
                    <tr>
                        <td class="mail-pad" bgcolor="#14212b" style="padding:18px 34px;border-top:1px solid #4a626f;color:#a8bdc5;font-size:13px;line-height:20px;">
                            Leocallidus Games
                        </td>
                    </tr>
                </table>
                <!--[if mso]></td></tr></table><![endif]-->
            </td>
        </tr>
    </table>
</body>
</html>
