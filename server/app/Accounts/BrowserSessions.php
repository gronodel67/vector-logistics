<?php

namespace App\Accounts;

use App\Models\User;
use Carbon\CarbonImmutable;
use Illuminate\Database\Query\Builder;
use Illuminate\Support\Facades\DB;

final class BrowserSessions
{
    private const HASH_SQL = "encode(sha256(convert_to(s.id, 'UTF8')), 'hex')";

    public function list(User $user, string $current): array
    {
        return $this->active($user)->orderByDesc('last_activity')->get()->map(fn ($session) => [
            'id' => hash('sha256', $session->id),
            'device' => $this->device($session->user_agent ?? ''),
            'current' => $session->id === $current,
            'lastUsedAt' => CarbonImmutable::createFromTimestampUTC($session->last_activity)->toIso8601ZuluString(),
        ])->all();
    }

    public function revoke(User $user, string $hash): void
    {
        DB::transaction(function () use ($user, $hash): void {
            $session = $this->active($user)->whereRaw(self::HASH_SQL.' = ?', [$hash])->lockForUpdate()->first();
            abort_unless($session, 404);
            DB::table('revoked_browser_sessions')->insert([
                'session_hash' => $hash, 'expires_at' => now()->addMinutes(config('session.lifetime'))->addDay(),
            ]);
            DB::table(config('session.table'))->where('id', $session->id)->delete();
        }, 3);
    }

    public static function isRevoked(string $id): bool
    {
        return DB::table('revoked_browser_sessions')->where('session_hash', hash('sha256', $id))->exists();
    }

    private function active(User $user): Builder
    {
        return DB::table(config('session.table').' as s')->where('s.user_id', $user->id)
            ->where('s.last_activity', '>=', now()->subMinutes(config('session.lifetime'))->timestamp)
            ->whereNotExists(fn (Builder $query) => $query->from('revoked_browser_sessions as r')
                ->whereRaw('r.session_hash = '.self::HASH_SQL));
    }

    private function device(string $agent): ?string
    {
        return implode(' · ', array_filter(SignInDetails::device($agent))) ?: null;
    }
}
