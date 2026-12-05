<?php

namespace App\Http\Controllers;

use App\Accounts\SocialPolicy;
use App\Forum\ForumAccess;
use App\Forum\ForumInbox;
use App\Forum\ForumMarkdown;
use App\Forum\ForumPolls;
use App\Forum\ForumRead;
use App\Forum\ForumReputation;
use App\Forum\ProfileActivity;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;

final class ForumWeb
{
    public function __construct(private ForumRead $read, private ForumMarkdown $markdown, private ForumPolls $polls,
        private ForumInbox $inbox, private ForumReputation $reputation) {}

    public function index()
    {
        return view('forum.index', ['categories' => $this->read->categories(), 'popular' => $this->read->popular(), 'cloud' => $this->read->cloud()]);
    }

    public function category(Request $request, string $locale, string $key)
    {
        $category = DB::table('forum_categories')->where('key', $key)->where('archived', false)->first();
        abort_unless($category, 404, __('forum.missing'));

        return $this->listing($request, 'category', [$key => $category], ['section' => $key], $category->{$locale});
    }

    public function tag(Request $request, string $locale, string $key)
    {
        $tag = DB::table('forum_tags')->where('key', $key)->first();
        abort_unless($tag, 404, __('forum.missing'));

        return $this->listing($request, 'tag', [], ['tag' => $key], $tag->{$locale});
    }

    public function tracker(Request $request)
    {
        return $this->listing($request, 'tracker', [], [], __('forum.tracker'));
    }

    public function latest(Request $request)
    {
        $filters = $this->read->filters($request);
        $latest = $this->read->listing($filters, $request->user()?->id, true)->first();

        return response()->json(['id' => $latest?->id, 'at' => $latest?->last_at]);
    }

    public function polls(Request $request)
    {
        $defaultState = $request->query('state') === 'closed' ? 'closed' : 'open';
        return $this->listing($request, 'polls', [], ['kind' => 'poll', 'state' => $defaultState], __('forum.polls'));
    }

    public function search(Request $request)
    {
        return $this->listing($request, 'search', [], [], __('forum.search'));
    }

    private function listing(Request $request, string $mode, array $category, array $fixed, string $title)
    {
        $filters = $fixed + $this->read->filters($request);
        $user = $request->user()?->id;
        $query = $mode === 'search' ? $this->read->search($filters) : $this->read->listing($filters, $user, $mode === 'tracker');
        $rows = ($mode === 'tracker' ? $query->cursorPaginate(ForumRead::PAGE) : $query->simplePaginate(ForumRead::PAGE))->withQueryString();
        $tags = $this->read->tagsFor($rows->pluck('id')->all());
        $authors = $this->read->authorsFor($rows->pluck('last_user_id')->filter()->unique()->all());
        foreach ($rows as $row) {
            $author = $authors->get($row->last_user_id ?? 0);
            $row->author_handle = $author?->handle;
            $row->author_name = $author?->display_name;
            $row->author_avatar_key = $author?->avatar_key;
        }

        return view('forum.list', compact('rows', 'tags', 'mode', 'title', 'filters') + [
            'category' => reset($category) ?: null,
            'categories' => DB::table('forum_categories')->where('archived', false)->orderBy('position')->get(),
            'catalog' => DB::table('forum_tags')->orderBy('key')->get(),
        ]);
    }

