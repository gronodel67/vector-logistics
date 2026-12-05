<?php

namespace App\Leaderboard;

use App\Accounts\SocialPolicy;
use App\Http\ApiErrors;
use App\Models\User;
use Carbon\CarbonImmutable;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;
use Symfony\Component\Process\Exception\ExceptionInterface as ProcessException;
use Symfony\Component\Process\Process;

final class Attempts
{
    public const MAX_BYTES = 4 * 1024 * 1024;
    private const MAX_STORED_REPLAYS = 32;
    private const PENDING = ['queued', 'verifying', 'retryable'];
    private const CANCELABLE = ['issued', ...self::PENDING];

    public function __construct(private readonly Leaderboard $board, private readonly SocialPolicy $social) {}

    public function consent(int $viewer, bool $enabled): array
    {
        return $this->social->locked([$viewer], function () use ($viewer, $enabled) {
            $this->feature();
            if ($enabled) $this->checkBan($viewer);
            DB::table('consents')->updateOrInsert(['user_id' => $viewer, 'purpose' => 'leaderboard'],
                ['version' => Leaderboard::CONSENT, 'granted' => $enabled, 'changed_at' => now()]);
            if (! $enabled) {
                DB::table('consents')->where(['user_id' => $viewer, 'purpose' => Leaderboard::GUEST_CONSENT, 'granted' => true])
                    ->update(['granted' => false, 'changed_at' => now()]);
                self::revokePending($viewer, 'consent_revoked');
            }

            return $this->board->participation($viewer);
        });
    }

    public static function revokePending(int $viewer, string $reason): void
    {
        $attempts = DB::table('leaderboard_attempts')->where('user_id', $viewer)->whereIn('state', self::CANCELABLE);
        DB::table('leaderboard_replays')->whereIn('attempt_id', (clone $attempts)->select('id'))->delete();
        $attempts->update(['state' => 'revoked', 'reason' => $reason, 'lease_id' => null, 'lease_until' => null]);
    }

    public function issue(int $viewer, string $challengeId, ?string $replace): array
    {
        return $this->social->locked([$viewer], function () use ($viewer, $challengeId, $replace) {
            $this->admit($viewer);
            $challenge = $this->board->challenge($challengeId);
            abort_unless($challenge, 404);
            $issued = DB::table('leaderboard_attempts')->where(['user_id' => $viewer, 'state' => 'issued']);
            (clone $issued)->where('expires_at', '<=', now())->update(['state' => 'expired', 'reason' => 'attempt_expired']);
            $previous = $issued->value('id');
            if ($previous !== null && $previous !== $replace || $previous === null && $replace !== null) {
                throw new ApiErrors(409, 'attempt_conflict', ['issuedAttemptId' => $previous]);
            }
            if ($previous) $issued->update(['state' => 'revoked', 'reason' => 'attempt_replaced']);
            $row = ['id' => (string) Str::uuid(), 'user_id' => $viewer, 'challenge_id' => $challengeId,
                'config_hash' => $challenge->config_hash, 'state' => 'issued', 'consent_version' => Leaderboard::CONSENT,
                'issued_at' => now(), 'expires_at' => now()->addDays(7)];
            DB::table('leaderboard_attempts')->insert($row);

            return $this->status((object) $row) + ['configuration' => array_combine(
                array_map('lcfirst', array_keys($this->board->configuration($challenge))), array_values($this->board->configuration($challenge)))];
        });
    }

    public function inspect(int $viewer, string $id): array
    {
        return $this->social->locked([$viewer], function () use ($viewer, $id) {
            $this->feature();
            $row = $this->owned($viewer, $id);
            if ($row->state === 'issued' && CarbonImmutable::parse($row->expires_at)->isPast()) {
                $row->state = 'expired';
                $row->reason = 'attempt_expired';
                DB::table('leaderboard_attempts')->where('id', $id)->update(['state' => $row->state, 'reason' => $row->reason]);
            }

            return $this->status($row);
        });
    }

