<?php

namespace App\Http\Controllers;

use App\Forum\ForumAccess;
use App\Forum\ForumChanges;
use App\Forum\ForumMarkdown;
use App\Forum\ForumModeration;
use App\Forum\ForumPolls;
use App\Forum\ForumReputation;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;

final class ForumAdmin
{
    public function __construct(private ForumModeration $moderation, private ForumPolls $polls, private ForumChanges $changes,
        private ForumReputation $reputation, private ForumMarkdown $markdown) {}

    public function index(Request $request)
    {
        $staff = $request->user();
        $global = ForumAccess::staff($staff);
        $allowed = ForumAccess::grants($staff)->whereNotNull('category')->pluck('category');
        $scope = fn ($query) => $query->when(! $global, fn ($q) => $q->whereIn('t.category', $allowed));
        $queue = $scope(DB::table('forum_polls as p')->join('forum_topics as t', 't.id', '=', 'p.topic_id'))
            ->where('p.state', 'pending')->orderBy('p.submitted_at')->limit(40)->get(['t.id','t.title','t.category','p.question','p.revision']);
        $reports = $scope(DB::table('forum_reports as r')->join('forum_posts as p', 'p.id', '=', 'r.post_id')
            ->join('forum_topics as t', 't.id', '=', 'p.topic_id'))->where('r.status', 'open')->orderBy('r.id')->limit(60)
            ->get(['r.id','r.code','r.revision','r.explanation','r.post_id','r.reporter_id','t.title','t.category'])->groupBy('post_id');
        $selection = $request->validate(['item' => 'nullable|integer|min:1', 'tab' => 'nullable|in:poll,report,topic,post,catalog']);
        $item = null;
        if (isset($selection['item'])) {
            $id = $selection['item'];
            $item = match ($selection['tab'] ?? 'topic') {
                'poll' => $scope(DB::table('forum_topics as t')->join('forum_polls as p', 'p.topic_id', '=', 't.id')
                    ->join('forum_posts as b', fn ($j) => $j->on('b.topic_id','=','t.id')->where('b.seq', 1)))
                    ->where('p.state', 'pending')->where('t.id', $id)->first(['p.*','t.title','t.category','b.body']),
                'report' => $scope(DB::table('forum_reports as r')->join('forum_posts as b','b.id','=','r.post_id')
                    ->join('forum_topics as t','t.id','=','b.topic_id')->join('forum_post_revisions as v', fn ($j) => $j
                        ->on('v.post_id','=','b.id')->on('v.revision','=','r.revision')))
                    ->where('r.id', $id)->first(['r.*','t.title','t.category as current_category','t.id as topic_id','v.body']),
                'topic' => $scope(DB::table('forum_topics as t')->join('forum_posts as b', fn ($j) => $j->on('b.topic_id','=','t.id')->where('b.seq',1)))
                    ->where('t.id', $id)->first(['t.*','b.body']),
                'post' => $scope(DB::table('forum_topics as t')->join('forum_posts as b','b.topic_id','=','t.id'))
                    ->where('b.id', $id)->whereNotNull('t.published_at')->first(['b.*','t.title','t.category']),
                default => null,
            };
            abort_unless($item, 404);
            $item->html = $this->markdown->render($item->body)['html'];
            if (($selection['tab'] ?? '') === 'poll') {
                $item->options = DB::table('forum_poll_options')->where('poll_id', $item->topic_id)->orderBy('position')->pluck('label');
            }
            if (($selection['tab'] ?? '') === 'post') {
                $item->titles = DB::table('forum_title_awards')->where('post_id', $id)->whereNull('revoked_at')->get(['id','title']);
                $item->award = DB::table('forum_manual_awards')->where('post_id', $id)->value('event_id');
            }
        }
        $audit = DB::table('forum_audit_events')->when(! $global, fn ($q) => $q->where(fn ($a) => $a->where('actor_id', $staff->id)->orWhereIn('category', $allowed)))
            ->orderByDesc('id')->simplePaginate(30)->withQueryString();
        $categories = DB::table('forum_categories')->when(! $global, fn ($q) => $q->whereIn('key', $allowed))->orderBy('position')->get();
        $catalog = $global ? [
            'category' => $categories, 'tag' => DB::table('forum_tags')->orderBy('key')->get(),
            'reaction' => DB::table('forum_reaction_types')->orderBy('position')->get(),
            'title' => DB::table('forum_title_types')->orderBy('key')->get(),
            'rules' => DB::table('forum_rules_versions')->latest('id')->limit(1)->get(),
        ] : [];
        $sanctions = DB::table('forum_sanctions')->when(! $global, fn ($q) => $q->whereIn('category', $allowed))
            ->whereNull('revoked_at')->orderByDesc('id')->limit(30)->get();
        $titles = DB::table('forum_title_types')->where('archived', false)->orderBy('key')->get();
        $reactionScopes = $global ? DB::table('forum_category_reactions')->get()->groupBy('reaction') : collect();

        return view('forum.admin', compact('queue','reports','selection','item','audit','categories','catalog','sanctions','titles','global','reactionScopes'));
    }

