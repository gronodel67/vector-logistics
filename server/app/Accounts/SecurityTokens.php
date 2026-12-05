<?php

namespace App\Accounts;

use App\Models\User;
use Illuminate\Database\Query\Builder;
use Illuminate\Support\Facades\Crypt;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;

final class SecurityTokens
{
    public static function issue(User $user, string $purpose, int $minutes, array $payload = [], bool $numeric = false): array
    {
        $id = (string) Str::uuid();
        $secret = $numeric ? str_pad((string) random_int(0, 999999), 6, '0', STR_PAD_LEFT) : bin2hex(random_bytes(32));
        DB::table('account_security_tokens')->insert([
            'id' => $id, 'user_id' => $user->id, 'purpose' => $purpose,
            'secret_hash' => self::hash($secret, $numeric ? $id : $purpose),
            'payload' => Crypt::encryptString(json_encode($payload, JSON_THROW_ON_ERROR)),
            'epoch' => $user->session_epoch, 'expires_at' => now()->addMinutes($minutes),
        ]);
        return [$id, $secret];
    }

    public static function hash(string $value, string $scope): string
    {
        return hash_hmac('sha256', $scope.'|'.$value, config('app.key'));
    }

    public static function active(string $purpose): Builder
    {
        return DB::table('account_security_tokens')->where('purpose', $purpose)->where('expires_at', '>', now());
    }

    public static function payload(object $row): array
    {
        return json_decode(Crypt::decryptString($row->payload), true, flags: JSON_THROW_ON_ERROR);
    }

    public static function matchCode(object $row, string $code): bool
    {
        if ($row->attempts >= 5) {
            return false;
        }
        if (hash_equals($row->secret_hash, self::hash($code, $row->id))) {
            return true;
        }
        DB::table('account_security_tokens')->where('id', $row->id)->increment('attempts');
        return false;
    }

    public static function consume(string $purpose, string $secret, callable $action): bool
    {
        $query = self::active($purpose)->where('secret_hash', self::hash($secret, $purpose));
        $target = (clone $query)->value('user_id');
        if (! $target) {
            return false;
        }
        return DB::transaction(function () use ($query, $target, $action): bool {
            $user = User::whereKey($target)->whereNull('closed_at')->lockForUpdate()->first();
            $row = $query->lockForUpdate()->first();
            if (! $user || ! $row || (int) $row->epoch !== (int) $user->session_epoch || ! $action($user, self::payload($row))) {
                return false;
            }
            DB::table('account_security_tokens')->where('id', $row->id)->delete();
            return true;
        }, 3);
    }
}
