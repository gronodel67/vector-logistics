<?php

namespace App\Forum;

use App\Http\Middleware\BrowserAccount;
use App\Models\User;
use Illuminate\Database\Query\Builder;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Illuminate\Support\Facades\DB;

final class ForumAccess
{
    public static function identity(Request $request): ?User
    {
        if (! config('online.features.accounts')) {
            return null;
        }
        $player = BrowserAccount::identity($request);
        if ($player || ! $request->session()->has('editorial_epoch')) {
            return $player;
        }
        $staff = Auth::guard('web')->user()?->fresh();

        return $staff && self::validStaff($staff) &&
            $request->session()->get('editorial_epoch') === (int) $staff->session_epoch &&
            self::grants($staff)->exists() ? $staff : null;
    }

    public static function validStaff(User $user): bool
    {
        return in_array($user->role, ['moderator', 'admin'], true) &&
            ! $user->closed_at && $user->email_verified_at && $user->totp_secret;
    }

    public static function grants(User $user): Builder
    {
        return DB::table('forum_staff_grants')->where('user_id', $user->id)->whereNull('revoked_at')
            ->when($user->role !== 'admin', fn ($query) => $query->whereNotNull('category'));
    }

    public static function staff(User $user, ?string $category = null): bool
    {
        return self::validStaff($user) && self::grants($user)
            ->where(fn ($query) => $query->whereNull('category')->when($category, fn ($q) => $q->orWhere('category', $category)))
            ->exists();
    }

    public static function sanctions(int $id): Builder
    {
        return DB::table('forum_sanctions')->where('user_id', $id)->whereNull('revoked_at')
            ->whereRaw('starts_at <= clock_timestamp()')->whereRaw('(ends_at IS NULL OR ends_at > clock_timestamp())');
    }

    public static function lockedIdentity(User $identity): User
    {
        $user = User::whereKey($identity->id)->lockForUpdate()->firstOrFail();
        abort_if($user->closed_at || ! $user->email_verified_at ||
            $user->session_epoch !== $identity->session_epoch, 403, __('forum.sign_in'));
        if ($user->role !== 'player') {
            abort_unless(self::validStaff($user) && self::grants($user)->exists(), 403);
        }

        return $user;
    }

    public static function mayPublish(User $user, object $category, bool $new = false): bool
    {
        return config('online.features.forum_write') && config('online.features.accounts') &&
            $category->writable && ! $category->archived &&
            (! $new || ! $category->staff_topics || self::staff($user, $category->key)) &&
            ! self::sanctions($user->id)->where(fn ($query) => $query->whereNull('category')->orWhere('category', $category->key))->exists();
    }

    public static function requireRules(User $user): void
    {
        $version = DB::table('forum_rules_versions')->max('id');
        abort_unless($version && DB::table('forum_rules_acceptances')->where('user_id', $user->id)->where('version', $version)->exists(),
            403, __('forum.accept_first'));
    }
}