    public function topic(Request $request, string $locale, int $id, ?string $slug = null)
    {
        $topic = $this->read->topic($id);
        $query = $request->validate(['page' => 'nullable|integer|min:1|max:10000', 'reply' => 'nullable|integer|min:1']);
        if ($topic->slug !== $slug) {
            return redirect()->route('forum.topic', compact('locale', 'id') + ['slug' => $topic->slug] + $query);
        }
        $posts = $this->read->author(DB::table('forum_public_posts as p')->where('p.topic_id', $id)->select('p.*'), 'p.user_id')
            ->orderBy('p.seq')->simplePaginate(ForumRead::PAGE)->withQueryString();
        abort_if($posts->isEmpty(), 404, __('forum.missing'));
        $quoteIds = $posts->pluck('reply_to_post_id')->filter()->unique()->all();
        $quotes = $this->read->author(DB::table('forum_public_posts as p')->whereIn('p.id', $quoteIds)->select('p.id', 'p.plain'), 'p.user_id')
            ->get()->keyBy('id');
        foreach ($posts as $post) {
            $post->html = $this->markdown->render($post->body)['html'];
        }
        $tags = $this->read->tagsFor([$id])->get($id, collect());
        $category = DB::table('forum_categories')->where('key', $topic->category)->first();
        $identity = $request->user();
        $user = $identity?->id;
        $member = $identity?->email_verified_at && DB::table('forum_profiles')->where('user_id', $user)->exists();
        $canWrite = $member && ! $topic->locked_at && ForumAccess::mayPublish($identity, $category);
        $staff = $identity && ForumAccess::staff($identity, $category->key);
        $poll = $topic->kind === 'poll' ? $this->polls->projection($id, $user) : null;
        $reactionCounts = DB::table('forum_post_reactions')->whereIn('post_id', $posts->pluck('id'))->groupBy('post_id', 'reaction')
            ->selectRaw('post_id, reaction, count(*) as count')->get()->groupBy('post_id');
        $reactionChoices = DB::table('forum_post_reactions')->whereIn('post_id', $posts->pluck('id'))->where('user_id', $user)->pluck('reaction', 'post_id');
        $reactions = DB::table('forum_reaction_types as r')->leftJoin('forum_category_reactions as cr', fn ($join) => $join
            ->on('cr.reaction', '=', 'r.key')->where('cr.category', $category->key))->select('r.*', 'cr.category')->orderBy('r.position')->get();
        $draft = $member ? DB::table('forum_drafts')->where('user_id', $user)->where('topic_id', $id)->first() : null;
        $draftData = $draft ? json_decode($draft->payload, true) : [];
        $reply = ($query['reply'] ?? null)
            ? $this->read->author(DB::table('forum_public_posts as p')->where('p.topic_id', $id)->where('p.id', $query['reply'])->select('p.id','p.plain'), 'p.user_id')->first()
            : null;
        $read = $user ? (int) DB::table('forum_read_state')->where('user_id', $user)->where('topic_id', $id)->value('last_read_seq') : 0;
        $unread = $user ? DB::table('forum_public_posts')->where('topic_id', $id)->where('seq', '>', $read)->orderBy('seq')->value('id') : null;
        $subscribed = $user && DB::table('forum_subscriptions')->where('user_id', $user)->where('topic_id', $id)->exists();

        return view('forum.topic', compact('topic', 'posts', 'quotes', 'tags', 'category', 'member', 'user', 'canWrite',
            'staff', 'poll', 'reactionCounts', 'reactionChoices', 'reactions', 'reply', 'read', 'unread', 'subscribed', 'draft', 'draftData'));
    }

    public function post(string $locale, int $id)
    {
        return redirect($this->read->postUrl($this->read->post($id)));
    }

    public function replyForm(Request $request, string $locale, int $id)
    {
        $topic = $this->read->topic($id);
        $hasProfile = DB::table('forum_profiles')->where('user_id', $request->user()->id)->exists();
        if (! $hasProfile) {
            return redirect()->route('forum.me', compact('locale'));
        }

        return redirect(route('forum.topic', compact('locale', 'id') + ['slug' => $topic->slug]).'#reply');
    }

    public function rules()
    {
        return view('forum.rules', ['rules' => DB::table('forum_rules_versions')->latest('id')->first()]);
    }