    public function upload(int $viewer, string $id, string $key, string $body): array
    {
        $sha = hash('sha256', $body);
        return $this->social->locked([$viewer], function () use ($viewer, $id, $key, $body, $sha) {
            $this->admit($viewer);
            $row = $this->owned($viewer, $id);
            $challenge = $this->board->challenge($row->challenge_id);
            if (! $challenge || $challenge->config_hash !== $row->config_hash || $row->consent_version !== Leaderboard::CONSENT) {
                throw new ApiErrors(409, 'attempt_conflict');
            }
            if ($row->request_key !== null) {
                if ($row->request_key !== $key || ! hash_equals($row->replay_hash, $sha)) {
                    throw new ApiErrors(409, 'replay_conflict');
                }
                if ($row->state === 'retryable') {
                    $this->requireWorker();
                    $this->storeReplay($id, $body);
                    DB::table('leaderboard_attempts')->where('id', $id)->update(['state' => 'queued', 'reason' => null, 'checks' => 0]);
                    $row->state = 'queued';
                    $row->reason = null;
                }

                return $this->status($row);
            }
            if ($row->state === 'expired' || CarbonImmutable::parse($row->expires_at)->isPast()) {
                throw new ApiErrors(410, 'attempt_expired');
            }
            if ($row->state !== 'issued') throw new ApiErrors(409, 'attempt_conflict');
            $this->requireWorker();
            $queue = DB::table('leaderboard_attempts')->where('user_id', $viewer);
            if ((clone $queue)->whereIn('state', self::PENDING)->count() >= 2 ||
                (clone $queue)->where('accepted_at', '>', now()->subHour())->count() >= 10) {
                $this->retryLater();
            }
            if ((clone $queue)->where('request_key', $key)->exists()) throw new ApiErrors(409, 'replay_conflict');
            $this->storeReplay($id, $body);
            DB::table('leaderboard_attempts')->where('id', $id)->update([
                'state' => 'queued', 'request_key' => $key, 'replay_hash' => $sha, 'accepted_at' => now(),
            ]);
            $row->state = 'queued';

            return $this->status($row);
        });
    }

