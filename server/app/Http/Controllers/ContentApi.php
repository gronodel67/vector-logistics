<?php

namespace App\Http\Controllers;

use App\Content\Catalogue;
use App\Content\Editorial;
use App\Http\PublicJson;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Symfony\Component\HttpFoundation\Response;

final class ContentApi
{
    public function __construct(private Catalogue $catalogue) {}

    private function filters(Request $request): array
    {
        $input = $request->validate([
            'clientBuild' => ['nullable', 'string', 'max:90', 'regex:/^[A-Za-z0-9_.-]+$/D'],
            'ruleset' => ['nullable', 'string', 'max:32', 'regex:/^[A-Za-z0-9_.-]+$/D'],
            'category' => ['nullable', 'string', 'max:48'],
            'q' => ['nullable', 'string', 'min:2', 'max:100'],
            'limit' => ['nullable', 'integer', 'min:1', 'max:50'],
        ]);

        return $input + ['clientBuild' => null, 'ruleset' => null, 'category' => null, 'q' => null, 'limit' => 20];
    }

    public function capabilities(Request $request): Response
    {
        return PublicJson::respond($request, [
            'apiVersion' => 1, 'contentSchema' => 1, 'summaryVersions' => [1],
            'locales' => config('online.locales'), 'rulesets' => config('online.rulesets'),
            'features' => array_replace(config('online.features'), ['leaderboard' => \App\Leaderboard\Leaderboard::enabled()]),
            'limits' => ['pageSize' => 20, 'maxPageSize' => 50, 'uploadBytes' => 131 * 1024 * 1024],
        ]);
    }

    public function manifest(Request $request): Response
    {
        $input = $this->filters($request);
        $locale = app()->getLocale();

        // One database snapshot for both the catalogue stamp and its pointers.
        $data = DB::transaction(function () use ($input, $locale) {
            DB::statement('SET TRANSACTION ISOLATION LEVEL REPEATABLE READ');
            $version = DB::table('content_catalogue')->value('version');
            $articles = $this->catalogue->query('help', $locale, $input['ruleset'], $input['clientBuild'])->orderBy('e.key')->get();
            $media = [];
            $items = $articles->map(function ($row) use (&$media) {
                $document = $this->catalogue->document($row);
                array_push($media, ...\App\Content\MarkdownBlocks::mediaIds($document['blocks']));

                return $this->catalogue->summary($row) + ['sha256' => hash('sha256', Editorial::encode($document))];
            });
            $objects = DB::table('media')->whereIn('id', array_unique($media))->orderBy('id')->get(['id', 'sha256']);
            return ['schema' => 1, 'version' => (int) $version, 'locale' => $locale, 'articles' => $items->all(), 'media' => $objects->all()];
        });

        return PublicJson::respond($request, $data);
    }

    public function article(Request $request, string $key): Response
    {
        return $this->detail($request, 'help', $key);
    }

    public function story(Request $request, string $slug): Response
    {
        return $this->detail($request, 'news', $slug);
    }

    private function detail(Request $request, string $kind, string $key): Response
    {
        $input = $this->filters($request);
        $item = $this->catalogue->get($kind, $key, app()->getLocale(), $input['ruleset'], $input['clientBuild']);
        abort_unless($item, 404);
        $response = PublicJson::respond($request, $item);
        if ($response->getStatusCode() === 200) {
            $response->headers->set('Content-Language', $item['locale']);
        }

        return $response;
    }

    public function search(Request $request): Response
    {
        $input = $this->filters($request);
        $locale = app()->getLocale();
        $query = $this->catalogue->query('help', $locale, $input['ruleset'], $input['clientBuild']);
        $items = $input['q'] ? $this->catalogue->rank($query, $locale, $input['q'])->limit($input['limit'])->get() : collect();

        return PublicJson::respond($request, ['items' => $items->map(fn ($row) => $this->catalogue->summary($row))->all()]);
    }

    public function news(Request $request): Response
    {
        $input = $this->filters($request);
        $query = $this->catalogue->query('news', app()->getLocale(), $input['ruleset'], $input['clientBuild']);
        if ($input['category']) {
            $query->where('p.category', $input['category']);
        }
        if ($input['q']) {
            $configuration = app()->getLocale() === 'ru' ? 'russian' : 'english';
            $query->whereRaw('p.search_vector @@ websearch_to_tsquery(?::regconfig, ?)', [$configuration, $input['q']]);
        }
        // Laravel uses the selected column names as cursor keys.
        $page = $query->orderByDesc('published_at')->orderByDesc('entry_id')->cursorPaginate($input['limit']);

        return PublicJson::respond($request, [
            'items' => $page->getCollection()->map(fn ($row) => $this->catalogue->summary($row))->all(),
            'nextCursor' => $page->nextCursor()?->encode(),
        ]);
    }
}
