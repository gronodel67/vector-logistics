<?php

namespace App\Leaderboard;

use App\Models\User;
use Illuminate\Database\Query\Builder;
use Illuminate\Support\Facades\DB;

final class LeaderboardModeration
{
    public static function activeBans(): Builder
    {
        return DB::table('leaderboard_bans')->whereNull('lifted_at');
    }

    public static function banned(int $user): bool
    {
        return self::activeBans()->where('user_id', $user)->exists();
    }

    public function change(User $operator, string $profile, bool $ban, string $reason): void
    {
        $subject = DB::table('profiles')->where('id', $profile)->value('user_id');
        abort_unless($subject, 404);
        DB::transaction(function () use ($operator, $subject, $ban, $reason) {
            $users = User::whereIn('id', [$operator->id, $subject])->orderBy('id')->lockForUpdate()->get()->keyBy('id');
            $actor = $users->get($operator->id);
            $player = $users->get($subject);
            abort_unless($actor && $actor->email_verified_at && ! $actor->closed_at &&
                in_array($actor->role, ['admin', 'moderator'], true), 403);
            abort_unless($player && ! $player->closed_at && $player->role === 'player', 404);
            $active = self::activeBans()->where('user_id', $subject);
            if ($ban && ! $active->exists()) {
                DB::table('leaderboard_bans')->insert(['user_id' => $subject, 'operator_id' => $actor->id,
                    'reason' => $reason, 'created_at' => now()]);
                Attempts::revokePending($subject, 'leaderboard_banned');
            } elseif (! $ban) {
                $active->update(['lifted_at' => now(), 'lifted_by' => $actor->id, 'lift_reason' => $reason]);
            }
        }, 3);
    }
}