    public function work(): bool
    {
        if (! Leaderboard::enabled() || ! $this->workerPath()) return false;
        $timeout = max(60, min(240, (int) config('online.leaderboard_worker_timeout', 60)));
        $candidate = DB::table('leaderboard_attempts')->where(fn ($query) => $query->where('state', 'queued')
            ->orWhere(fn ($query) => $query->where('state', 'verifying')->where('lease_until', '<=', now())))
            ->orderBy('accepted_at')->orderBy('id')->first(['id', 'user_id']);
        if (! $candidate) return false;
        $work = DB::transaction(function () use ($candidate, $timeout) {
            $user = User::whereKey($candidate->user_id)->lockForUpdate()->first();
            $row = DB::table('leaderboard_attempts')->where('id', $candidate->id)->lockForUpdate()->first();
            if (! $row || ! Leaderboard::enabled() || $row->state !== 'queued' &&
                ($row->state !== 'verifying' || CarbonImmutable::parse($row->lease_until)->isFuture())) return null;
            $challenge = $this->board->challenge($row->challenge_id);
            if (! $this->valid($user, $row, $challenge)) {
                $this->finish($row->id, 'revoked', 'attempt_revoked');

                return null;
            }
            if ($row->checks >= 2) {
                $this->finish($row->id, 'retryable', 'worker_unavailable', false);

                return null;
            }
            $encoded = DB::table('leaderboard_replays')->where('attempt_id', $row->id)->value('encoded');
            if (! $encoded || strlen($encoded) > (int) ceil(self::MAX_BYTES / 3) * 4 ||
                ! hash_equals($row->replay_hash, hash('sha256', base64_decode($encoded, true) ?: ''))) {
                $this->finish($row->id, 'rejected', 'invalid_replay');

                return null;
            }
            $lease = (string) Str::uuid();
            DB::table('leaderboard_attempts')->where('id', $row->id)->update([
                'state' => 'verifying', 'lease_id' => $lease, 'lease_until' => now()->addSeconds($timeout + 15), 'checks' => $row->checks + 1,
            ]);

            return [$lease, $challenge, $encoded];
        }, 3);
        if (! $work) return true;
        [$lease, $challenge, $encoded] = $work;
        $result = null;
        $rejected = false;
        $started = hrtime(true);
        try {
            $command = [$this->workerPath(), 'verify'];
            $process = new Process($command, input: json_encode(['Challenge' => $this->board->configuration($challenge), 'Replay' => $encoded],
                JSON_THROW_ON_ERROR), timeout: $timeout);
            $process->setEnv(array_replace(array_fill_keys(array_keys(getenv()), false), [
                'DOTNET_GCHeapHardLimit' => '10000000',
                'DOTNET_GCConserveMemory' => '5',
            ]));
            $exit = $process->run();
            $rejected = $exit === 3;
            if ($exit === 0 && strlen($process->getOutput()) <= 1024) {
                $result = json_decode($process->getOutput(), true);
                if (! $this->validResult($result, $challenge)) $result = null;
            }
        } catch (ProcessException) {
            // A retry receives the exact same bytes.
        }
        $state = DB::transaction(function () use ($candidate, $lease, $result, $rejected) {
            $owner = User::whereKey($candidate->user_id)->lockForUpdate()->first();
            $row = DB::table('leaderboard_attempts')->where('id', $candidate->id)->lockForUpdate()->first();
            if (! $row || $row->state !== 'verifying' || $row->lease_id !== $lease) return 'superseded';
            $fixed = $this->board->challenge($row->challenge_id);
            if (! Leaderboard::enabled()) return $this->finish($row->id, 'retryable', 'worker_unavailable', false);
            if (! $this->valid($owner, $row, $fixed)) return $this->finish($row->id, 'revoked', 'attempt_revoked');
            if ($rejected) return $this->finish($row->id, 'rejected', 'invalid_replay');
            if (! $result) return $this->finish($row->id, $row->checks < 2 ? 'queued' : 'retryable', 'worker_unavailable', false);

            DB::table('leaderboard_verified_runs')->insert(['attempt_id' => $row->id, 'won' => $result['won'],
                'terminal_tick' => $result['terminalTick'], 'product' => $result['product'], 'delivered' => $result['delivered'],
                'revenue' => $result['revenue'], 'final_hash' => $result['finalHash'], 'validator' => $result['validator'],
                'verified_at' => now()]);
            $this->board->recalculate($fixed->board_id, $row->user_id);

            return $this->finish($row->id, $result['won'] ? 'verified_win' : 'verified_loss');
        }, 3);
        logger()->info('leaderboard_verification', ['attemptId' => $candidate->id, 'state' => $state,
            'ms' => round((hrtime(true) - $started) / 1e6, 2)]);

        return true;
    }

    public function decide(User $operator, string $id, bool $eligible, string $reason): void
    {
        $subject = DB::table('leaderboard_attempts')->where('id', $id)->value('user_id');
        abort_unless($subject, 404);
        DB::transaction(function () use ($operator, $id, $eligible, $reason, $subject) {
            $locked = User::whereIn('id', [$operator->id, $subject])->orderBy('id')->lockForUpdate()->get()->keyBy('id');
            $actor = $locked->get($operator->id);
            abort_unless($actor && ! $actor->closed_at && in_array($actor->role, ['admin', 'moderator'], true), 403);
            $row = DB::table('leaderboard_attempts as a')->join('leaderboard_challenges as c', 'c.id', '=', 'a.challenge_id')
                ->where('a.id', $id)->first(['a.user_id', 'c.board_id']);
            abort_unless($row && DB::table('leaderboard_verified_runs')->where('attempt_id', $id)->update(['eligible' => $eligible]), 404);
            DB::table('leaderboard_decisions')->insert(['attempt_id' => $id, 'operator_id' => $actor->id, 'eligible' => $eligible,
                'reason' => $reason, 'created_at' => now()]);
            $this->board->recalculate($row->board_id, $row->user_id);
        }, 3);
    }

    public function cleanup(): void
    {
        DB::table('leaderboard_attempts')->where('state', 'issued')->where('expires_at', '<=', now())
            ->update(['state' => 'expired', 'reason' => 'attempt_expired']);
        DB::table('leaderboard_replays')->whereIn('attempt_id', DB::table('leaderboard_attempts')->where('state', 'retryable')
            ->where('accepted_at', '<', now()->subDay())->select('id'))->delete();
    }

