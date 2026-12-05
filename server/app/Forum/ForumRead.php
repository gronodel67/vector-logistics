<?php

namespace App\Forum;

use Illuminate\Database\Query\Builder;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Cache;
use Illuminate\Support\Facades\DB;

final class ForumRead
{
    public const PAGE = 25;

    public function author(Builder $query, string $owner, string $prefix = 'author'): Builder
    {
        $account = $prefix.'_user';
        $award = $prefix.'_award';
        $title = $prefix.'_title';
        $profile = $prefix.'_profile';

        return $query->leftJoin("users as $account", fn ($join) => $join->on("$account.id", '=', $owner)->whereNull("$account.closed_at"))
            ->leftJoin("forum_profiles as $prefix", "$prefix.user_id", '=', "$account.id")
            ->leftJoin("profiles as $profile", "$profile.user_id", '=', "$account.id")
            ->leftJoin("forum_title_awards as $award", fn ($join) => $join
                ->on("$award.id", '=', "$prefix.selected_title")->whereNull("$award.revoked_at")
                ->whereRaw("($award.ends_at IS NULL OR $award.ends_at > clock_timestamp())"))
            ->leftJoin("forum_title_types as $title", "$title.key", '=', "$award.title")
            ->addSelect("$prefix.handle as {$prefix}_handle", "$prefix.display_name as {$prefix}_name", "$profile.avatar_key as {$prefix}_avatar_key",
                "$title.ru as {$prefix}_title_ru", "$title.en as {$prefix}_title_en");
    }

    public function topic(int $id): object
    {
        $topic = DB::table('forum_public_topics')->find($id);
        abort_unless($topic, 404, __('forum.missing'));

        return $topic;
    }

    public function post(int $id): object
    {
        $post = DB::table('forum_public_posts')->find($id);
        abort_unless($post, 404, __('forum.missing'));

        return $post;
    }

    public function postUrl(object $post): string
    {
        $page = (int) ceil(DB::table('forum_public_posts')->where('topic_id', $post->topic_id)
            ->where('seq', '<=', $post->seq)->count() / self::PAGE);
        $topic = $this->topic($post->topic_id);

        return route('forum.topic', ['locale' => app()->getLocale(), 'id' => $topic->id, 'slug' => $topic->slug] +
            ($page > 1 ? ['page' => $page] : [])).'#post-'.$post->id;
    }