    public function newTopic(Request $request)
    {
        $data = $request->validate(['draft' => 'nullable|uuid', 'section' => 'nullable|alpha_dash:ascii|max:32', 'kind' => 'nullable|in:topic,bug,poll']);
        $profile = DB::table('forum_profiles')->where('user_id', $request->user()->id)->exists();
        if (! $profile) {
            return redirect()->route('forum.me', ['locale' => app()->getLocale()]);
        }
        $draft = isset($data['draft']) ? DB::table('forum_drafts')->where('user_id', $request->user()->id)->whereNull('topic_id')->find($data['draft']) : null;
        abort_if(isset($data['draft']) && ! $draft, 404);
        $values = $draft ? json_decode($draft->payload, true) : ['category' => $data['section'] ?? '', 'kind' => $data['kind'] ?? 'topic'];
        if (($values['kind'] ?? '') === 'bug' && ! isset($values['body'])) {
            $values['body'] = __('forum.bug_template');
        }

        return $this->compose($request, $values, $draft);
    }

    public function compose(Request $request, array $values, ?object $draft = null, ?object $post = null, ?object $topic = null, ?object $poll = null)
    {
        $categories = DB::table('forum_categories')->where('writable', true)->where('archived', false)->orderBy('position')->get()
            ->filter(fn ($category) => ForumAccess::mayPublish($request->user(), $category, true));

        return view('forum.compose', compact('values', 'draft', 'post', 'topic', 'poll', 'categories') + [
            'tags' => DB::table('forum_tags')->where('archived', false)->orderBy('key')->get(),
            'draftId' => $draft?->id ?? (string) Str::uuid(),
        ]);
    }

    public function edit(Request $request, string $locale, int $id)
    {
        $post = $this->read->post($id);
        $topic = $this->read->topic($post->topic_id);
        abort_unless($post->user_id === $request->user()->id && ($post->seq !== 1 || $topic->kind !== 'poll') &&
            ! $topic->locked_at && DB::table('forum_posts')->where('id', $id)->whereRaw("published_at + interval '30 minutes' > clock_timestamp()")->exists(),
            403, __('forum.edit_expired'));

        return $this->compose($request, [
            'body' => $post->body, 'title' => $topic->title,
            'tags' => $this->read->tagsFor([$topic->id])->get($topic->id, collect())->pluck('key')->all(),
        ], post: $post, topic: $topic);
    }

    public function editTopic(Request $request, string $locale, int $id)
    {
        $this->read->topic($id);
        return $this->edit($request, $locale, DB::table('forum_public_posts')->where('topic_id', $id)->where('seq', 1)->value('id'));
    }

    public function history(Request $request, string $locale, int $id)
    {
        $post = DB::table('forum_posts')->find($id);
        abort_unless($post, 404);
        $category = DB::table('forum_topics')->where('id', $post->topic_id)->value('category');
        if (! ForumAccess::staff($request->user(), $category)) {
            $this->read->post($id);
            abort_unless($post->user_id === $request->user()->id, 404);
        }

        return view('forum.history', ['revisions' => DB::table('forum_post_revisions')->where('post_id', $id)->orderByDesc('revision')->simplePaginate(25)]);
    }

    public function pollRequest(Request $request, string $locale, int $id)
    {
        $topic = DB::table('forum_topics')->where('user_id', $request->user()->id)->whereNull('published_at')->where('kind', 'poll')->find($id);
        abort_unless($topic, 404);
        $poll = DB::table('forum_polls')->where('topic_id', $id)->first();
        $post = DB::table('forum_posts')->where('topic_id', $id)->where('seq', 1)->first();
        $values = [
            'body' => $post->body, 'title' => $topic->title, 'question' => $poll->question, 'duration' => $poll->duration,
            'options' => DB::table('forum_poll_options')->where('poll_id', $id)->orderBy('position')->pluck('label')->all(),
            'tags' => $this->read->tagsFor([$id])->get($id, collect())->pluck('key')->all(),
        ];

        return $this->compose($request, $values, post: $post, topic: $topic, poll: $poll);
    }

