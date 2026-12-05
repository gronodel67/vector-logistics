<?php

namespace App\Forum;

use App\Models\User;
use Closure;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;
use Illuminate\Validation\ValidationException;

final class ForumChanges
{
    public function __construct(private ForumMarkdown $markdown) {}

    public function atomic(User $identity, Closure $mutation, ?string $kind = null, ?string $key = null, array $data = []): mixed
    {
        return DB::transaction(function () use ($identity, $mutation, $kind, $key, $data) {
            $user = ForumAccess::lockedIdentity($identity);
            abort_if(ForumAccess::sanctions($user->id)->where('kind', 'ban')->exists(), 403, __('forum.banned'));
            if ($key === null) {
                return $mutation($user);
            }
            $criteria = ['user_id' => $user->id, 'kind' => $kind, 'operation' => $key];
            $digest = hash('sha256', json_encode($data, JSON_THROW_ON_ERROR));
            $previous = DB::table('forum_operations')->where($criteria)->first();
            if ($previous) {
                abort_unless(hash_equals($previous->digest, $digest), 409, __('forum.conflict'));

                return json_decode($previous->result, true, flags: JSON_THROW_ON_ERROR);
            }
            $result = $mutation($user);
            DB::table('forum_operations')->insert($criteria + ['digest' => $digest, 'result' => json_encode($result, JSON_THROW_ON_ERROR)]);

            return $result;
        }, 4);
    }

    public function lockTopic(int $id, bool $public = true): object
    {
        $topic = DB::table('forum_topics')->lockForUpdate()->find($id);
        abort_unless($topic && (! $public || DB::table('forum_public_topics')->where('id', $id)->exists()), 404, __('forum.missing'));

        return $topic;
    }

    public function writable(User $user, object $topic, bool $rules = false): void
    {
        $category = $this->category($topic->category);
        abort_unless(! $topic->locked_at && ForumAccess::mayPublish($user, $category), 403, __('forum.read_only'));
        if ($rules) {
            ForumAccess::requireRules($user);
        }
    }

    public function category(string $key): object
    {
        $category = DB::table('forum_categories')->where('key', $key)->sharedLock()->first();
        abort_unless($category, 404);

        return $category;
    }

    public function profile(User $user): object
    {
        $profile = DB::table('forum_profiles')->where('user_id', $user->id)->first();
        abort_unless($profile, 403, __('forum.profile_first'));

        return $profile;
    }

    public function saveProfile(User $user, array $data): void
    {
        $this->atomic($user, function (User $user) use ($data): void {
            $values = array_intersect_key($data, array_flip(['display_name','bio','auto_subscribe','notify_replies','notify_subscriptions']));
            if (! DB::table('forum_profiles')->where('user_id', $user->id)->exists()) {
                $handle = strtolower($data['handle'] ?? '');
                if (! preg_match('/^[a-z0-9_]{3,24}$/D', $handle) ||
                    in_array($handle, ['admin','administrator','moderator','root','system','forum','support','staff','deleted','vector_logistics'], true) ||
                    ! DB::table('forum_profiles')->insertOrIgnore(['user_id' => $user->id, 'handle' => $handle] + $values)) {
                    throw ValidationException::withMessages(['handle' => __('forum.handle_invalid')]);
                }
                return;
            }
            DB::table('forum_profiles')->where('user_id', $user->id)->update($values);
        });
    }

    public function saveDraft(User $user, string $id, ?int $topic, int $revision, array $payload): array
    {
        return $this->atomic($user, function (User $user) use ($id, $topic, $revision, $payload): array {
            $this->profile($user);
            if ($topic) {
                $this->lockTopic($topic);
            }
            $draft = $this->draft($user, $id, $revision, $topic);
            if (! $draft) {
                $query = DB::table('forum_drafts')->where('user_id', $user->id)->where('topic_id', $topic);
                abort_if($topic ? $query->exists() : $query->count() >= 10, 409, __('forum.draft_limit'));
            }
            $values = ['user_id' => $user->id, 'topic_id' => $topic, 'revision' => $revision + 1,
                'payload' => json_encode($payload, JSON_THROW_ON_ERROR), 'updated_at' => DB::raw('clock_timestamp()')];
            if ($draft) {
                DB::table('forum_drafts')->where('id', $id)->update($values);
            } else {
                abort_unless(DB::table('forum_drafts')->insertOrIgnore(['id' => $id] + $values), 409, __('forum.conflict'));
            }

            return ['id' => $id, 'revision' => $revision + 1, 'saved_at' => DB::table('forum_drafts')->where('id', $id)->value('updated_at')];
        });
    }