    public function categories()
    {
        $latest = DB::table('forum_topic_activity as a')->join('forum_public_topics as t', 't.id', '=', 'a.topic_id')
            ->selectRaw('DISTINCT ON (t.category) t.category, a.last_id, a.user_id, a.last_at, t.title as last_title,
                count(*) OVER (PARTITION BY t.category) AS topic_count')
            ->orderBy('t.category')->orderByDesc('a.last_at')->orderByDesc('a.topic_id');

        $categories = DB::table('forum_categories as c')->leftJoinSub($latest, 'last', 'last.category', '=', 'c.key')
            ->where('c.archived', false)->select('c.*', 'last.last_id', 'last.last_title', 'last.last_at', 'last.user_id')
            ->selectRaw('coalesce(last.topic_count, 0) as topic_count')->orderBy('c.position')->get();
        $authors = $this->authorsFor($categories->pluck('user_id')->filter()->unique()->all());
        foreach ($categories as $category) {
            $author = $authors->get($category->user_id ?? 0);
            $category->author_handle = $author?->handle;
            $category->author_name = $author?->display_name;
            $category->author_avatar_key = $author?->avatar_key;
        }

        return $categories;
    }

    public function tagsFor(array $topics)
    {
        return DB::table('forum_topic_tags as tt')->join('forum_tags as tag', 'tag.key', '=', 'tt.tag')
            ->whereIn('tt.topic_id', $topics)->select('tag.*', 'tt.topic_id')->orderBy('tag.key')->get()->groupBy('topic_id');
    }

    public function authorsFor(array $users)
    {
        return DB::table('forum_profiles as p')->join('users as u', 'u.id', '=', 'p.user_id')
            ->leftJoin('profiles as player', 'player.user_id', '=', 'p.user_id')
            ->whereIn('p.user_id', $users)->whereNull('u.closed_at')
            ->get(['p.user_id','p.handle','p.display_name','player.avatar_key'])->keyBy('user_id');
    }

    public function filters(Request $request): array
    {
        return $request->validate([
            'q' => 'nullable|string|min:2|max:120', 'section' => 'nullable|alpha_dash:ascii|max:32',
            'tag' => 'nullable|alpha_dash:ascii|max:32', 'language' => 'nullable|in:ru,en',
            'kind' => 'nullable|in:topic,bug,poll', 'solved' => 'nullable|in:yes,no',
            'scope' => 'nullable|in:all,unread,subscriptions', 'state' => 'nullable|in:open,closed',
            'author' => 'nullable|regex:/^[a-z0-9_]{3,24}$/', 'from' => 'nullable|date_format:Y-m-d',
            'to' => 'nullable|date_format:Y-m-d', 'sort' => 'nullable|in:relevance,new',
            'titles' => 'nullable|in:1', 'cursor' => 'nullable|string|max:300', 'page' => 'nullable|integer|min:1|max:10000',
        ]);
    }

    public function topics(array $filters): Builder
    {
        $query = DB::table('forum_public_topics as t')->select('t.*');
        foreach (['section' => 'category', 'language' => 'language', 'kind' => 'kind'] as $key => $column) {
            if (! empty($filters[$key])) {
                $query->where('t.'.$column, $filters[$key]);
            }
        }
        if (! empty($filters['tag'])) {
            $query->whereExists(fn ($q) => $q->from('forum_topic_tags')->whereColumn('topic_id', 't.id')->where('tag', $filters['tag']));
        }
        if (! empty($filters['solved'])) {
            $query->whereNull('t.solution_id', 'and', $filters['solved'] === 'yes');
        }
        if (! empty($filters['from'])) {
            $query->whereRaw("t.published_at >= ?::date AT TIME ZONE 'UTC'", [$filters['from']]);
        }
        if (! empty($filters['to'])) {
            $query->whereRaw("t.published_at < (?::date + 1) AT TIME ZONE 'UTC'", [$filters['to']]);
        }
        if (! empty($filters['author'])) {
            $query->whereExists(fn ($q) => $q->from('forum_profiles as a')->join('users as u', 'u.id', '=', 'a.user_id')
                ->whereColumn('a.user_id', 't.user_id')->whereNull('u.closed_at')->where('a.handle', $filters['author']));
        }
        return $query;
    }

    public function listing(array $filters, ?int $user, bool $tracker = false): Builder
    {
        $query = $this->topics($filters)->join('forum_topic_activity as activity', 'activity.topic_id', '=', 't.id')->addSelect(
            'activity.last_id', 'activity.last_at', 'activity.last_seq', 'activity.replies',
            'activity.topic_id as topic_cursor', 'activity.user_id as last_user_id'
        );
        if ($user) {
            $query->leftJoin('forum_read_state as rd', fn ($join) => $join->on('rd.topic_id', '=', 't.id')->where('rd.user_id', $user));
            $unread = DB::table('forum_posts')->select('id')->whereColumn('topic_id', 't.id')
                ->whereRaw('seq > coalesce(rd.last_read_seq, 0)')->whereNull('hidden_at')->whereNotNull('published_at')
                ->orderBy('seq')->limit(1);
            $query->leftJoinLateral($unread, 'unread')->addSelect('unread.id as unread_id');
            if (($filters['scope'] ?? '') === 'unread') {
                $query->whereNotNull('unread.id');
            } elseif (($filters['scope'] ?? '') === 'subscriptions') {
                $query->whereExists(fn ($q) => $q->from('forum_subscriptions')->whereColumn('topic_id', 't.id')->where('user_id', $user));
            }
        }
        if (isset($filters['state'])) {
            $query->join('forum_polls as poll', 'poll.topic_id', '=', 't.id')->whereRaw($filters['state'] === 'open'
                ? "poll.state = 'open' AND poll.closes_at > clock_timestamp()"
                : "(poll.state = 'closed' OR poll.closes_at <= clock_timestamp())");
        }
        if (! $tracker) {
            $query->orderByRaw('t.pinned_at DESC NULLS LAST');
        }

        return $query->orderByDesc('last_at')->orderByDesc('topic_cursor');
    }

    public function popular()
    {
        $candidates = Cache::remember('forum.popular.candidates', 30, fn () => $this->popularTopics()
            ->limit(20)->pluck('t.id')->all());

        return $this->popularTopics($candidates)->limit(5)->get()->all();
    }

    private function popularTopics(?array $candidates = null): Builder
    {
        $authors = DB::table('forum_posts')->where('seq', '>', 1)->whereNull('hidden_at')
            ->whereRaw("published_at >= now() - interval '7 days'")
            ->selectRaw('topic_id, user_id, count(*) as replies, max(published_at) as latest')
            ->groupBy('topic_id', 'user_id');
        if ($candidates !== null) {
            $authors->whereIntegerInRaw('topic_id', $candidates);
        }
        $totals = DB::query()->fromSub($authors, 'authors')
            ->selectRaw('topic_id, sum(replies) as replies, sum(least(replies, 3)) as score, max(latest) as latest')
            ->groupBy('topic_id')->havingRaw('count(*) >= 2');

        return DB::query()->fromSub($totals, 'totals')->join('forum_public_topics as t', 't.id', '=', 'totals.topic_id')
            ->select('t.id', 't.slug', 't.title', 'totals.replies')
            ->orderByDesc('totals.score')->orderByDesc('totals.latest')->orderByDesc('t.id');
    }

    public function cloud()
    {
        $tags = DB::table('forum_tags as tag')->join('forum_topic_tags as tt', 'tt.tag', '=', 'tag.key')
            ->join('forum_public_topics as t', 't.id', '=', 'tt.topic_id')->where('tag.archived', false)
            ->join('forum_topic_activity as a','a.topic_id','=','t.id')->whereRaw("a.last_at >= now() - interval '30 days'")
            ->select('tag.key', 'tag.ru', 'tag.en')->selectRaw('count(*) as topics')
            ->groupBy('tag.key')->orderByDesc('topics')->orderBy('tag.key')->limit(20)->get();
        $min = log1p((int) $tags->min('topics'));
        $max = log1p((int) $tags->max('topics'));
        foreach ($tags as $tag) {
            $tag->level = $max === $min ? 1 : (int) round(4 * (log1p((int) $tag->topics) - $min) / ($max - $min));
        }
        return $tags;
    }

    public function search(array $filters): Builder
    {
        $query = $this->topics($filters);
        $term = $filters['q'] ?? '';
        if ($term === '') {
            return $query->whereRaw('false')->addSelect(DB::raw('NULL as match_id, NULL as snippet'));
        }
        $like = '%'.strtr(mb_strtolower($term), ['\\' => '\\\\', '%' => '\\%', '_' => '\\_']).'%';
        $title = "to_tsvector('russian',title) @@ plainto_tsquery('russian',?) OR to_tsvector('english',title) @@ plainto_tsquery('english',?)";
        $hits = DB::table('forum_topics')->whereNotNull('published_at')->whereNull('hidden_at')
            ->whereRaw("(lower(title) LIKE ? OR $title)", [$like, $term, $term])
            ->selectRaw("id AS topic_id, null::bigint AS post_id, CASE WHEN lower(title) LIKE ? THEN 8 ELSE 6 END AS score", [$like]);
        if (empty($filters['titles'])) {
            $hits->unionAll(DB::table('forum_posts')->whereNull('hidden_at')->whereNotNull('published_at')->whereRaw(
                "(to_tsvector('russian',plain) @@ plainto_tsquery('russian',?) OR to_tsvector('english',plain) @@ plainto_tsquery('english',?))", [$term, $term]
            )->selectRaw('topic_id, id AS post_id, CASE WHEN seq = 1 THEN 3 ELSE 2 END AS score'));
            $hits->unionAll(DB::table('forum_topic_tags as tt')->join('forum_tags as ft', 'ft.key', '=', 'tt.tag')
                ->whereRaw('(lower(ft.key) LIKE ? OR lower(ft.ru) LIKE ? OR lower(ft.en) LIKE ?)', [$like, $like, $like])
                ->selectRaw('tt.topic_id, null::bigint as post_id, 1 as score'));
        }
        $matches = DB::query()->fromSub($hits, 'hits')->groupBy('topic_id')->selectRaw(
            'topic_id, min(post_id) as match_id, coalesce(max(score) filter (where score > 3),0)
                + coalesce(max(score) filter (where score between 2 and 3),0) + coalesce(max(score) filter (where score = 1),0) as rank'
        );
        $query->joinSub($matches, 'matches', 'matches.topic_id', '=', 't.id')
            ->leftJoin('forum_posts as matched','matched.id','=','matches.match_id')->addSelect('matches.match_id','matches.rank')
            ->selectRaw("ts_headline(CASE WHEN t.language = 'ru' THEN 'russian'::regconfig ELSE 'english'::regconfig END, matched.plain,
                plainto_tsquery(CASE WHEN t.language = 'ru' THEN 'russian'::regconfig ELSE 'english'::regconfig END, ?),
                'StartSel=, StopSel=, MaxWords=24, MinWords=8, MaxFragments=1') as snippet", [$term]);
        if (($filters['sort'] ?? 'relevance') !== 'new') {
            $query->orderByDesc('rank');
        }
        return $query->orderByDesc('t.published_at')->orderByDesc('t.id');
    }
}