    public function me(Request $request)
    {
        $user = $request->user()->id;
        $profile = DB::table('forum_profiles')->where('user_id', $user)->first();
        $avatarKey = DB::table('profiles')->where('user_id', $user)->value('avatar_key');
        $titles = $this->reputation->titles($user)->get();
        $ledger = DB::table('forum_reputation_events as e')->join('forum_public_posts as p','p.id','=','e.post_id')
            ->where('e.user_id', $user)->select('e.kind','e.points','e.post_id','e.earned_on','e.reason')->orderByDesc('e.id')->limit(20)->get();

        return view('forum.me', compact('profile', 'titles', 'ledger', 'avatarKey'));
    }

    public function profile(Request $request, ProfileActivity $activity, SocialPolicy $policy, string $locale, string $handle)
    {
        $profile = DB::table('forum_profiles as p')->join('users as u', 'u.id', '=', 'p.user_id')->whereNull('u.closed_at')
            ->leftJoin('profiles as player', 'player.user_id', '=', 'p.user_id')
            ->where('p.handle', $handle)->first([
                'p.user_id', 'p.handle', 'p.display_name', 'p.bio', 'p.created_at', 'p.reputation', 'p.selected_title',
                'player.avatar_key', 'player.about', 'player.birth_date', 'player.show_birth_date', 'player.website', 'player.profile_visibility',
            ]);
        abort_unless($profile, 404);
        $tab = $request->query('tab') === 'replies' ? 'replies' : 'topics';
        $titles = $this->reputation->titles($profile->user_id)->get();
        $posts = DB::table('forum_public_posts as p')->join('forum_public_topics as t', 'p.topic_id', '=', 't.id')
            ->where('p.user_id', $profile->user_id)->where('p.seq', $tab === 'topics' ? '=' : '>', 1)
            ->orderByDesc('p.id')->select('p.id', 'p.published_at', 't.title')->simplePaginate(25)->withQueryString();

        $heatmap = $activity->calendar($profile->user_id);
        $viewer = $request->user();
        $showAbout = $viewer?->email_verified_at && $profile->profile_visibility
            && $policy->canView((int) $viewer->id, $profile, $profile->profile_visibility);
        $birthDate = $showAbout && ((int) $viewer->id === (int) $profile->user_id || $profile->show_birth_date)
            ? $profile->birth_date : null;
        return view('forum.profile', compact('profile', 'titles', 'tab', 'posts', 'heatmap', 'showAbout', 'birthDate'));
    }

    public function drafts(Request $request)
    {
        $user = $request->user()->id;
        $drafts = DB::table('forum_drafts')->where('user_id', $user)->orderByDesc('updated_at')->get();
        $requests = DB::table('forum_polls as p')->join('forum_topics as t', 't.id', '=', 'p.topic_id')
            ->where('t.user_id', $user)->whereNull('t.published_at')->orderByDesc('t.id')->get(['t.id','t.title','p.state']);

        return view('forum.drafts', compact('drafts', 'requests'));
    }

    public function subscriptions(Request $request)
    {
        return $this->listing($request, 'subscriptions', [], ['scope' => 'subscriptions'], __('forum.subscriptions'));
    }

    public function notifications(Request $request)
    {
        $query = $this->inbox->visible($request->user()->id);
        $through = (clone $query)->reorder()->max('n.id');
        $onlyUnread = $request->query('scope') === 'unread';
        $rows = $query->when($onlyUnread, fn ($q) => $q->whereNull('n.read_at'))->orderByDesc('n.id')->simplePaginate(25)->withQueryString();
        $subjects = DB::table('forum_public_topics')->whereIn('id', $rows->pluck('topic_id')->filter()->unique()->all())->pluck('title','id');

        return view('forum.notifications', compact('rows', 'through', 'onlyUnread', 'subjects'));
    }

    public function unread(Request $request)
    {
        return response()->json(['count' => $this->inbox->visible($request->user()->id)->whereNull('n.read_at')->count()]);
    }

    public function sanctions(Request $request)
    {
        return view('forum.sanctions', ['sanctions' => ForumAccess::sanctions($request->user()->id)
            ->orderByDesc('id')->get(['kind','category','reason','starts_at','ends_at'])]);
    }
}