    private function draft(User $user, string $id, int $revision, ?int $topic): ?object
    {
        $draft = DB::table('forum_drafts')->where('id', $id)->where('user_id', $user->id)->first();
        abort_if(! $draft && $revision > 0, 404);
        abort_if($draft && ($draft->topic_id !== $topic || $draft->revision !== $revision), 409, __('forum.conflict'));

        return $draft;
    }

    private function consumeDraft(User $user, array $data, ?int $topic): void
    {
        if (! empty($data['draft_id']) && $this->draft($user, $data['draft_id'], $data['draft_revision'] ?? 0, $topic)) {
            DB::table('forum_drafts')->where('id', $data['draft_id'])->where('user_id', $user->id)->delete();
        }
    }

    public function create(User $user, array $data): array
    {
        return $this->atomic($user, function (User $user) use ($data): array {
            $profile = $this->profile($user);
            $category = $this->category($data['category']);
            ForumAccess::requireRules($user);
            abort_unless(ForumAccess::mayPublish($user, $category, true), 403, __('forum.read_only'));
            abort_if($data['kind'] === 'bug' && $category->key !== 'help', 422, __('forum.bad_category'));
            $poll = $data['kind'] === 'poll';
            abort_if($poll && ! $category->polls, 403, __('forum.read_only'));
            $now = $poll ? null : DB::raw('clock_timestamp()');
            $topic = DB::table('forum_topics')->insertGetId([
                'category' => $category->key, 'user_id' => $user->id, 'title' => $data['title'],
                'slug' => self::slug($data['title']), 'language' => $data['language'], 'kind' => $data['kind'], 'published_at' => $now,
            ]);
            $post = $this->insertPost($topic, $user, 1, $data['body'], null, $now, $data['title']);
            $this->tags($topic, $data['tags'] ?? []);
            if ($poll) {
                $this->savePoll($topic, $data);
            }
            if ($profile->auto_subscribe) {
                DB::table('forum_subscriptions')->insertOrIgnore(['user_id' => $user->id, 'topic_id' => $topic]);
            }
            $this->consumeDraft($user, $data, null);

            return ['topic_id' => $topic, 'post_id' => $post, 'revision' => 1, 'state' => $poll ? 'draft' : 'published'];
        }, 'topic', $data['operation'], $data);
    }

    public function reply(User $user, int $id, array $data): array
    {
        return $this->atomic($user, function (User $user) use ($id, $data): array {
            $this->profile($user);
            $topic = $this->lockTopic($id);
            $this->writable($user, $topic, true);
            $parent = $data['reply_to'] ?? null;
            if ($parent) {
                abort_unless(DB::table('forum_public_posts')->where('topic_id', $id)->where('id', $parent)->exists(), 404);
            }
            $post = $this->insertPost($id, $user, $topic->next_seq, $data['body'], $parent, DB::raw('clock_timestamp()'));
            DB::table('forum_topics')->where('id', $id)->increment('next_seq');
            self::event('reply', $user->id, null, $id, $post);
            $this->consumeDraft($user, $data, $id);

            return ['topic_id' => $id, 'post_id' => $post, 'revision' => 1, 'state' => 'published'];
        }, 'reply', $data['operation'], ['topic' => $id] + $data);
    }

