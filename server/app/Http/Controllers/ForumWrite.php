<?php

namespace App\Http\Controllers;

use App\Forum\ForumAccess;
use App\Forum\ForumChanges;
use App\Forum\ForumInbox;
use App\Forum\ForumMarkdown;
use App\Forum\ForumModeration;
use App\Forum\ForumPolls;
use App\Forum\ForumRead;
use App\Forum\ForumReputation;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\RateLimiter;
use Symfony\Component\HttpKernel\Exception\HttpExceptionInterface;

final class ForumWrite
{
    public function __construct(private ForumChanges $changes, private ForumRead $read, private ForumMarkdown $markdown,
        private ForumPolls $polls, private ForumReputation $reputation, private ForumInbox $inbox, private ForumModeration $moderation) {}

    public function profile(Request $request)
    {
        $data = $request->validate([
            'display_name' => 'required|string|min:2|max:80', 'handle' => 'nullable|string|max:24', 'bio' => 'nullable|string|max:240',
            'auto_subscribe' => 'nullable|boolean', 'notify_replies' => 'nullable|boolean', 'notify_subscriptions' => 'nullable|boolean',
        ]);
        $data['bio'] ??= '';
        $this->changes->saveProfile($request->user(), $data);

        return $this->result($request, ['saved' => true], $this->url('me'));
    }

    public function selectTitle(Request $request)
    {
        $data = $request->validate(['title' => 'nullable|integer|min:1']);
        $this->reputation->selectTitle($request->user(), $data['title'] ?? null);

        return $this->result($request, ['title' => $data['title'] ?? null], $this->url('me'));
    }

    public function accept(Request $request)
    {
        $version = $request->validate(['version' => 'required|integer|min:1'])['version'];
        $this->changes->atomic($request->user(), function ($user) use ($version): void {
            abort_unless(DB::table('forum_rules_versions')->where('id', $version)->exists(), 404);
            abort_unless((int) DB::table('forum_rules_versions')->max('id') === (int) $version, 409, __('forum.conflict'));
            DB::table('forum_rules_acceptances')->insertOrIgnore(['user_id' => $user->id, 'version' => $version]);
        });

        return $this->result($request, ['accepted' => $version], $this->url('rules'));
    }

    public static function contentFields(bool $draft = false): array
    {
        $required = $draft ? 'nullable' : 'required';

        return [
            'title' => $required.'|string|'.($draft ? '' : 'min:10|').'max:120',
            'body' => $required.'|string|max:20000', 'category' => $required.'|alpha_dash:ascii|max:32',
            'language' => $required.'|in:ru,en', 'kind' => $required.'|in:topic,bug,poll',
            'tags' => 'nullable|array|max:5', 'tags.*' => 'required|alpha_dash:ascii|max:32|distinct',
            'question' => 'nullable|string|max:180', 'options' => 'nullable|array|max:8',
            'options.*' => 'nullable|string|max:80', 'duration' => 'nullable|integer|min:1|max:30',
            'reply_to' => 'nullable|integer|min:1',
        ];
    }

    private function publishFields(): array
    {
        return ['operation' => 'required|uuid', 'draft_id' => 'nullable|uuid', 'draft_revision' => 'nullable|integer|min:0'];
    }

    public function create(Request $request)
    {
        if ($request->input('intent') === 'draft') {
            return $this->draft($request, app()->getLocale());
        }
        if ($request->input('intent') === 'preview') {
            return $this->preview($request);
        }
        $data = $request->validate(self::contentFields() + $this->publishFields());
        $result = $this->changes->create($request->user(), $data);

        return $this->result($request, $result, $result['state'] === 'draft'
            ? $this->url('poll_request', ['id' => $result['topic_id']]) : $this->url('post', ['id' => $result['post_id']]));
    }

    public function reply(Request $request, string $locale, int $id)
    {
        if ($request->input('intent') === 'draft') {
            $request->merge(['topic_id' => $id]);
            return $this->draft($request, $locale);
        }
        if ($request->input('intent') === 'preview') {
            return $this->preview($request);
        }
        $data = $request->validate([
            'body' => 'required|string|max:20000', 'reply_to' => 'nullable|integer|min:1',
        ] + $this->publishFields());
        $result = $this->changes->reply($request->user(), $id, $data);

        return $this->result($request, $result, $this->url('post', ['id' => $result['post_id']]));
    }

