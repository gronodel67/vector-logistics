<?php

namespace App\Leaderboard;

use App\Accounts\SocialPolicy;
use App\Http\ApiErrors;
use Closure;
use Illuminate\Database\Query\Builder;
use Illuminate\Support\Facades\DB;

final class Leaderboard
{
    public const CONSENT = 1;
    public const GUEST_CONSENT = 'leaderboard_guest';
    private const GUEST_CONSENT_VERSION = 1;
    public const PAGE = 20;
    public const PRODUCTS = ['MachineParts' => 'machine_parts', 'Furniture' => 'furniture', 'IndustrialChemicals' => 'industrial_chemicals'];
    private const ORDER = 'wins DESC, best_ticks, public_profile_id';

    public function __construct(private readonly SocialPolicy $social) {}

    public static function enabled(): bool
    {
        return config('online.features.accounts') && config('online.features.social') && config('online.features.leaderboard');
    }

    public static function snapshot(Closure $read): mixed
    {
        return DB::transaction(function () use ($read) {
            DB::statement('SET TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY');

            return $read();
        });
    }

    public static function consent(int $viewer): bool
    {
        return DB::table('consents')->where(['user_id' => $viewer, 'purpose' => 'leaderboard',
            'version' => self::CONSENT, 'granted' => true])->exists();
    }

    public function guestPublishing(int $viewer): bool
    {
        return $this->guestConsents()->where('user_id', $viewer)->exists();
    }

    public function guestConsent(int $viewer, bool $enabled): void
    {
        $this->social->locked([$viewer], function () use ($viewer, $enabled) {
            if (! self::enabled()) throw new ApiErrors(503, 'feature_unavailable');
            if ($enabled && LeaderboardModeration::banned($viewer)) throw new ApiErrors(403, 'leaderboard_banned');
            if ($enabled && ! self::consent($viewer)) throw new ApiErrors(403, 'consent_required');
            DB::table('consents')->updateOrInsert(['user_id' => $viewer, 'purpose' => self::GUEST_CONSENT],
                ['version' => self::GUEST_CONSENT_VERSION, 'granted' => $enabled, 'changed_at' => now()]);
        });
    }

    public function guestTop(string $difficulty, ?string $cursor): array
    {
        return self::snapshot(function () use ($difficulty, $cursor) {
            $board = $this->board($difficulty);
            $top = $this->global($board->id)->orderByRaw(self::ORDER)->limit(100);
            $rows = DB::query()->fromSub($top, 'g')->whereIn('g.user_id', $this->guestConsents()->select('user_id'))
                ->orderBy('g.global_rank')->get(['g.global_rank', 'g.display_name', 'g.wins', 'g.best_ticks',
                    'g.machine_parts', 'g.furniture', 'g.industrial_chemicals'])
                ->map(fn (object $row) => ['globalRank' => (int) $row->global_rank, 'displayName' => $row->display_name,
                    'metrics' => $this->metrics($row)]);
            $scope = ['guest', $board->id];
            $revision = hash('sha256', $rows->toJson());
            $offset = $cursor === null ? 0 : $this->cursorOffset($cursor, $scope, $revision);
            $stale = $offset === null;
            $offset ??= 0;
            $end = $offset + self::PAGE;

            return ['dayTicks' => (int) $board->day_ticks, 'cursorStale' => $stale,
                'rows' => $rows->filter(fn (array $row) => $row['globalRank'] > $offset && $row['globalRank'] <= $end)->values()->all(),
                'nextCursor' => ($rows->last()['globalRank'] ?? 0) > $end ? $this->signCursor($scope, $revision, $end) : null,
                'previousCursor' => $offset > 0 ? $this->signCursor($scope, $revision, $offset - self::PAGE) : null];
        });
    }

    private function guestConsents(): Builder
    {
        return DB::table('consents')->where(['purpose' => self::GUEST_CONSENT, 'version' => self::GUEST_CONSENT_VERSION, 'granted' => true]);
    }

    public function participation(int $viewer): array
    {
        $profile = $this->social->players()->where('p.user_id', $viewer)->first();
        abort_unless($profile, 404);
        $enabled = self::consent($viewer);
        if (LeaderboardModeration::banned($viewer)) {
            return ['enabled' => $enabled, 'consentVersion' => self::CONSENT, 'state' => 'banned'];
        }
        $state = 'opted_out';
        if ($enabled) {
            $state = ! $this->public($profile) ? 'visibility_restricted' :
                (DB::table('leaderboard_entries as e')->join('leaderboard_boards as b', 'b.id', '=', 'e.board_id')
                    ->where('e.user_id', $viewer)->where('b.active', true)->exists() ? 'ranked' : 'unranked');
        }

        return ['enabled' => $enabled, 'consentVersion' => self::CONSENT, 'state' => $state];
    }

