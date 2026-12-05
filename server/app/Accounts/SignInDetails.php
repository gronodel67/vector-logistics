<?php

namespace App\Accounts;

use App\Jobs\SendSecurityMail;
use App\Models\User;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Locale;

final class SignInDetails
{
    public static function device(string $agent): array
    {
        $browser = match (true) {
            str_contains($agent, 'Edg') => 'Edge',
            str_contains($agent, 'OPR') => 'Opera',
            str_contains($agent, 'Firefox'), str_contains($agent, 'FxiOS') => 'Firefox',
            str_contains($agent, 'Chrome'), str_contains($agent, 'CriOS') => 'Chrome',
            str_contains($agent, 'Safari') => 'Safari',
            default => '',
        };
        $platform = match (true) {
            str_contains($agent, 'Android') => 'Android',
            str_contains($agent, 'iPhone'), str_contains($agent, 'iPad') => 'iOS',
            str_contains($agent, 'Windows') => 'Windows',
            str_contains($agent, 'Macintosh') => 'macOS',
            str_contains($agent, 'Linux') => 'Linux',
            default => '',
        };
        return [$browser, $platform];
    }

    public static function notify(User $user, Request $request, ?string $game = null): void
    {
        $locale = app()->getLocale();
        $ip = (string) $request->ip();
        [$browser, $os] = self::device($request->userAgent() ?? '');
        $country = self::country($ip);
        $details = [
            'time' => now()->utc()->format('Y-m-d H:i').' UTC',
            'device' => $game ?? ($browser ?: __('security.unknown')),
            'os' => $os ?: __('security.unknown'),
            'location' => $country ? Locale::getDisplayRegion('und-'.$country, $locale)
                : (filter_var($ip, FILTER_VALIDATE_IP, FILTER_FLAG_GLOBAL_RANGE) ? __('security.unknown') : __('security.private_network')),
        ];
        DB::transaction(function () use ($user, $locale, $details): void {
            $current = User::whereKey($user->id)->whereNull('closed_at')->lockForUpdate()->first();
            if (! $current || (int) $current->session_epoch !== (int) $user->session_epoch) {
                return;
            }
            [, $secret] = SecurityTokens::issue($current, 'logout', 1440);
            $url = rtrim(config('app.url'), '/').'/account/security/sign-out?'.http_build_query(['token' => $secret, 'lang' => $locale]);
            foreach (array_unique(array_filter([$current->email, $current->recovery_email])) as $recipient) {
                SendSecurityMail::send($recipient, 'new_login', $url, $details, $locale);
            }
        });
    }

    public static function country(string $ip): ?string
    {
        if (! filter_var($ip, FILTER_VALIDATE_IP, FILTER_FLAG_GLOBAL_RANGE)) {
            return null;
        }
        $address = inet_pton($ip);
        $width = strlen($address);
        $path = resource_path('geo/country-'.($width === 4 ? 'v4' : 'v6').'.dat');
        if (! is_readable($path) || ! ($file = fopen($path, 'rb'))) {
            return null;
        }
        $size = $width * 2 + 2;
        $low = 0;
        $high = intdiv(fstat($file)['size'], $size) - 1;
        try {
            while ($low <= $high) {
                $index = intdiv($low + $high, 2);
                fseek($file, $index * $size);
                $row = fread($file, $size);
                if (strlen($row) !== $size) {
                    return null;
                }
                if (strcmp($address, substr($row, 0, $width)) < 0) {
                    $high = $index - 1;
                } elseif (strcmp($address, substr($row, $width, $width)) > 0) {
                    $low = $index + 1;
                } else {
                    $country = substr($row, -2);
                    return ctype_alpha($country) && $country !== 'ZZ' ? $country : null;
                }
            }
            return null;
        } finally {
            fclose($file);
        }
    }
}
