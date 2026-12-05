<?php

namespace App\Accounts;

use App\Http\ApiErrors;
use App\Jobs\SendAccountLink;
use App\Models\User;
use Carbon\CarbonImmutable;
use Illuminate\Database\UniqueConstraintViolationException;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Hash;
use Illuminate\Support\Facades\Validator;
use Illuminate\Support\Str;
use Normalizer;

final class AccountService
{
    public function register(array $input): void
    {
        $data = Validator::make($input, [
            'email' => ['required', 'email:rfc', 'max:254'],
            'handle' => ['required', 'string', 'regex:/^[A-Za-z0-9_]{3,24}$/D'],
            'displayName' => ['required', 'string', 'max:32', 'regex:/^[\p{Latin}\p{Cyrillic}\p{M}0-9 ._-]+$/uD'],
            'password' => ['required', 'string', 'min:12', 'max:128'],
        ])->validate();
        $data['email'] = self::email($data['email']);
        $data['handle'] = strtolower($data['handle']);
        $data['displayName'] = self::text($data['displayName']);

        try {
            $this->create($data);
        } catch (UniqueConstraintViolationException) {
            throw new ApiErrors(409, 'registration_conflict');
        }
    }

    public function requestReset(string $email): void
    {
        $user = User::whereEmail(self::email($email))->whereNull('closed_at')->first();
        if ($user) $this->issue($user, 'reset');
    }

    public function gameSessions(User $user, ?int $current = null): array
    {
        return $user->tokens()->where('expires_at', '>', now())->orderByDesc('id')->get()->map(
            fn ($session) => [
                'id' => $session->id, 'device' => $session->name, 'current' => $current === $session->id,
                'issuedAt' => CarbonImmutable::parse($session->created_at)->utc()->toIso8601ZuluString(),
                'expiresAt' => CarbonImmutable::parse($session->expires_at)->utc()->toIso8601ZuluString(),
                'lastUsedAt' => $session->last_used_at ? CarbonImmutable::parse($session->last_used_at)->utc()->toIso8601ZuluString() : null,
            ],
        )->all();
    }

    public function revokeGameSession(User $user, string $id, ?int $current = null): void
    {
        $query = $user->tokens();
        if ($id === 'others' && $current !== null) {
            $query->where('id', '!=', $current)->delete();
        } elseif (ctype_digit($id) && strlen($id) <= 18) {
            abort_unless($query->where('id', $id)->delete(), 404);
        } else {
            abort(404);
        }
    }

    public function export(User $user): array
    {
        $data = ['schema' => 1, 'account' => $this->view($user, portal: true),
            'consents' => DB::table('consents')->where('user_id', $user->id)->get(['purpose', 'version', 'granted', 'changed_at'])];
        foreach (['profile_comments' => 'author_id', 'run_summaries' => 'user_id', 'cloud_slots' => 'user_id'] as $table => $column) {
            if (DB::getSchemaBuilder()->hasTable($table)) {
                $data[$table] = DB::table($table)->where($column, $user->id)->limit(10000)->get();
            }
        }

        if (DB::getSchemaBuilder()->hasTable('leaderboard_attempts')) {
            $data['leaderboard_attempts'] = DB::table('leaderboard_attempts as a')
                ->leftJoin('leaderboard_verified_runs as r', 'a.id', '=', 'r.attempt_id')
                ->where('a.user_id', $user->id)->orderBy('a.issued_at')->limit(10000)->get([
                    'a.id', 'a.challenge_id', 'a.state', 'a.reason', 'a.issued_at', 'a.expires_at', 'a.accepted_at',
                    'r.won', 'r.eligible', 'r.terminal_tick', 'r.product', 'r.delivered', 'r.revenue', 'r.final_hash', 'r.verified_at',
                ]);
        }

        return $data;
    }

    public function create(array $data): User
    {
        return DB::transaction(function () use ($data) {
            $user = User::create(['name' => $data['displayName'], 'email' => $data['email'], 'password' => $data['password']]);
            DB::table('profiles')->insert([
                'user_id' => $user->id, 'id' => Str::uuid(), 'handle' => $data['handle'], 'display_name' => $data['displayName'],
            ]);
            $this->issue($user, 'verify', true);

            return $user;
        });
    }

    public static function email(string $email): string
    {
        return mb_strtolower(trim($email), 'UTF-8');
    }

    public static function text(string $text): string
    {
        return Normalizer::normalize(trim($text), Normalizer::FORM_C) ?: trim($text);
    }

    public function authenticate(string $email, string $password): User
    {
        $user = User::whereEmail(self::email($email))->whereNull('closed_at')->first();
        if (! $user || ! Hash::check($password, $user->password)) {
            throw new ApiErrors(401, 'invalid_credentials');
        }
        if (Hash::needsRehash($user->password)) {
            User::whereKey($user->id)->where('password', $user->password)->update(['password' => Hash::make($password)]);
        }

        return $user;
    }