    public function page(int $viewer, string $difficulty, string $view, string $section, ?string $cursor): array
    {
        return self::snapshot(function () use ($viewer, $difficulty, $view, $section, $cursor) {
            $board = $this->board($difficulty);
            $entry = DB::table('leaderboard_entries')->where(['board_id' => $board->id, 'user_id' => $viewer])->first();
            $globalSummary = $this->globalSummary($board->id, $viewer, $entry);
            $total = (int) $globalSummary->total;
            $rank = $globalSummary->includes_viewer ? (int) $globalSummary->ahead + 1 : null;
            $participation = $rank === null ? $this->participation($viewer) : ['state' => 'ranked', 'enabled' => true];
            $me = ['state' => $rank === null && $participation['state'] === 'ranked' ? 'unranked' : $participation['state'],
                'globalRank' => $rank,
                'metrics' => $participation['state'] !== 'banned' && $participation['enabled'] && $entry ? $this->metrics($entry) : null];
            $friends = $view === 'friends' ? $this->friends($viewer) : null;
            $revision = $this->revision($board->id, $viewer, $friends, $globalSummary->digest);
            $scope = [$board->id, $view, $section, hash_hmac('sha256', (string) $viewer, config('app.key'))];
            $offset = $cursor === null ? 0 : $this->cursorOffset($cursor, $scope, $revision);
            $stale = $offset === null;
            $offset ??= 0;
            $more = false;
            $previous = false;

            if ($view === 'top') {
                $top = $this->global($board->id)->orderByRaw(self::ORDER)->limit(min(100, $offset + self::PAGE));
                $visible = $this->social->unblocked(DB::query()->fromSub($top, 'g'), $viewer, 'g.user_id');
                $rows = $visible->where('global_rank', '>', $offset)
                    ->orderBy('global_rank')->get();
                $more = min(100, $total) > $offset + self::PAGE;
                $previous = $offset > 0;
            } elseif ($view === 'global') {
                $visible = $this->social->unblocked(DB::query()->fromSub($this->global($board->id), 'g'), $viewer, 'g.user_id');
                $rows = $rank === null ? collect() : $this->neighbors($visible, $rank);
            } else {
                $friendProfiles = $this->friendProfiles($friends, $viewer);
                $friendEntries = $this->rankedFriends($board->id, $friendProfiles, $viewer);
                $visibleFriends = DB::query()->fromSub($friendEntries, 'friend_ranks')
                    ->leftJoinSub($this->global($board->id), 'g', 'g.user_id', '=', 'friend_ranks.user_id')
                    ->select('friend_ranks.*', 'g.global_rank')->orderBy('friend_ranks.friends_rank');
                $unrankedFriends = (clone $friendProfiles)->where('p.user_id', '<>', $viewer)
                    ->whereNotIn('p.user_id', DB::query()->fromSub(clone $friendEntries, 'ranked')->select('user_id'))
                    ->orderBy('p.display_name')->orderBy('p.id');
                $rows = ($section === 'unranked' ? $unrankedFriends : $visibleFriends)->offset($offset)->limit(self::PAGE + 1)->get();
                $more = $rows->count() > self::PAGE;
                $rows = $rows->take(self::PAGE);
                $previous = $offset > 0;
            }

            return ['schemaVersion' => 1, 'boardId' => $board->id, 'view' => $view,
                'difficulty' => $difficulty, 'revision' => $revision, 'asOf' => now()->utc()->toIso8601ZuluString(),
                'dayTicks' => (int) $board->day_ticks, 'totalRanked' => $total, 'me' => $me,
                'rows' => $rows->map(fn (object $row) => $this->row($row, $viewer))->values()->all(),
                'nextCursor' => $more ? $this->signCursor($scope, $revision, $offset + self::PAGE) : null,
                'previousCursor' => $previous ? $this->signCursor($scope, $revision, $offset - self::PAGE) : null,
                'cursorStale' => $stale];
        });
    }