    public function edit(User $user, int $id, array $data): array
    {
        $post = (new ForumRead)->post($id);
        return $this->atomic($user, function (User $user) use ($post, $id, $data): array {
            $topic = $this->lockTopic($post->topic_id);
            $this->writable($user, $topic);
            $current = DB::table('forum_public_posts')->where('id', $id)->first();
            abort_unless($current, 404);
            abort_unless($current->user_id === $user->id && ($current->seq !== 1 || $topic->kind !== 'poll') &&
                DB::table('forum_posts')->where('id', $id)->whereRaw("published_at + interval '30 minutes' > clock_timestamp()")->exists(), 403, __('forum.edit_expired'));
            if ($current->revision !== (int) $data['expected_revision']) {
                return ['conflict' => true, 'current' => $current->body, 'revision' => $current->revision];
            }
            $revision = $current->revision + 1;
            $title = $current->seq === 1 ? ($data['title'] ?? $topic->title) : null;
            if ($title !== null) {
                DB::table('forum_topics')->where('id', $topic->id)->update(['title' => $title, 'slug' => self::slug($title)]);
                if (array_key_exists('tags', $data)) {
                    $this->tags($topic->id, $data['tags']);
                }
            }
            DB::table('forum_posts')->where('id', $id)->update([
                'body' => $data['body'], 'plain' => $this->markdown->render($data['body'], true)['plain'],
                'revision' => $revision, 'edited_at' => DB::raw('clock_timestamp()'),
            ]);
            $this->revision($id, $user->id, $revision, $data['body'], $title);

            return ['topic_id' => $topic->id, 'post_id' => $id, 'revision' => $revision, 'state' => 'published'];
        });
    }

    private function insertPost(int $topic, User $user, int $seq, string $body, ?int $parent, mixed $time, ?string $title = null): int
    {
        $id = DB::table('forum_posts')->insertGetId([
            'topic_id' => $topic, 'user_id' => $user->id, 'seq' => $seq, 'reply_to_post_id' => $parent,
            'body' => $body, 'plain' => $this->markdown->render($body, true)['plain'], 'published_at' => $time,
        ]);
        $this->revision($id, $user->id, 1, $body, $title);

        return $id;
    }

    public function revision(int $post, int $actor, int $revision, string $body, ?string $title): void
    {
        DB::table('forum_post_revisions')->insert(['post_id' => $post, 'actor_id' => $actor, 'revision' => $revision, 'body' => $body, 'title' => $title]);
    }

    public function tags(int $topic, array $tags): void
    {
        if (count($tags) !== DB::table('forum_tags')->whereIn('key', $tags)->where('archived', false)->count()) {
            throw ValidationException::withMessages(['tags' => __('forum.invalid_tags')]);
        }
        DB::table('forum_topic_tags')->where('topic_id', $topic)->delete();
        DB::table('forum_topic_tags')->insert(array_map(fn ($tag) => ['topic_id' => $topic, 'tag' => $tag], $tags));
    }

    public function savePoll(int $topic, array $data): void
    {
        $options = array_values(array_filter(array_map('trim', $data['options'] ?? []), fn ($text) => $text !== ''));
        $normalized = array_map(fn ($text) => mb_strtolower(preg_replace('/\s+/u', ' ', $text)), $options);
        if (count($options) < 2 || count(array_unique($normalized)) !== count($options) || empty($data['question']) || empty($data['duration'])) {
            throw ValidationException::withMessages(['options' => __('forum.invalid_options')]);
        }
        DB::table('forum_polls')->upsert([[
            'topic_id' => $topic, 'question' => $data['question'], 'state' => 'draft', 'duration' => $data['duration'],
        ]], ['topic_id'], ['question','duration']);
        DB::table('forum_poll_options')->where('poll_id', $topic)->delete();
        foreach ($options as $position => $label) {
            DB::table('forum_poll_options')->insert(['poll_id' => $topic, 'label' => $label, 'position' => $position, 'normalized' => $normalized[$position]]);
        }
    }

    public static function slug(string $title): string
    {
        $slug = Str::limit(Str::slug($title), 120, '');

        return $slug === '' || in_array($slug, ['edit','reply'], true) ? 'topic' : $slug;
    }

    public static function event(string $kind, ?int $actor, ?int $recipient, ?int $topic = null, ?int $post = null, ?string $reason = null): void
    {
        DB::table('forum_outbox')->insert(['kind' => $kind, 'actor_id' => $actor, 'recipient_id' => $recipient,
            'topic_id' => $topic, 'post_id' => $post, 'reason' => $reason]);
    }

    public static function audit(?int $actor, string $action, int $target, ?string $category, ?string $reason, ?array $before = null, ?array $after = null): void
    {
        DB::table('forum_audit_events')->insert([
            'actor_id' => $actor, 'action' => $action, 'target_id' => $target, 'category' => $category, 'reason' => $reason,
            'previous' => $before === null ? null : json_encode($before, JSON_THROW_ON_ERROR),
            'next' => $after === null ? null : json_encode($after, JSON_THROW_ON_ERROR),
        ]);
    }
}
