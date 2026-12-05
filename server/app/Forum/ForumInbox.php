<?php

namespace App\Forum;

use App\Models\User;
use Illuminate\Database\Query\Builder;
use Illuminate\Support\Facades\DB;

final class ForumInbox
{
    public function __construct(private ForumChanges $changes, private ForumPolls $polls) {}

    public function visible(int $user): Builder
    {
        return DB::table('forum_notifications as n')->join('forum_outbox as e', 'e.id', '=', 'n.event_id')
            ->where('n.recipient_id', $user)->where(function ($query): void {
                $query->whereNotIn('n.kind', ['reply', 'subscription', 'poll_update'])
                    ->orWhere(function ($social): void {
                        $social->whereExists(fn ($q) => $q->from('forum_public_topics as t')->whereColumn('t.id', 'e.topic_id'))
                            ->where(fn ($q) => $q->whereNull('e.post_id')->orWhereExists(fn ($p) => $p
                                ->from('forum_public_posts as p')->whereColumn('p.id', 'e.post_id')
                                ->where(fn ($parent) => $parent->whereNull('p.reply_to_post_id')->orWhereExists(
                                    fn ($r) => $r->from('forum_public_posts as parent')->whereColumn('parent.id', 'p.reply_to_post_id')
                                ))));
                    });
            })->select('n.*', 'e.topic_id', 'e.post_id')
            ->selectRaw('CASE WHEN e.recipient_id = n.recipient_id THEN e.reason END AS reason');
    }

    public function read(User $identity, ?int $id, ?int $through): void
    {
        $this->changes->atomic($identity, function (User $user) use ($id, $through): void {
            $ids = $this->visible($user->id)->select('n.id');
            if ($id) {
                abort_unless((clone $ids)->where('n.id', $id)->exists(), 404);
                $ids->where('n.id', $id);
            } else {
                abort_unless((clone $ids)->where('n.id', $through)->exists(), 404);
                $ids->where('n.id', '<=', $through);
            }
            DB::table('forum_notifications')->whereIn('id', $ids)->whereNull('read_at')->update(['read_at' => DB::raw('clock_timestamp()')]);
        });
    }

    public function maintain(): int
    {
        $expired = DB::table('forum_polls')->where('state', 'open')->whereRaw('closes_at <= clock_timestamp()')->limit(200)->pluck('topic_id');
        foreach ($expired as $id) {
            DB::transaction(function () use ($id): void {
                $this->polls->close($this->changes->lockTopic($id, false), null, 'expired', true);
            }, 4);
        }
        $pending = DB::table('forum_outbox')->whereNull('delivered_at')->orderBy('id')->limit(200)->pluck('id');
        foreach ($pending as $id) {
            DB::transaction(fn () => $this->deliver($id), 4);
        }

        return $pending->count();
    }

    private function deliver(int $id): void
    {
        $event = DB::table('forum_outbox')->whereNull('delivered_at')->lockForUpdate()->find($id);
        if (! $event) {
            return;
        }
        $recipients = $event->recipient_id ? [$event->recipient_id => $event->kind] : [];
        if (in_array($event->kind, ['reply', 'poll_closed'], true) &&
            DB::table('forum_public_topics')->where('id', $event->topic_id)->exists()) {
            $post = $event->post_id ? DB::table('forum_public_posts')->find($event->post_id) : null;
            $parent = $post?->reply_to_post_id ? DB::table('forum_public_posts')->find($post->reply_to_post_id) : null;
            $visible = ! $event->post_id || ($post && (! $post->reply_to_post_id || $parent));
            if ($visible) {
                $followers = DB::table('forum_subscriptions as s')->join('forum_profiles as p', 'p.user_id', '=', 's.user_id')
                    ->where('s.topic_id', $event->topic_id)->where('s.started_at', '<=', $event->created_at)
                    ->where('p.notify_subscriptions', true)->pluck('s.user_id');
                foreach ($followers as $user) {
                    $recipients[$user] ??= $event->kind === 'reply' ? 'subscription' : 'poll_update';
                }
                if ($parent && DB::table('forum_profiles')->where('user_id', $parent->user_id)->where('notify_replies', true)->exists()) {
                    $recipients[$parent->user_id] = 'reply';
                }
                unset($recipients[$event->actor_id]);
            }
        }
        ksort($recipients);
        foreach ($recipients as $user => $kind) {
            $account = User::whereKey($user)->lockForUpdate()->first();
            if (! $account || $account->closed_at || (in_array($kind, ['reply','subscription','poll_update'], true) &&
                ForumAccess::sanctions($user)->where('kind', 'ban')->exists())) {
                continue;
            }
            if (in_array($kind, ['subscription','poll_update'], true) &&
                ! DB::table('forum_subscriptions')->where('user_id', $user)->where('topic_id', $event->topic_id)
                    ->where('started_at', '<=', $event->created_at)->exists()) {
                continue;
            }
            if ($kind === 'reply' && ! DB::table('forum_profiles')->where('user_id', $user)->where('notify_replies', true)->exists()) {
                continue;
            }
            DB::table('forum_notifications')->insertOrIgnore(['event_id' => $id, 'recipient_id' => $user, 'kind' => $kind]);
        }
        DB::table('forum_outbox')->where('id', $id)->update(['delivered_at' => DB::raw('clock_timestamp()')]);
    }
}