    public function profile(int $viewer, string $identity, string $difficulty, bool $handle = false): array
    {
        return self::snapshot(function () use ($viewer, $identity, $difficulty, $handle) {
            $board = $this->board($difficulty);
            $profile = $handle ? $this->social->byHandle($identity) : $this->social->participant($identity);
            abort_unless($this->social->canView($viewer, $profile, $profile->profile_visibility), 404);
            $owner = (int) $profile->user_id;
            $stats = $this->social->canView($viewer, $profile, $profile->statistics_visibility);
            $entry = $stats && self::consent($owner) && ! LeaderboardModeration::banned($owner)
                ? DB::table('leaderboard_entries')->where(['board_id' => $board->id, 'user_id' => $owner])->first() : null;
            $global = $entry && $this->public($profile)
                ? DB::query()->fromSub($this->global($board->id), 'g')->where('g.user_id', $owner)->value('global_rank') : null;
            $profile->global_rank = $global;
            $details = $entry ? [
                'deliveriesByProduct' => array_map(fn (string $column) => (int) $entry->$column, self::PRODUCTS),
                'deliveryRevenue' => (int) $entry->revenue,
            ] + $this->metrics($entry) : null;

            return ['schemaVersion' => 1, 'boardId' => $board->id, 'difficulty' => $difficulty, 'dayTicks' => (int) $board->day_ticks,
                'player' => $this->row($profile, $viewer), 'metrics' => $details,
                'canSeeStatistics' => $stats && (bool) config('online.features.statistics')];
        });
    }

    public function avatar(int $viewer, string $id, string $key): string
    {
        return self::snapshot(function () use ($viewer, $id, $key) {
            $profile = $this->social->participant($id);
            abort_unless($profile->avatar_key === $key && $this->social->canView($viewer, $profile, $profile->profile_visibility), 404);
            $encoded = DB::table('profile_avatars')->where('user_id', $profile->user_id)->value('webp');
            abort_unless(is_string($encoded) && strlen($encoded) <= 400000, 404);
            $raw = base64_decode($encoded, true);
            $source = $raw ? @imagecreatefromstring($raw) : false;
            abort_unless($source && imagesx($source) === 256 && imagesy($source) === 256, 404);
            $image = imagescale($source, 128, 128);
            abort_unless($image, 503);
            imagesavealpha($image, true);
            ob_start();
            try {
                $ok = imagepng($image);
                $png = ob_get_contents();
            } finally {
                ob_end_clean();
            }
            abort_unless($ok && $png !== false && strlen($png) <= 131072, 503);

            return $png;
        });
    }

    public function challenges(int $viewer, string $difficulty): array
    {
        return self::snapshot(function () use ($viewer, $difficulty) {
            $board = $this->board($difficulty);
            $participation = $this->participation($viewer);
            $challenges = DB::table('leaderboard_challenges')->where('board_id', $board->id)->orderBy('id')->get();
            $bests = $participation['state'] === 'banned' ? collect() : DB::table('leaderboard_verified_runs as r')->join('leaderboard_attempts as a', 'a.id', '=', 'r.attempt_id')
                ->where('a.user_id', $viewer)->where('r.won', true)->where('r.eligible', true)
                ->groupBy('a.challenge_id')->selectRaw('a.challenge_id, min(r.terminal_tick) as best')->pluck('best', 'challenge_id');
            $issued = DB::table('leaderboard_attempts')->where(['user_id' => $viewer, 'state' => 'issued'])
                ->where('expires_at', '>', now())->value('id');

            return ['schemaVersion' => 1, 'boardId' => $board->id, 'dayTicks' => (int) $board->day_ticks,
                'participation' => $participation, 'issuedAttemptId' => $issued,
                'challenges' => $challenges->map(fn (object $item) => ['challengeId' => $item->id, 'product' => $item->product,
                    'quantity' => (int) $item->quantity, 'deadlineTicks' => (int) $item->deadline_ticks,
                    'bestTicks' => isset($bests[$item->id]) ? (int) $bests[$item->id] : null])->all()];
        });
    }

    public function challenge(string $id): ?object
    {
        return DB::table('leaderboard_challenges as c')->join('leaderboard_boards as b', 'b.id', '=', 'c.board_id')
            ->where('c.id', $id)->where('b.active', true)
            ->select('c.*', 'b.difficulty', 'b.ruleset', 'b.day_ticks')->first();
    }

    public function configuration(object $challenge): array
    {
        return ['Difficulty' => $challenge->difficulty, 'Seed' => (int) $challenge->seed,
            'PresetId' => $challenge->preset_id, 'Ruleset' => $challenge->ruleset, 'Generator' => (int) $challenge->generator,
            'Strategy' => $challenge->strategy, 'JournalVersion' => (int) $challenge->journal_version,
            'ConfigHash' => $challenge->config_hash, 'InitialHash' => $challenge->initial_hash, 'DayTicks' => (int) $challenge->day_ticks,
            'DeadlineTicks' => (int) $challenge->deadline_ticks, 'Product' => $challenge->product, 'Quantity' => (int) $challenge->quantity];
    }

