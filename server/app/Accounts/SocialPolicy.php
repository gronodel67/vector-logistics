<?php

namespace App\Accounts;

use App\Models\User;
use Closure;
use Illuminate\Database\Query\Builder;
use Illuminate\Support\Facades\DB;

final class SocialPolicy
{
    public function players(): Builder
    {
        return DB::table('profiles as p')->join('users as u', 'u.id', '=', 'p.user_id')
            ->whereNull('u.closed_at')->whereNotNull('u.email_verified_at')->select('p.*');
    }

    public function participant(string $profileId): object
    {
        $profile = $this->players()->where('p.id', $profileId)->first();
        abort_unless($profile, 404);

        return $profile;
    }

    public function byHandle(string $handle): object
    {
        $profile = $this->players()->where('p.handle', strtolower($handle))->first();
        abort_unless($profile, 404);

        return $profile;
    }

    public function pair(int $first, int $second): array
    {
        return ['low_id' => min($first, $second), 'high_id' => max($first, $second)];
    }

    public function locked(array $accounts, Closure $operation): mixed
    {
        return DB::transaction(function () use ($accounts, $operation) {
            $ids = array_values(array_unique($accounts));
            // Every pair operation acquires user locks in ascending order.
            $count = User::whereIn('id', $ids)->whereNull('closed_at')->whereNotNull('email_verified_at')
                ->orderBy('id')->lockForUpdate()->get(['id'])->count();
            abort_unless($count === count($ids), 404);

            return $operation();
        }, 3);
    }

    public function blocked(int $first, int $second): bool
    {
        return DB::table('blocks')->where(['blocker_id' => $first, 'blocked_id' => $second])
            ->orWhere(['blocker_id' => $second, 'blocked_id' => $first])->exists();
    }

    public function unblocked(Builder $query, int $viewer, string $ownerColumn): Builder
    {
        return $query->whereNotExists(function (Builder $query) use ($viewer, $ownerColumn): void {
            $query->selectRaw('1')->from('blocks as relation')
                ->where(fn (Builder $q) => $q
                    ->where(fn (Builder $q) => $q->where('relation.blocker_id', $viewer)->whereColumn('relation.blocked_id', $ownerColumn))
                    ->orWhere(fn (Builder $q) => $q->where('relation.blocked_id', $viewer)->whereColumn('relation.blocker_id', $ownerColumn)));
        });
    }

    public function canView(int $viewer, object $profile, string $visibility): bool
    {
        $owner = (int) $profile->user_id;
        if ($viewer === $owner) {
            return true;
        }
        if ($this->blocked($viewer, $owner)) {
            return false;
        }

        return $visibility === 'players' || ($visibility === 'friends' && $this->areFriends($viewer, $owner));
    }

    public function areFriends(int $first, int $second): bool
    {
        return DB::table('friendships')->where($this->pair($first, $second))->where('state', 'accepted')->exists();
    }

    public function canWrite(int $viewer, object $profile): bool
    {
        $owner = (int) $profile->user_id;

        return $viewer === $owner || ($profile->comment_access === 'friends' &&
            $this->canView($viewer, $profile, $profile->profile_visibility) && $this->areFriends($viewer, $owner));
    }

    public static function card(object $profile, bool $portal = false): array
    {
        return ['id' => $profile->id, 'handle' => $profile->handle, 'displayName' => $profile->display_name, 'avatar' => (int) $profile->avatar]
            + ($portal ? ['avatarKey' => $profile->avatar_key] : []);
    }
}
