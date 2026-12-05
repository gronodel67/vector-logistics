<?php

namespace App\Forum;

use App\Models\User;
use Illuminate\Support\Facades\DB;

final class ForumReputation
{
    public function __construct(private ForumChanges $changes, private ForumRead $read) {}

    public function reaction(User $user, int $id, ?string $reaction, ?string $operation): array
    {
        $post = $this->read->post($id);

        return $this->changes->atomic($user, function (User $user) use ($post, $id, $reaction): array {
            $this->changes->profile($user);
            $topic = $this->changes->lockTopic($post->topic_id);
            $this->writableTarget($user, $topic, $id);
            abort_if($post->user_id === $user->id, 403);
            $criteria = ['post_id' => $id, 'user_id' => $user->id];
            $previous = DB::table('forum_post_reactions')->where($criteria)->first();
            if ($previous && $previous->reaction !== $reaction) {
                $this->reverse($previous->event_id, $user->id, null);
                DB::table('forum_post_reactions')->where($criteria)->delete();
            }
            if ($reaction && $previous?->reaction !== $reaction) {
                $type = DB::table('forum_reaction_types as r')->join('forum_category_reactions as cr', 'cr.reaction', '=', 'r.key')
                    ->where('r.key', $reaction)->where('r.active', true)->where('cr.category', $topic->category)->sharedLock()->first();
                abort_unless($type, 403, __('forum.reaction_unavailable'));
                $today = DB::selectOne("SELECT (clock_timestamp() AT TIME ZONE 'UTC')::date AS day")->day;
                $spent = DB::table('forum_reputation_events')->where('kind', 'reaction')
                    ->where('actor_id', $user->id)->where('user_id', $post->user_id)->where('earned_on', $today)->sum('points');
                $event = $this->ledger($user->id, $post->user_id, $id, 'reaction', min($type->weight, max(0, 5 - $spent)), [
                    'rule_version' => $type->version, 'earned_on' => $today,
                ]);
                DB::table('forum_post_reactions')->insert($criteria + ['reaction' => $reaction, 'event_id' => $event]);
            }
            return ['choice' => $reaction, 'counts' => DB::table('forum_post_reactions')->where('post_id', $id)
                ->groupBy('reaction')->selectRaw('reaction, count(*) as count')->pluck('count', 'reaction')->all()];
        }, 'reaction', $operation, ['post' => $id, 'reaction' => $reaction]);
    }

    private function writableTarget(User $user, object $topic, int $post): void
    {
        $this->changes->writable($user, $topic, true);
        $this->read->post($post);
    }

    public function ledger(int $actor, int $user, int $post, string $kind, int $points, array $extra): int
    {
        $event = DB::table('forum_reputation_events')->insertGetId([
            'actor_id' => $actor, 'user_id' => $user, 'post_id' => $post, 'kind' => $kind, 'points' => $points,
        ] + $extra);
        DB::table('forum_profiles')->where('user_id', $user)->increment('reputation', $points);

        return $event;
    }

    public function reverse(int $id, int $actor, ?string $reason): bool
    {
        $event = DB::table('forum_reputation_events')->lockForUpdate()->find($id);
        abort_unless($event && $event->kind !== 'reversal', 404);
        if (DB::table('forum_reputation_events')->where('reverses', $id)->exists()) {
            return false;
        }
        $this->ledger($actor, $event->user_id, $event->post_id, 'reversal', -$event->points, ['reverses' => $id, 'reason' => $reason]);

        return true;
    }

    public function titles(int $user)
    {
        return DB::table('forum_title_awards as a')->join('forum_title_types as t', 't.key', '=', 'a.title')
            ->where('a.user_id', $user)->whereNull('a.revoked_at')
            ->whereRaw('(a.ends_at IS NULL OR a.ends_at > clock_timestamp())')->orderByDesc('a.id')
            ->leftJoin('forum_public_posts as p', 'p.id', '=', 'a.post_id')
            ->select('a.id', 't.ru', 't.en', 't.description_ru', 't.description_en', 'a.ends_at')
            ->selectRaw('CASE WHEN a.public_reason AND p.id IS NOT NULL THEN a.reason END AS public_reason');
    }

    public function selectTitle(User $user, ?int $title): void
    {
        $this->changes->atomic($user, function (User $user) use ($title): void {
            $this->changes->profile($user);
            abort_if($title && ! $this->titles($user->id)->where('a.id', $title)->exists(), 404);
            DB::table('forum_profiles')->where('user_id', $user->id)->update(['selected_title' => $title]);
        });
    }

    public function rebuild(): int
    {
        return DB::transaction(function (): int {
            DB::statement('LOCK TABLE forum_reputation_events IN SHARE MODE');
            return DB::affectingStatement(<<<'SQL'
WITH balances AS (
    SELECT p.user_id, coalesce(sum(e.points),0) as points
    FROM forum_profiles p LEFT JOIN forum_reputation_events e ON e.user_id = p.user_id GROUP BY p.user_id
)
UPDATE forum_profiles p SET reputation = b.points FROM balances b
WHERE b.user_id = p.user_id AND p.reputation <> b.points
SQL);
        });
    }
}