    public function recalculate(string $board, int $user): void
    {
        $runs = DB::table('leaderboard_verified_runs as r')->join('leaderboard_attempts as a', 'a.id', '=', 'r.attempt_id')
            ->join('leaderboard_challenges as c', 'c.id', '=', 'a.challenge_id')
            ->where('c.board_id', $board)->where('a.user_id', $user)->where('r.won', true)->where('r.eligible', true)
            ->selectRaw('DISTINCT ON (a.challenge_id) r.terminal_tick, r.product, r.delivered, r.revenue')
            ->orderBy('a.challenge_id')->orderBy('r.terminal_tick')->orderBy('a.accepted_at')->orderBy('a.id')->get();
        $key = ['board_id' => $board, 'user_id' => $user];
        $profile = DB::table('profiles')->where('user_id', $user)->value('id');
        if ($runs->isEmpty() || ! $profile) {
            DB::table('leaderboard_entries')->where($key)->delete();

            return;
        }
        $values = ['public_profile_id' => $profile, 'wins' => $runs->count(), 'best_ticks' => $runs->min('terminal_tick'),
            'revenue' => $runs->sum('revenue')];
        foreach (self::PRODUCTS as $product => $column) {
            $values[$column] = $runs->where('product', $product)->sum('delivered');
        }
        DB::table('leaderboard_entries')->updateOrInsert($key, $values);
    }

    private function board(string $difficulty): object
    {
        $board = DB::table('leaderboard_boards')->where(['difficulty' => $difficulty, 'active' => true])->first();
        if (! $board) throw new ApiErrors(503, 'feature_unavailable');

        return $board;
    }

    private function public(object $profile): bool
    {
        return $profile->profile_visibility === 'players' && $profile->statistics_visibility === 'players';
    }

    private function published(Builder $query): Builder
    {
        return $query->join('consents as participation', 'p.user_id', '=', 'participation.user_id')
            ->where(['participation.purpose' => 'leaderboard', 'participation.version' => self::CONSENT, 'participation.granted' => true]);
    }

    private function entryFields(): array
    {
        return ['e.wins', 'e.best_ticks', 'e.public_profile_id', 'e.machine_parts', 'e.furniture', 'e.industrial_chemicals', 'e.revenue'];
    }

    private function publicEntries(string $board): Builder
    {
        return $this->published($this->social->players())
            ->whereNotExists(LeaderboardModeration::activeBans()->whereColumn('leaderboard_bans.user_id', 'p.user_id'))
            ->join('leaderboard_entries as e', 'p.user_id', '=', 'e.user_id')->where('e.board_id', $board)
            ->where(['p.profile_visibility' => 'players', 'p.statistics_visibility' => 'players']);
    }

    private function global(string $board): Builder
    {
        return $this->publicEntries($board)->addSelect($this->entryFields())
            ->selectRaw('row_number() OVER (ORDER BY '.self::ORDER.') AS global_rank');
    }

    private function friends(int $user): Builder
    {
        return DB::table('friendships')->where('state', 'accepted')
            ->where(fn (Builder $q) => $q->where('low_id', $user)->orWhere('high_id', $user))
            ->selectRaw('CASE WHEN low_id = ? THEN high_id ELSE low_id END', [$user]);
    }

    private function friendProfiles(Builder $friends, int $viewer): Builder
    {
        return $this->social->unblocked($this->social->players(), $viewer, 'p.user_id')
            ->whereNotExists(LeaderboardModeration::activeBans()->whereColumn('leaderboard_bans.user_id', 'p.user_id'))
            ->where(fn (Builder $q) => $q->where('p.user_id', $viewer)->orWhere(
                fn (Builder $q) => $q->whereIn('p.user_id', $friends)->whereIn('p.profile_visibility', ['friends', 'players'])));
    }

    private function rankedFriends(string $board, Builder $profiles, int $viewer): Builder
    {
        return $this->published(clone $profiles)
            ->where(fn (Builder $q) => $q->where('p.user_id', $viewer)->orWhereIn('p.statistics_visibility', ['friends', 'players']))
            ->join('leaderboard_entries as e', 'p.user_id', '=', 'e.user_id')->where('e.board_id', $board)
            ->addSelect($this->entryFields())->selectRaw('row_number() OVER (ORDER BY '.self::ORDER.') AS friends_rank');
    }