    public function edit(Request $request, string $locale, int $id)
    {
        if ($request->input('intent') === 'preview') {
            return $this->preview($request);
        }
        $data = $request->validate([
            'body' => 'required|string|max:20000', 'title' => 'nullable|string|min:10|max:120',
            'tags' => 'nullable|array|max:5', 'tags.*' => 'required|alpha_dash:ascii|max:32|distinct',
            'expected_revision' => 'required|integer|min:1',
        ]);
        $result = $this->changes->edit($request->user(), $id, $data);
        if (! empty($result['conflict'])) {
            return $request->expectsJson() ? response()->json($result, 409) : response()->view('forum.conflict', [
                'id' => $id, 'current' => $result['current'], 'revision' => $result['revision'], 'values' => $data,
            ], 409);
        }

        return $this->result($request, $result, $this->url('post', ['id' => $id]));
    }

    public function draft(Request $request, string $locale, ?string $draft = null)
    {
        $data = $request->validate(self::contentFields(true) + [
            'draft_id' => 'required|uuid', 'draft_revision' => 'required|integer|min:0', 'topic_id' => 'nullable|integer|min:1',
        ]);
        abort_if($draft && $draft !== $data['draft_id'], 404);
        $topic = isset($data['topic_id']) ? (int) $data['topic_id'] : null;
        try {
            $result = $this->changes->saveDraft($request->user(), $data['draft_id'], $topic, (int) $data['draft_revision'],
                array_intersect_key($data, self::contentFields(true)));
        } catch (HttpExceptionInterface $error) {
            if ($error->getStatusCode() !== 409 || $request->expectsJson()) {
                throw $error;
            }
            $current = DB::table('forum_drafts')->where('id', $data['draft_id'])->where('user_id', $request->user()->id)
                ->where('topic_id', $topic)->first();
            return response()->view('forum.draft-conflict', ['draft' => $current, 'values' => $data, 'topic' => $topic,
                'message' => $error->getMessage()], 409);
        }

        return $this->result($request, $result, $topic ? $this->url('topic', ['id' => $topic]).'#reply'
            : $this->url('new', ['draft' => $result['id']]));
    }

    public function deleteDraft(Request $request, string $locale, string $draft)
    {
        $this->changes->atomic($request->user(), function ($user) use ($draft): void {
            abort_unless(DB::table('forum_drafts')->where('user_id', $user->id)->where('id', $draft)->delete(), 404);
        });

        return $this->result($request, ['deleted' => true], $this->url('drafts'));
    }

    public function preview(Request $request)
    {
        $data = $request->validate(['body' => 'required|string|max:20000', 'candidate' => 'nullable|string|max:20000']);
        $result = $this->markdown->render($data['body'], true);
        if ($request->expectsJson()) {
            return response()->json(['html' => $result['html'], 'visual' => $result['visual'],
                'equivalent' => ! isset($data['candidate']) || $this->markdown->render($data['candidate'], true)['html'] === $result['html']]);
        }

        return back()->withInput()->with('forum_preview', $result['html']);
    }

    public function poll(Request $request, string $locale, int $id, string $action)
    {
        $fields = match ($action) {
            'edit' => array_diff_key(self::contentFields(), array_flip(['category','kind','language'])),
            'submit' => ['operation' => 'required|uuid'],
            default => [],
        };
        $data = $request->validate($fields + ['expected_revision' => 'required|integer|min:1']);
        if ($action === 'submit') {
            $key = 'forum-submit:'.$request->user()->id;
            if (! DB::table('forum_operations')->where('user_id', $request->user()->id)->where('kind', 'poll_submit')->where('operation', $data['operation'])->exists()) {
                abort_if(RateLimiter::tooManyAttempts($key, config('forum.limits.poll')), 429, __('forum.rate_limit'), ['Retry-After' => RateLimiter::availableIn($key)]);
                RateLimiter::hit($key, 86400);
            }
        }
        $result = $this->polls->ownerChange($request->user(), $id, $action, $data);

        return $this->result($request, $result, $this->url('poll_request', ['id' => $id]));
    }

    public function vote(Request $request, string $locale, int $id)
    {
        $option = $request->isMethod('DELETE') ? null : $request->validate(['option' => 'required|integer|min:1'])['option'];
        $result = $this->polls->vote($request->user(), $id, $option);

        return $this->result($request, $result, $this->url('topic', ['id' => $id]));
    }

    public function reaction(Request $request, string $locale, int $id)
    {
        $data = $request->validate([
            'reaction' => ($request->isMethod('DELETE') ? 'nullable' : 'required').'|alpha_dash:ascii|max:32', 'operation' => 'nullable|uuid',
        ]);
        $result = $this->reputation->reaction($request->user(), $id, $request->isMethod('DELETE') ? null : $data['reaction'], $data['operation'] ?? null);

        return $this->result($request, $result, $this->url('post', ['id' => $id]));
    }

