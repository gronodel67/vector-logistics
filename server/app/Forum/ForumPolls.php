<?php

namespace App\Forum;

use App\Models\User;
use Illuminate\Support\Facades\DB;

final class ForumPolls
{
    public function __construct(private ForumChanges $changes) {}

    public function ownerChange(User $user, int $id, string $action, array $data): array
    {
        return $this->changes->atomic($user, function (User $user) use ($id, $action, $data): array {
            $topic = $this->changes->lockTopic($id, false);
            abort_unless($topic->user_id === $user->id && ! $topic->published_at && $topic->kind === 'poll', 404);
            $poll = DB::table('forum_polls')->where('topic_id', $id)->first();
            abort_unless($poll->revision === (int) $data['expected_revision'], 409, __('forum.conflict'));
            if ($action === 'withdraw') {
                abort_unless($poll->state === 'pending', 409, __('forum.conflict'));
                $state = 'draft';
            } else {
                abort_unless(in_array($poll->state, ['draft', 'changes_requested'], true), 409, __('forum.conflict'));
                $state = $action === 'submit' ? 'pending' : $poll->state;
                if ($action === 'edit') {
                    $this->changes->savePoll($id, $data);
                    $first = DB::table('forum_posts')->where('topic_id', $id)->where('seq', 1)->first();
                    $plain = (new ForumMarkdown)->render($data['body'], true)['plain'];
                    DB::table('forum_posts')->where('id', $first->id)->update([
                        'body' => $data['body'], 'plain' => $plain, 'revision' => $first->revision + 1,
                    ]);
                    DB::table('forum_topics')->where('id', $id)->update(['title' => $data['title'], 'slug' => ForumChanges::slug($data['title'])]);
                    $this->changes->revision($first->id, $user->id, $first->revision + 1, $data['body'], $data['title']);
                    $this->changes->tags($id, $data['tags'] ?? []);
                } else {
                    $category = $this->changes->category($topic->category);
                    abort_unless(ForumAccess::mayPublish($user, $category, true) && $category->polls, 403, __('forum.read_only'));
                    ForumAccess::requireRules($user);
                }
            }
            $revision = $poll->revision + 1;
            DB::table('forum_polls')->where('topic_id', $id)->update([
                'revision' => $revision, 'state' => $state,
                'submitted_at' => $action === 'submit' ? DB::raw('clock_timestamp()') : null,
            ]);
            ForumChanges::audit($user->id, 'poll_'.$action, $id, $topic->category, null, ['state' => $poll->state], compact('state', 'revision'));

            return ['topic_id' => $id] + compact('state', 'revision');
        }, $action === 'submit' ? 'poll_submit' : null, $action === 'submit' ? $data['operation'] : null, ['topic' => $id] + $data);
    }

    public function decision(User $staff, int $id, array $data): array
    {
        return $this->changes->atomic($staff, function (User $staff) use ($id, $data): array {
            $owner = DB::table('forum_topics')->where('id', $id)->value('user_id');
            abort_unless($owner, 404);
            $author = User::whereKey($owner)->lockForUpdate()->firstOrFail();
            $topic = $this->changes->lockTopic($id, false);
            abort_unless(ForumAccess::staff($staff, $topic->category) && $staff->id !== $author->id, 403);
            $poll = DB::table('forum_polls')->where('topic_id', $id)->first();
            abort_unless($poll, 404);
            abort_unless($poll->state === 'pending' && $poll->revision === (int) $data['expected_revision'], 409, __('forum.conflict'));
            $reason = $data['reason'] ?? null;
            $revision = $poll->revision + 1;
            $state = $data['decision'] === 'approve' ? 'open' : 'changes_requested';
            $values = compact('state', 'revision', 'reason');
            if ($state === 'open') {
                $category = $this->changes->category($topic->category);
                abort_unless(! $author->closed_at && $author->email_verified_at && ! $topic->hidden_at &&
                    $category->polls && ForumAccess::mayPublish($author, $category, true), 403, __('forum.read_only'));
                ForumAccess::requireRules($author);
                $time = DB::selectOne('SELECT clock_timestamp() as ts')->ts;
                $values['approved_at'] = $time;
                $values['closes_at'] = \Illuminate\Support\Carbon::parse($time)->utc()->addDays($poll->duration)->toISOString();
                DB::table('forum_topics')->where('id', $id)->update(['published_at' => $time]);
                DB::table('forum_posts')->where('topic_id', $id)->where('seq', 1)->update(['published_at' => $time]);
            }
            DB::table('forum_polls')->where('topic_id', $id)->update($values);
            ForumChanges::audit($staff->id, 'poll_'.$data['decision'], $id, $topic->category, $reason, ['state' => 'pending'], compact('state', 'revision'));
            ForumChanges::event($state === 'open' ? 'poll_approved' : 'poll_changes', $staff->id, $author->id, $id, reason: $reason);

            return ['topic_id' => $id] + compact('state', 'revision') + array_intersect_key($values, array_flip(['approved_at','closes_at','reason']));
        }, 'poll_decision', $data['operation'], ['topic' => $id] + $data);
    }