    public function issue(User $user, string $purpose, bool $first = false): bool
    {
        return DB::transaction(function () use ($user, $purpose, $first) {
            $account = User::whereKey($user->id)->whereNull('closed_at')->lockForUpdate()->first();
            if (! $account || ($purpose === 'verify' && $account->email_verified_at)) {
                return false;
            }
            $query = DB::table('account_codes')->where('user_id', $user->id)->where('purpose', $purpose);
            if (! $first && $query->where('issued_at', '>', now()->subSeconds(60))->exists()) {
                return false;
            }
            $token = bin2hex(random_bytes(32));
            DB::table('account_codes')->updateOrInsert(['user_id' => $user->id, 'purpose' => $purpose], [
                'hash' => hash('sha256', $token),
                'issued_at' => now(),
                'expires_at' => $purpose === 'verify' ? now()->addDay() : now()->addMinutes(30),
            ]);
            SendAccountLink::dispatch($user->id, $purpose, $token, app()->getLocale())->onQueue('system')->afterCommit();

            return true;
        });
    }

    public function complete(string $purpose, string $token, ?string $password): bool
    {
        $hash = hash('sha256', $token);
        $subject = DB::table('account_codes')->where('purpose', $purpose)->where('hash', $hash)->value('user_id');
        if (! $subject) {
            return false;
        }

        return DB::transaction(function () use ($subject, $purpose, $hash, $password) {
            $user = User::whereKey($subject)->whereNull('closed_at')->lockForUpdate()->first();
            $code = DB::table('account_codes')->where('user_id', $subject)->where('purpose', $purpose)
                ->where('hash', $hash)->where('expires_at', '>', now());
            if (! $user || $code->delete() !== 1) {
                return false;
            }
            if ($purpose === 'verify') {
                $user->forceFill(['email_verified_at' => now()])->save();
            } else {
                $user->forceFill(['password' => $password])->save();
                $this->revokeLocked($user);
            }

            return true;
        });
    }

    public function signIn(User $authenticated, string $device): array
    {
        return DB::transaction(function () use ($authenticated, $device) {
            $user = User::whereKey($authenticated->id)->whereNull('closed_at')->lockForUpdate()->first();
            if (! $user || (int) $user->session_epoch !== (int) $authenticated->session_epoch) {
                throw new ApiErrors(401, 'invalid_credentials');
            }
            $expires = CarbonImmutable::now('UTC')->addDays(30);
            $session = $user->createToken($device, ['game'], $expires);

            return ['token' => $session->plainTextToken, 'expiresAt' => $expires->toIso8601ZuluString(), 'account' => $this->view($user)];
        });
    }

    public function view(User $user, bool $portal = false): array
    {
        $profile = DB::table('profiles')->where('user_id', $user->id)->first();

        return [
            'id' => (int) $user->id, 'email' => $user->email, 'verified' => (bool) $user->email_verified_at,
            'profile' => $profile ? [
                'id' => $profile->id, 'handle' => $profile->handle, 'displayName' => $profile->display_name,
                'avatar' => $profile->avatar, 'bio' => $profile->bio, 'searchable' => $profile->searchable,
                'profileVisibility' => $profile->profile_visibility, 'statisticsVisibility' => $profile->statistics_visibility,
                'commentAccess' => $profile->comment_access,
            ] + ($portal ? [
                'avatarKey' => $profile->avatar_key, 'about' => $profile->about, 'birthDate' => $profile->birth_date,
                'showBirthDate' => $profile->show_birth_date, 'website' => $profile->website,
            ] : []) : null,
        ];
    }

    public function close(User $identity, string $password): void
    {
        DB::transaction(function () use ($identity, $password) {
            $user = User::whereKey($identity->id)->whereNull('closed_at')->lockForUpdate()->first();
            if (! $user || ! Hash::check($password, $user->password)) {
                throw new ApiErrors(403, 'invalid_credentials');
            }
            $user->forceFill(['closed_at' => now(), 'session_epoch' => $user->session_epoch + 1, 'remember_token' => null])->save();
            DB::table('account_deletions')->insert(['user_id' => $user->id, 'requested_at' => now()]);
            if (DB::getSchemaBuilder()->hasTable('leaderboard_attempts')) {
                DB::table('leaderboard_attempts')->where('user_id', $user->id)->delete();
                DB::table('leaderboard_entries')->where('user_id', $user->id)->delete();
            }
            DB::table('account_codes')->where('user_id', $user->id)->delete();
            $this->revoke($user);
        });
    }

    public function revokeAll(User $identity): void
    {
        DB::transaction(function () use ($identity): void {
            $user = User::whereKey($identity->id)->whereNull('closed_at')->lockForUpdate()->firstOrFail();
            $this->revokeLocked($user);
        });
    }

    public function revokeLocked(User $user): void
    {
        $user->forceFill(['session_epoch' => $user->session_epoch + 1, 'remember_token' => null])->save();
        $this->revoke($user);
    }

    private function revoke(User $user): void
    {
        $user->tokens()->delete();
        DB::table(config('session.table'))->where('user_id', $user->id)->delete();
    }
}
