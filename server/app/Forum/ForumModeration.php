<?php

namespace App\Forum;

use App\Models\User;
use Illuminate\Support\Facades\DB;

final class ForumModeration
{
    public function __construct(private ForumChanges $changes, private ForumPolls $polls, private ForumReputation $reputation) {}

    public function report(User $user, int $id, array $data): array
    {
        $post = (new ForumRead)->post($id);

        return $this->changes->atomic($user, function (User $user) use ($id, $data, $post): array {
            $this->changes->profile($user);
            $topic = $this->changes->lockTopic($post->topic_id);
            $current = (new ForumRead)->post($id);
            abort_unless($current->revision === (int) $data['expected_revision'], 409, __('forum.conflict'));
            $key = ['post_id' => $id, 'reporter_id' => $user->id, 'revision' => $current->revision];
            DB::table('forum_reports')->insertOrIgnore($key + ['category' => $topic->category, 'code' => $data['code'], 'explanation' => $data['explanation'] ?? null]);

            return ['id' => DB::table('forum_reports')->where($key)->value('id')];
        });
    }

    public function resolve(User $staff, int $id, array $data): void
    {
        $this->changes->atomic($staff, function (User $staff) use ($id, $data): void {
            $report = DB::table('forum_reports')->find($id);
            abort_unless($report, 404);
            $post = DB::table('forum_posts')->find($report->post_id);
            $topic = $this->changes->lockTopic($post->topic_id, false);
            abort_unless(ForumAccess::staff($staff, $topic->category) && $staff->id !== $post->user_id && $staff->id !== $report->reporter_id, 403);
            $report = DB::table('forum_reports')->lockForUpdate()->find($id);
            abort_unless($report->status === 'open' && $report->revision === (int) $data['expected_revision'], 409, __('forum.conflict'));
            $hide = $data['decision'] === 'hide';
            $status = $hide ? 'resolved' : 'dismissed';
            if ($hide) {
                $this->visibility($staff, $topic, $post, true, $data['reason']);
            }
            DB::table('forum_reports')->where('id', $id)->update(compact('status'));
            ForumChanges::audit($staff->id, 'report_'.$status, $id, $topic->category, $data['reason'], ['status' => 'open'], compact('status'));
            ForumChanges::event('report_reviewed', $staff->id, $report->reporter_id, $topic->id, $post->id);
        });
    }

    public function topic(User $staff, int $id, array $data): void
    {
        $this->changes->atomic($staff, function (User $staff) use ($id, $data): void {
            $topic = $this->changes->lockTopic($id, false);
            abort_unless(ForumAccess::staff($staff, $topic->category), 403);
            abort_unless($topic->revision === (int) $data['expected_revision'], 409, __('forum.conflict'));
            $action = $data['action'];
            $reason = $data['reason'];
            $row = DB::table('forum_topics')->where('id', $id);
            if (in_array($action, ['hide','restore'], true)) {
                $post = DB::table('forum_posts')->where('topic_id', $id)->where('seq', 1)->first();
                $this->visibility($staff, $topic, $post, $action === 'hide', $reason);
                return;
            }
            if ($action === 'move') {
                $target = $this->changes->category($data['category'] ?? '');
                abort_unless(ForumAccess::staff($staff, $target->key) && ! $target->archived &&
                    ($topic->kind !== 'poll' || $target->polls) && ($topic->kind !== 'bug' || $target->key === 'help'), 403);
                abort_if($target->staff_topics && ! $topic->published_at, 403);
                $changed = ['category' => $target->key, 'solution_id' => $target->key === 'help' ? $topic->solution_id : null];
            } elseif ($action === 'tags') {
                $this->changes->tags($id, $data['tags'] ?? []);
                $changed = [];
            } elseif ($action === 'poll_close') {
                abort_unless($this->polls->close($topic, $staff->id, $reason), 409, __('forum.poll_closed'));
                return;
            } else {
                $column = in_array($action, ['lock','unlock'], true) ? 'locked_at' : 'pinned_at';
                $changed = [$column => in_array($action, ['lock','pin'], true) ? now() : null];
                if ($action === 'lock') {
                    $this->polls->close($topic, $staff->id, $reason);
                }
            }
            $row->update($changed + ['revision' => $topic->revision + 1]);
            ForumChanges::audit($staff->id, $action, $id, $topic->category, $reason,
                array_intersect_key((array) $topic, $changed), $changed);
        });
    }

    public function post(User $staff, int $id, array $data): void
    {
        $this->changes->atomic($staff, function (User $staff) use ($id, $data): void {
            $post = DB::table('forum_posts')->find($id);
            abort_unless($post, 404);
            $topic = $this->changes->lockTopic($post->topic_id, false);
            abort_unless(ForumAccess::staff($staff, $topic->category), 403);
            $post = DB::table('forum_posts')->find($id);
            abort_unless($post->revision === (int) $data['expected_revision'], 409, __('forum.conflict'));
            $this->visibility($staff, $topic, $post, $data['action'] === 'hide', $data['reason']);
        });
    }