    public function poll(Request $request, int $id)
    {
        $data = $request->validate([
            'operation' => 'required|uuid', 'expected_revision' => 'required|integer|min:1',
            'decision' => 'required|in:approve,changes', 'reason' => 'required_if:decision,changes|nullable|string|max:500',
        ]);
        if ($data['decision'] === 'approve') {
            abort_unless(config('online.features.forum_write'), 403, __('forum.read_only'));
        }

        return $this->result($request, $this->polls->decision($request->user(), $id, $data));
    }

    public function report(Request $request, int $id)
    {
        $this->moderation->resolve($request->user(), $id, $request->validate([
            'expected_revision' => 'required|integer|min:1', 'decision' => 'required|in:hide,dismiss', 'reason' => 'required|string|min:2|max:500',
        ]));

        return $this->result($request);
    }

    public function topic(Request $request, int $id)
    {
        $this->moderation->topic($request->user(), $id, $request->validate([
            'expected_revision' => 'required|integer|min:1', 'action' => 'required|in:hide,restore,move,lock,unlock,pin,unpin,tags,poll_close',
            'reason' => 'required|string|min:2|max:500', 'category' => 'required_if:action,move|nullable|alpha_dash:ascii|max:32',
            'tags' => 'nullable|array|max:5', 'tags.*' => 'required|alpha_dash:ascii|max:32|distinct',
        ]));

        return $this->result($request);
    }

    public function post(Request $request, int $id)
    {
        $this->moderation->post($request->user(), $id, $request->validate([
            'expected_revision' => 'required|integer|min:1', 'action' => 'required|in:hide,restore', 'reason' => 'required|string|min:2|max:500',
        ]));

        return $this->result($request);
    }

    public function sanction(Request $request)
    {
        $this->moderation->sanction($request->user(), $request->validate([
            'user_id' => 'required|integer|min:1', 'category' => 'nullable|alpha_dash:ascii|max:32|exists:forum_categories,key',
            'kind' => 'required_without:revoke|nullable|in:mute,ban', 'code' => 'required_without:revoke|nullable|in:spam,harassment,privacy,off_topic,other',
            'reason' => 'required|string|min:2|max:500', 'private_note' => 'nullable|string|max:500', 'days' => 'nullable|integer|min:1|max:365',
            'confirm' => 'nullable|boolean', 'revoke' => 'nullable|integer|min:1',
        ]));

        return $this->result($request);
    }

    public function recognition(Request $request, int $id)
    {
        $data = $request->validate([
            'operation' => 'required|uuid', 'action' => 'required|in:award,revoke_award,title,revoke_title',
            'reason' => 'required|string|min:2|max:500', 'points' => 'required_if:action,award|nullable|integer|min:1|max:10',
            'title' => 'required_if:action,title|nullable|alpha_dash:ascii|max:32', 'award_id' => 'required_if:action,revoke_title|nullable|integer|min:1',
            'public_reason' => 'nullable|boolean', 'ends_at' => 'nullable|date|after:now',
        ]);

        return $this->result($request, $this->moderation->recognition($request->user(), $id, $data));
    }