    private function status(object $row): array
    {
        $result = DB::table('leaderboard_verified_runs')->where('attempt_id', $row->id)->first();

        return ['schemaVersion' => 1, 'attemptId' => $row->id, 'challengeId' => $row->challenge_id,
            'state' => $row->state, 'reason' => $row->reason ?? null,
            'issuedAt' => CarbonImmutable::parse($row->issued_at)->utc()->toIso8601ZuluString(),
            'expiresAt' => CarbonImmutable::parse($row->expires_at)->utc()->toIso8601ZuluString(),
            'result' => $result ? ['eligible' => (bool) $result->eligible, 'terminalTick' => (int) $result->terminal_tick,
                'product' => $result->product, 'deliveredUnits' => (int) $result->delivered, 'deliveryRevenue' => (int) $result->revenue,
                'finalHash' => $result->final_hash] : null];
    }

    private function owned(int $viewer, string $id): object
    {
        $row = DB::table('leaderboard_attempts')->where(['id' => $id, 'user_id' => $viewer])->lockForUpdate()->first();
        abort_unless($row, 404);

        return $row;
    }

    private function feature(): void
    {
        if (! Leaderboard::enabled()) throw new ApiErrors(503, 'feature_unavailable');
    }

    private function admit(int $viewer): void
    {
        $this->feature();
        $this->checkBan($viewer);
        if (! Leaderboard::consent($viewer)) throw new ApiErrors(403, 'consent_required');
    }

    private function checkBan(int $viewer): void
    {
        if (LeaderboardModeration::banned($viewer)) throw new ApiErrors(403, 'leaderboard_banned');
    }

    private function workerPath(): ?string
    {
        $path = config('online.leaderboard_worker');
        return is_string($path) && is_file($path) && is_executable($path) ? $path : null;
    }

    private function requireWorker(): void
    {
        if (! $this->workerPath()) throw new ApiErrors(503, 'worker_unavailable');
    }

    private function storeReplay(string $attempt, string $replay): void
    {
        DB::selectOne("SELECT pg_advisory_xact_lock(hashtext('leaderboard replay capacity'))");
        $stored = DB::table('leaderboard_replays');
        if ((clone $stored)->where('attempt_id', $attempt)->exists()) return;
        if ($stored->count() >= self::MAX_STORED_REPLAYS) $this->retryLater();
        $stored->insert(['attempt_id' => $attempt, 'encoded' => base64_encode($replay)]);
    }

    private function retryLater(): never
    {
        $error = new ApiErrors(429, 'rate_limited');
        $error->setHeaders(['Retry-After' => '60']);
        throw $error;
    }

    private function valid(?User $owner, object $row, ?object $challenge): bool
    {
        return $owner && $owner->email_verified_at && ! $owner->closed_at &&
            ! LeaderboardModeration::banned($owner->id) && Leaderboard::consent($owner->id) &&
            $row->consent_version === Leaderboard::CONSENT && $challenge && $row->config_hash === $challenge->config_hash &&
            $row->accepted_at !== null && CarbonImmutable::parse($row->accepted_at)->lt(CarbonImmutable::parse($row->expires_at));
    }

    private function validResult(mixed $result, object $challenge): bool
    {
        return is_array($result) && ($result['validator'] ?? null) === 'leaderboard-replay4-v1' &&
            is_bool($result['won'] ?? null) && is_int($result['terminalTick'] ?? null) && $result['terminalTick'] > 0 &&
            $result['terminalTick'] <= $challenge->deadline_ticks && ($result['product'] ?? null) === $challenge->product &&
            is_int($result['delivered'] ?? null) && $result['delivered'] >= 0 && is_int($result['revenue'] ?? null) &&
            $result['revenue'] >= 0 && preg_match('/^[0-9a-f]{64}$/D', $result['finalHash'] ?? '');
    }

    private function finish(string $id, string $state, ?string $reason = null, bool $remove = true): string
    {
        DB::table('leaderboard_attempts')->where('id', $id)->update([
            'state' => $state, 'reason' => $reason, 'lease_id' => null, 'lease_until' => null,
        ]);
        if ($remove) DB::table('leaderboard_replays')->where('attempt_id', $id)->delete();

        return $state;
    }
}