    public function subscription(Request $request, string $locale, int $id)
    {
        $set = ! $request->isMethod('DELETE');
        $this->changes->atomic($request->user(), function ($user) use ($id, $set): void {
            $this->changes->profile($user);
            $this->changes->lockTopic($id);
            $values = ['user_id' => $user->id, 'topic_id' => $id];
            if ($set) {
                DB::table('forum_subscriptions')->insertOrIgnore($values);
            } else {
                DB::table('forum_subscriptions')->where($values)->delete();
            }
        });

        return $this->result($request, ['subscribed' => $set], $this->url('topic', ['id' => $id]));
    }

    public function read(Request $request, string $locale, int $id)
    {
        $seq = $request->validate(['seq' => 'required|integer|min:1'])['seq'];
        $result = $this->changes->atomic($request->user(), function ($user) use ($id, $seq): array {
            $this->changes->lockTopic($id);
            $post = DB::table('forum_public_posts')->where('topic_id', $id)->where('seq', $seq)->first();
            abort_unless($post, 404);
            DB::statement('INSERT INTO forum_read_state (user_id,topic_id,last_read_seq) VALUES (?,?,?) ON CONFLICT (user_id,topic_id)
                DO UPDATE SET last_read_seq = greatest(forum_read_state.last_read_seq, excluded.last_read_seq)', [$user->id,$id,$seq]);

            return ['last_read_seq' => DB::table('forum_read_state')->where('topic_id', $id)->where('user_id', $user->id)->value('last_read_seq'), 'post' => $post->id];
        });

        return $this->result($request, $result, $this->url('post', ['id' => $result['post']]));
    }

    public function solution(Request $request, string $locale, int $id)
    {
        $post = $request->validate(['post' => 'nullable|integer|min:1'])['post'] ?? null;
        $post = $post === null ? null : (int) $post;
        $this->changes->atomic($request->user(), function ($user) use ($id, $post): void {
            $topic = $this->changes->lockTopic($id);
            $this->changes->writable($user, $topic);
            abort_unless($topic->category === 'help' && ($topic->user_id === $user->id || ForumAccess::staff($user, 'help')), 403);
            if ($post) {
                abort_unless(DB::table('forum_public_posts')->where('topic_id', $id)->where('seq', '>', 1)
                    ->where('user_id', '<>', $topic->user_id)->where('id', $post)->exists(), 404);
            }
            if ($topic->solution_id !== $post) {
                DB::table('forum_topics')->where('id', $id)->update(['solution_id' => $post, 'revision' => $topic->revision + 1]);
            }
        });

        return $this->result($request, ['solution' => $post], $this->url('topic', ['id' => $id]));
    }

    public function report(Request $request, string $locale, int $id)
    {
        $data = $request->validate([
            'code' => 'required|in:spam,harassment,privacy,off_topic,other', 'explanation' => 'nullable|string|max:500',
            'expected_revision' => 'required|integer|min:1',
        ]);

        return $this->result($request, $this->moderation->report($request->user(), $id, $data), $this->url('post', ['id' => $id]));
    }

    public function readNotification(Request $request)
    {
        $data = $request->validate(['id' => 'required_without:through|nullable|integer|min:1', 'through' => 'nullable|integer|min:1', 'open' => 'nullable|boolean']);
        $user = $request->user();
        $id = $data['id'] ?? null;
        $this->inbox->read($user, $id, $data['through'] ?? null);
        $destination = $this->url('notifications');
        if ($id && ! empty($data['open'])) {
            $item = $this->inbox->visible($user->id)->where('n.id', $id)->first();
            if ($item && $item->post_id && DB::table('forum_public_posts')->where('id', $item->post_id)->exists()) {
                $destination = $this->url('post', ['id' => $item->post_id]);
            } elseif ($item && $item->topic_id && DB::table('forum_public_topics')->where('id', $item->topic_id)->exists()) {
                $destination = $this->url('topic', ['id' => $item->topic_id]);
            } elseif ($item?->kind === 'poll_changes') {
                $destination = $this->url('poll_request', ['id' => $item->topic_id]);
            } elseif (str_starts_with($item?->kind ?? '', 'sanction_')) {
                $destination = $this->url('sanctions');
            } elseif ($item && in_array($item->kind, ['title','revoke_title','award','revoke_award'], true)) {
                $destination = $this->url('me');
            }
        }
        return $this->result($request, ['read' => true], $destination);
    }

    private function url(string $name, array $parameters = []): string
    {
        return route('forum.'.$name, ['locale' => app()->getLocale()] + $parameters);
    }

    private function result(Request $request, array $result, string $url)
    {
        return $request->expectsJson() ? response()->json($result + ['url' => $url]) : redirect($url, 303)->with('notice', __('forum.saved'));
    }
}