    private function visibility(User $staff, object $topic, object $post, bool $hide, string $reason): void
    {
        $previousHidden = $post->seq === 1 ? $topic->hidden_at : $post->hidden_at;
        if ((bool) $previousHidden === $hide) {
            return;
        }
        $hidden = $hide ? now() : null;
        if ($post->seq === 1) {
            DB::table('forum_topics')->where('id', $topic->id)->update(['hidden_at' => $hidden, 'revision' => $topic->revision + 1]);
        } else {
            DB::table('forum_posts')->where('id', $post->id)->update(['hidden_at' => $hidden]);
            if ($hide && $topic->solution_id === $post->id) {
                DB::table('forum_topics')->where('id', $topic->id)->update(['solution_id' => null, 'revision' => $topic->revision + 1]);
            }
        }
        ForumChanges::audit($staff->id, $hide ? 'post_hide' : 'post_restore', $post->id, $topic->category, $reason,
            ['hidden' => ! $hide], ['hidden' => $hide]);
        ForumChanges::event($hide ? 'post_hidden' : 'post_restored', $staff->id, $post->user_id, $topic->id, $post->id, $reason);
    }

    public function sanction(User $staff, array $data): void
    {
        $this->changes->atomic($staff, function (User $staff) use ($data): void {
            $target = User::whereKey($data['user_id'])->whereNull('closed_at')->lockForUpdate()->firstOrFail();
            $category = $data['category'] ?? null;
            $global = ForumAccess::staff($staff);
            $days = $data['days'] ?? null;
            abort_unless(ForumAccess::staff($staff, $category) && $staff->id !== $target->id, 403);
            if (ForumAccess::validStaff($target) && ForumAccess::grants($target)->exists()) {
                abort_unless($global && $target->role !== 'admin' && ! empty($data['confirm']), 403);
            }
            if (! empty($data['revoke'])) {
                $sanction = DB::table('forum_sanctions')->where('user_id', $target->id)->where('category', $category)->lockForUpdate()->find($data['revoke']);
                abort_unless($sanction && ($sanction->kind !== 'ban' || $global), 404);
                $changed = DB::table('forum_sanctions')->where('id', $sanction->id)->whereNull('revoked_at')->update([
                    'revoked_at' => DB::raw('clock_timestamp()'), 'revoked_by' => $staff->id, 'revoke_reason' => $data['reason'],
                ]);
                if ($changed) {
                    ForumChanges::audit($staff->id, 'sanction_revoke', $sanction->id, $category, $data['reason'], ['revoked' => false], ['revoked' => true]);
                    ForumChanges::event('sanction_revoked', $staff->id, $target->id, reason: $data['reason']);
                }
                return;
            }
            $kind = $data['kind'];
            abort_unless($kind === 'ban' ? ($global && ! $category && ($days || ! empty($data['confirm'])))
                : ($days && $days <= ($global ? 90 : 7)), 403);
            $time = \Illuminate\Support\Carbon::parse(DB::selectOne('SELECT clock_timestamp() as ts')->ts)->utc();
            $id = DB::table('forum_sanctions')->insertGetId([
                'user_id' => $target->id, 'actor_id' => $staff->id, 'category' => $category, 'kind' => $kind,
                'code' => $data['code'], 'reason' => $data['reason'], 'private_note' => $data['private_note'] ?? null,
                'starts_at' => $time, 'ends_at' => $days ? $time->copy()->addDays($days) : null,
            ]);
            ForumChanges::audit($staff->id, 'sanction_add', $id, $category, $data['reason'], null, ['kind' => $kind, 'days' => $days, 'user_id' => $target->id]);
            ForumChanges::event('sanction_added', $staff->id, $target->id, reason: $data['reason']);
        });
    }

    public function recognition(User $staff, int $postId, array $data): array
    {
        $post = (new ForumRead)->post($postId);

        return $this->changes->atomic($staff, function (User $staff) use ($post, $postId, $data): array {
            $topic = $this->changes->lockTopic($post->topic_id);
            (new ForumRead)->post($postId);
            $author = User::whereKey($post->user_id)->firstOrFail();
            abort_unless(ForumAccess::staff($staff, $topic->category) && ! $author->closed_at && $author->role === 'player' && $author->id !== $staff->id, 403);
            $reason = $data['reason'];
            $action = $data['action'];
            $id = $postId;
            if ($action === 'award') {
                abort_if(DB::table('forum_manual_awards')->where('post_id', $postId)->exists(), 409, __('forum.conflict'));
                $id = $this->reputation->ledger($staff->id, $author->id, $postId, 'award', $data['points'], compact('reason'));
                DB::table('forum_manual_awards')->insert(['post_id' => $postId, 'event_id' => $id]);
            } elseif ($action === 'revoke_award') {
                $id = DB::table('forum_manual_awards')->where('post_id', $postId)->value('event_id');
                abort_unless($id, 404);
                $this->reputation->reverse($id, $staff->id, $reason);
                DB::table('forum_manual_awards')->where('post_id', $postId)->delete();
            } elseif ($action === 'title') {
                abort_unless(DB::table('forum_title_types')->where('key', $data['title'])->where('archived', false)->sharedLock()->first(), 404);
                $id = DB::table('forum_title_awards')->insertGetId([
                    'user_id' => $author->id, 'actor_id' => $staff->id, 'post_id' => $postId, 'title' => $data['title'],
                    'reason' => $reason, 'public_reason' => $data['public_reason'] ?? false, 'ends_at' => $data['ends_at'] ?? null,
                ]);
            } else {
                $id = $data['award_id'];
                abort_unless(DB::table('forum_title_awards')->where('post_id', $postId)->where('id', $id)->whereNull('revoked_at')
                    ->update(['revoked_at' => DB::raw('clock_timestamp()')]), 404);
            }
            ForumChanges::audit($staff->id, $action, $id, $topic->category, $reason, null, ['post_id' => $postId]);
            ForumChanges::event($action, $staff->id, $author->id, reason: $reason);

            return compact('id');
        }, 'recognition', $data['operation'], ['post' => $postId] + $data);
    }
}