    private function globalSummary(string $board, int $viewer, ?object $entry): object
    {
        // This aggregate avoids sorting the complete board just to count and identify the snapshot.
        return $this->publicEntries($board)->select([])->selectRaw("
            count(*) AS total,
            count(*) FILTER (WHERE (-e.wins, e.best_ticks, e.public_profile_id) < (?, ?, ?::uuid)) AS ahead,
            coalesce(bool_or(e.user_id = ?), false) AS includes_viewer,
            concat(count(*), ':', bit_xor(hash_record_extended(
                row(e.public_profile_id, e.wins, e.best_ticks, e.machine_parts, e.furniture, e.industrial_chemicals, e.revenue), 0)), ':',
                bit_xor(hash_record_extended(
                    row(e.public_profile_id, e.wins, e.best_ticks, e.machine_parts, e.furniture, e.industrial_chemicals, e.revenue), 1))) AS digest
        ", [-($entry->wins ?? 0), $entry->best_ticks ?? 0, $entry->public_profile_id ?? null, $viewer])->first();
    }

    private function neighbors(Builder $visible, int $rank)
    {
        // A shared ranked set supplies both sides, including the viewer at the center.
        return collect(DB::select("
            WITH neighbors AS MATERIALIZED ({$visible->toSql()})
            SELECT * FROM (
                (SELECT * FROM neighbors WHERE global_rank < ? ORDER BY global_rank DESC LIMIT 5)
                UNION ALL
                (SELECT * FROM neighbors WHERE global_rank >= ? ORDER BY global_rank LIMIT 6)
            ) ranked_neighbors ORDER BY global_rank
        ", [...$visible->getBindings(), $rank, $rank]));
    }

    private function revision(string $board, int $viewer, ?Builder $friends, string $global): string
    {
        $local = $friends === null ? '' : $this->friendProfiles($friends, $viewer)
            ->leftJoin('leaderboard_entries as e', fn ($join) => $join->on('p.user_id', '=', 'e.user_id')->where('e.board_id', $board))
            ->leftJoin('consents as c', fn ($join) => $join->on('p.user_id', '=', 'c.user_id')->where('c.purpose', 'leaderboard'))
            ->select([])->selectRaw("md5(coalesce(string_agg(concat_ws(':', p.id, p.display_name, p.profile_visibility, p.statistics_visibility, c.granted, e.wins, e.best_ticks), ',' ORDER BY p.id), '')) AS digest")
            ->value('digest');
        $blocks = DB::table('blocks')->where('blocker_id', $viewer)->orWhere('blocked_id', $viewer)
            ->orderBy('blocker_id')->orderBy('blocked_id')->get(['blocker_id', 'blocked_id']);

        return hash_hmac('sha256', $global.$local.$blocks->toJson(), config('app.key'));
    }

    private function signCursor(array $scope, string $revision, int $offset): string
    {
        $body = rtrim(strtr(base64_encode(json_encode([$scope, $revision, $offset, time() + 300], JSON_THROW_ON_ERROR)), '+/', '-_'), '=');

        return $body.'.'.hash_hmac('sha256', $body, config('app.key'));
    }

    private function cursorOffset(string $cursor, array $scope, string $revision): ?int
    {
        if (! preg_match('/^([A-Za-z0-9_-]{1,400})\.([0-9a-f]{64})$/D', $cursor, $parts) ||
            ! hash_equals(hash_hmac('sha256', $parts[1], config('app.key')), $parts[2])) {
            throw new ApiErrors(400, 'invalid_cursor');
        }
        [$signedScope, $signedRevision, $offset, $expires] = json_decode(base64_decode(strtr($parts[1], '-_', '+/')), true);
        if ($scope !== $signedScope) throw new ApiErrors(400, 'invalid_cursor');

        return $revision === $signedRevision && $expires > time() ? $offset : null;
    }

    private function metrics(object $entry): array
    {
        return ['wins' => (int) $entry->wins, 'bestTicks' => (int) $entry->best_ticks,
            'deliveredUnits' => (int) $entry->machine_parts + (int) $entry->furniture + (int) $entry->industrial_chemicals];
    }

    private function row(object $profile, int $viewer): array
    {
        return ['profileId' => $profile->id, 'handle' => $profile->handle, 'displayName' => $profile->display_name,
            'avatar' => (int) $profile->avatar, 'avatarKey' => $profile->avatar_key,
            'globalRank' => isset($profile->global_rank) ? (int) $profile->global_rank : null,
            'friendsRank' => isset($profile->friends_rank) ? (int) $profile->friends_rank : null,
            'isMe' => $viewer === (int) $profile->user_id, 'metrics' => isset($profile->wins) ? $this->metrics($profile) : null];
    }
}
