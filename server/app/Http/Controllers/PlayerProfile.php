<?php

namespace App\Http\Controllers;

use App\Accounts\AccountService;
use App\Accounts\SocialPolicy;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;
use Illuminate\Validation\ValidationException;

final class PlayerProfile
{
    public function details(Request $request, SocialPolicy $policy)
    {
        $input = $request->validate([
            'about' => ['nullable', 'string', 'max:1200'],
            'birth_date' => ['nullable', 'date_format:Y-m-d', 'after_or_equal:1900-01-01', 'before_or_equal:today'],
            'show_birth_date' => ['sometimes', 'boolean'],
            'website' => ['nullable', 'string', 'max:500', 'url:http,https'],
        ]);
        $website = $input['website'] ?? null;
        if ($website && (parse_url($website, PHP_URL_USER) !== null || parse_url($website, PHP_URL_PASS) !== null)) {
            throw ValidationException::withMessages(['website' => __('profile.website_invalid')]);
        }
        $id = $request->user()->id;
        $policy->locked([$id], fn () => DB::table('profiles')->where('user_id', $id)->update([
            'about' => AccountService::text($input['about'] ?? ''),
            'birth_date' => $input['birth_date'] ?? null,
            'show_birth_date' => ! empty($input['birth_date']) && $request->boolean('show_birth_date'),
            'website' => $website,
        ]));
        return redirect('/account#profile-details')->with('notice', __('profile.saved'));
    }

    public function uploadAvatar(Request $request, SocialPolicy $policy)
    {
        $file = $request->validate([
            'avatar' => ['required', 'file', 'max:2048', 'mimetypes:image/jpeg,image/png,image/webp',
                'dimensions:min_width=64,min_height=64,max_width=2048,max_height=2048'],
        ], [
            'avatar.file' => __('profile.avatar_invalid'), 'avatar.max' => __('profile.avatar_invalid'),
            'avatar.mimetypes' => __('profile.avatar_invalid'), 'avatar.dimensions' => __('profile.avatar_invalid'),
        ])['avatar'];
        $source = @imagecreatefromstring($file->get());
        if (! $source) {
            throw ValidationException::withMessages(['avatar' => __('profile.avatar_invalid')]);
        }
        $width = imagesx($source);
        $height = imagesy($source);
        $side = min($width, $height);
        $portrait = imagecreatetruecolor(256, 256);
        abort_unless($portrait, 503);
        imagealphablending($portrait, false);
        imagesavealpha($portrait, true);
        abort_unless(imagecopyresampled($portrait, $source, 0, 0, intdiv($width - $side, 2),
            intdiv($height - $side, 2), 256, 256, $side, $side), 503);
        ob_start();
        try {
            $encoded = imagewebp($portrait, null, 86);
            $image = ob_get_contents();
        } finally {
            ob_end_clean();
        }
        abort_unless($encoded && $image && strlen($image) <= 300_000, 503);

        $id = $request->user()->id;
        $policy->locked([$id], function () use ($id, $image): void {
            abort_unless(DB::table('profiles')->where('user_id', $id)->update(['avatar_key' => Str::uuid()]), 404);
            DB::table('profile_avatars')->updateOrInsert(['user_id' => $id], ['webp' => base64_encode($image)]);
        });

        return redirect('/account#avatar')->with('notice', __('profile.saved'));
    }

    public function removeAvatar(Request $request, SocialPolicy $policy)
    {
        $id = $request->user()->id;
        $policy->locked([$id], function () use ($id): void {
            DB::table('profiles')->where('user_id', $id)->update(['avatar_key' => null]);
            DB::table('profile_avatars')->where('user_id', $id)->delete();
        });
        return redirect('/account#avatar')->with('notice', __('profile.saved'));
    }

    public function avatar(Request $request, string $key)
    {
        $image = DB::table('profiles as p')->join('users as u', 'u.id', '=', 'p.user_id')
            ->join('profile_avatars as a', 'a.user_id', '=', 'p.user_id')->where('p.avatar_key', $key)
            ->whereNull('u.closed_at')->whereNotNull('u.email_verified_at')->value('a.webp');
        abort_unless($image, 404);
        $response = response(base64_decode($image, true), 200, [
            'Content-Type' => 'image/webp', 'X-Content-Type-Options' => 'nosniff',
            'Cache-Control' => 'private, must-revalidate, max-age=0',
        ])->setEtag($key);
        $response->isNotModified($request);
        return $response;
    }
}
