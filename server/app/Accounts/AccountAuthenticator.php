<?php

namespace App\Accounts;

use App\Models\User;
use Illuminate\Support\Facades\DB;
use PragmaRX\Google2FA\Google2FA;

final class AccountAuthenticator
{
    public function __construct(private Google2FA $totp) {}

    public function check(User $user, string $code, bool $allowRecovery = true): bool
    {
        if (preg_match('/^[0-9]{6}$/D', $code)) {
            $counter = $this->totp->verifyKeyNewer($user->totp_secret, $code, (int) $user->totp_counter, 1);
            if ($counter !== false) {
                $user->forceFill(['totp_counter' => $counter])->save();
                return true;
            }
        } elseif ($allowRecovery && preg_match('/^[a-f0-9]{4}-?[a-f0-9]{4}-?[a-f0-9]{4}$/iD', $code)) {
            $hash = SecurityTokens::hash(strtolower(str_replace('-', '', $code)), 'recovery:'.$user->id);
            return DB::table('account_recovery_codes')->where(['user_id' => $user->id, 'code_hash' => $hash])->delete() === 1;
        }
        return false;
    }

    public function rotateCodes(User $user): array
    {
        DB::table('account_recovery_codes')->where('user_id', $user->id)->delete();
        $rows = [];
        $codes = [];
        for ($i = 0; $i < 10; $i++) {
            $code = bin2hex(random_bytes(6));
            $codes[] = implode('-', str_split($code, 4));
            $rows[] = ['user_id' => $user->id, 'code_hash' => SecurityTokens::hash($code, 'recovery:'.$user->id)];
        }
        DB::table('account_recovery_codes')->insert($rows);
        return $codes;
    }

    public static function remove(User $user): void
    {
        $user->forceFill(['totp_secret' => null, 'totp_counter' => null])->save();
        DB::table('account_recovery_codes')->where('user_id', $user->id)->delete();
    }
}