    public function vote(User $user, int $id, ?int $option): array
    {
        return $this->changes->atomic($user, function (User $user) use ($id, $option): array {
            $this->changes->profile($user);
            $topic = $this->changes->lockTopic($id);
            $this->changes->writable($user, $topic, true);
            abort_unless(DB::table('forum_polls')->where('topic_id', $id)->where('state', 'open')
                ->whereRaw('closes_at > clock_timestamp()')->exists(), 409, __('forum.poll_closed'));
            $key = ['poll_id' => $id, 'user_id' => $user->id];
            if ($option === null) {
                DB::table('forum_votes')->where($key)->delete();
            } else {
                abort_unless(DB::table('forum_poll_options')->where('poll_id', $id)->where('id', $option)->exists(), 422, __('forum.invalid_options'));
                DB::table('forum_votes')->upsert([$key + ['option_id' => $option]], array_keys($key), ['option_id']);
            }

            return $this->projection($id, $user->id);
        });
    }

    public function projection(int $id, ?int $user): array
    {
        $poll = DB::table('forum_polls')->where('topic_id', $id)->select('question', 'closes_at')
            ->selectRaw("CASE WHEN closes_at <= clock_timestamp() THEN 'closed' ELSE state END as state")->first();
        $choice = $user ? DB::table('forum_votes')->where('poll_id', $id)->where('user_id', $user)->value('option_id') : null;
        $options = DB::table('forum_poll_options')->where('poll_id', $id)->orderBy('position')->get(['id','label']);
        $total = null;
        if ($choice || $poll->state === 'closed') {
            $votes = DB::table('forum_votes')->where('poll_id', $id)->groupBy('option_id')->selectRaw('option_id, count(*) as count')->pluck('count', 'option_id');
            $total = $votes->sum();
            foreach ($options as $option) {
                $option->count = $votes[$option->id] ?? 0;
                $option->percent = $total ? round(100 * $option->count / $total, 1) : 0;
            }
        }

        return compact('poll', 'choice', 'options', 'total');
    }

    public function close(object $topic, ?int $actor, string $reason, bool $due = false): bool
    {
        $poll = DB::table('forum_polls')->where('topic_id', $topic->id)->where('state', 'open');
        if ($due) {
            $poll->whereRaw('closes_at <= clock_timestamp()');
        }
        if (! $poll->update(['state' => 'closed', 'closed_at' => DB::raw('clock_timestamp()'), 'revision' => DB::raw('revision + 1')])) {
            return false;
        }
        ForumChanges::audit($actor, 'poll_close', $topic->id, $topic->category, $reason, ['state' => 'open'], ['state' => 'closed']);
        ForumChanges::event('poll_closed', $actor, $topic->user_id, $topic->id, reason: $actor ? $reason : null);

        return true;
    }
}