    public function reverse(Request $request, ?int $id = null)
    {
        $id ??= $request->validate(['event_id' => 'required|integer|min:1'])['event_id'];
        $reason = $request->validate(['reason' => 'required|string|min:2|max:500'])['reason'];
        $this->changes->atomic($request->user(), function ($staff) use ($id, $reason): void {
            abort_unless(ForumAccess::staff($staff), 403);
            if ($this->reputation->reverse($id, $staff->id, $reason)) {
                ForumChanges::audit($staff->id, 'reputation_reverse', $id, null, $reason);
            }
        });

        return $this->result($request);
    }

    public function catalog(Request $request, string $type)
    {
        $table = match ($type) {
            'category' => 'forum_categories', 'tag' => 'forum_tags', 'reaction' => 'forum_reaction_types',
            'title' => 'forum_title_types', 'rules' => 'forum_rules_versions',
        };
        $data = $request->validate([
            'key' => $type === 'rules' ? 'prohibited' : 'required|regex:/^[a-z0-9_]{1,32}$/',
            'ru' => 'required|string|max:'.($type === 'rules' ? 10000 : 100),
            'en' => 'required|string|max:'.($type === 'rules' ? 10000 : 100),
            'reason' => 'required|string|min:2|max:500',
        ] + match ($type) {
            'category' => ['position' => 'required|integer|min:0|max:1000','description_ru' => 'required|string|max:500',
                'description_en' => 'required|string|max:500','archived' => 'required|boolean','writable' => 'required|boolean',
                'staff_topics' => 'required|boolean','polls' => 'required|boolean'],
            'tag' => ['archived' => 'required|boolean'],
            'reaction' => ['position' => 'required|integer|min:0|max:1000','active' => 'required|boolean','weight' => 'required|integer|min:0|max:3',
                'icon' => 'required|in:💡,✅,🙌,👍,⭐,🗺,👀,😮,😄,🤔,❔,🔍,👎,📋,🔁,📎,🛠,📖',
                'categories' => 'nullable|array|max:30','categories.*' => 'distinct|exists:forum_categories,key'],
            'title' => ['description_ru' => 'required|string|max:500','description_en' => 'required|string|max:500','archived' => 'required|boolean'],
            default => [],
        });
        $this->changes->atomic($request->user(), function ($staff) use ($type, $table, $data): void {
            abort_unless(ForumAccess::staff($staff), 403);
            DB::statement("LOCK TABLE $table IN SHARE ROW EXCLUSIVE MODE");
            $values = array_diff_key($data, array_flip(['key','reason','categories']));
            if ($type === 'rules') {
                $id = (int) DB::table($table)->max('id') + 1;
                DB::table($table)->insert(['id' => $id] + $values);
                ForumChanges::audit($staff->id, 'rules_publish', $id, null, $data['reason']);
                return;
            }
            $key = $data['key'];
            $previous = DB::table($table)->where('key', $key)->first();
            if ($type === 'reaction') {
                abort_if($data['active'] && ! $previous?->active && DB::table($table)->where('active', true)->count() >= 30, 409);
                $values['version'] = ($previous?->version ?? 0) + 1;
            }
            DB::table($table)->updateOrInsert(compact('key'), $values);
            if ($type === 'reaction') {
                DB::table('forum_category_reactions')->where('reaction', $key)->delete();
                DB::table('forum_category_reactions')->insert(array_map(fn ($category) => ['reaction' => $key,'category' => $category], $data['categories'] ?? []));
            }
            ForumChanges::audit($staff->id, 'catalog_'.$type, 0, $type === 'category' ? $key : null, $data['reason'],
                $previous ? (array) $previous : null, compact('key') + $values);
        });

        return $this->result($request);
    }

    private function result(Request $request, array $data = ['saved' => true])
    {
        return $request->expectsJson() ? response()->json($data)
            : redirect()->route('forum.admin.index', status: 303)->with('notice', __('forum.saved'));
    }
}
