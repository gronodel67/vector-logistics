<?php

namespace App\Http\Controllers;

use App\Content\Catalogue;
use App\Http\Middleware\BrowserAccount;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;

final class ContentWeb
{
    public function index(Request $request, Catalogue $catalogue, string $locale, string $kind)
    {
        abort_unless(config('online.features.'.$kind), 404);
        app()->setLocale($locale);
        $input = $request->validate([
            'q' => ['nullable', 'string', 'min:2', 'max:100'],
            'category' => ['nullable', 'regex:/^[a-z0-9-]{1,48}$/D'],
            'ruleset' => ['nullable', \Illuminate\Validation\Rule::in(config('online.rulesets'))],
            'build' => ['nullable', 'regex:/^[A-Za-z0-9._-]{1,90}$/D'],
        ]);
        $text = $input['q'] ?? '';
        $book = $kind === 'help' ? $this->book($request, $catalogue, $locale, $input) : null;
        if ($book && $text === '' && ! isset($input['category'])) {
            return view('content.book-index', compact('locale', 'text', 'book'));
        }
        $query = $catalogue->query($kind, $locale, $input['ruleset'] ?? 'm4.1', $input['build'] ?? null);
        $categories = (clone $query)->reorder()->select('p.category')->distinct()->orderBy('p.category')->pluck('category');
        if (isset($input['category'])) $query->where('p.category', $input['category']);
        if ($text !== '') {
            $catalogue->rank($query, $locale, $text);
        } else {
            $query->orderByDesc('p.published_at')->orderByDesc('p.entry_id');
        }
        $items = $query->paginate(20)->withQueryString()->through(function ($row) use ($catalogue) {
            $document = $catalogue->document($row);
            return $catalogue->summary($row) + ['cover' => collect($document['blocks'])->firstWhere('type', 'image')];
        });

        $view = $kind === 'help' ? 'content.book-index' : 'content.index';

        return view($view, compact('kind', 'locale', 'items', 'text', 'categories', 'book'));
    }

    public function detail(Request $request, Catalogue $catalogue, string $locale, string $kind, string $key)
    {
        abort_unless(config('online.features.'.$kind), 404);
        app()->setLocale($locale);
        $input = $request->validate([
            'ruleset' => ['nullable', \Illuminate\Validation\Rule::in(config('online.rulesets'))],
            'build' => ['nullable', 'regex:/^[A-Za-z0-9._-]{1,90}$/D'],
        ]);
        $rules = $input['ruleset'] ?? 'm4.1';
        $build = $input['build'] ?? null;
        $document = $catalogue->get($kind, $key, $locale, $rules, $build);
        if (! $document) {
            $fallback = $locale === 'ru' ? 'en' : 'ru';
            $alternative = $catalogue->query($kind, $fallback, $rules, $build)->where('e.key', $key)->first();
            if ($alternative) return response()->view('content.translation', compact('fallback', 'kind', 'key', 'input'), 404);
        }
        abort_unless($document, 404);
        $book = $kind === 'help' ? $this->book($request, $catalogue, $locale, $input, $key) : null;
        $related = $book ? collect() : $catalogue->query($kind, $document['locale'], $rules, $build)->where('p.category', $document['category'])
            ->where('e.key', '!=', $key)->orderBy('p.title')->limit(4)->get()->map($catalogue->summary(...));

        return view('content.document', compact('document', 'related', 'book') + ['preview' => false]);
    }

    private function book(Request $request, Catalogue $catalogue, string $locale, array $input, ?string $key = null): array
    {
        $query = fn (string $language) => $catalogue->query('help', $language, $input['ruleset'] ?? 'm4.1', $input['build'] ?? null)
            ->select('e.key', 'p.title', 'p.category', 'p.locale')->get();
        $order = array_flip(['first-contract', 'controls', 'contracts', 'buildings', 'industry', 'transport', 'economy', 'settlement', 'events', 'online', 'services']);
        $chapters = $query($locale)->concat($query($locale === 'ru' ? 'en' : 'ru'))->unique('key')->sortBy([
            static fn ($a, $b) => ($order[$a->category] ?? count($order)) <=> ($order[$b->category] ?? count($order)),
            ['category', 'asc'],
            static fn ($a, $b) => (int) ($b->key === 'first-contract') <=> (int) ($a->key === 'first-contract'),
            ['key', 'asc'],
        ])->values();
        $position = $chapters->search(fn ($chapter) => $chapter->key === $key);
        $assistant = config('online.features.assistant') && config('online.features.accounts');

        return [
            'groups' => $chapters->groupBy('category'),
            'filters' => array_intersect_key($input, array_flip(['ruleset', 'build'])),
            'key' => $key,
            'previous' => $position !== false ? $chapters->get($position - 1) : null,
            'next' => $position !== false ? $chapters->get($position + 1) : $chapters->first(),
            'assistant' => $assistant,
            'player' => $assistant ? BrowserAccount::identity($request) : null,
        ];
    }

    public function media(string $id, bool $preview = false)
    {
        $query = DB::table('media as m')->where('m.id', $id);
        if (! $preview) {
            $query->whereExists(function ($related) {
                $related->selectRaw('1')->from('published_media as pm')
                    ->join('published_locales as p', 'p.revision_id', '=', 'pm.revision_id')
                    ->join('content_entries as e', 'e.id', '=', 'p.entry_id')
                    ->whereColumn('pm.media_id', 'm.id')
                    ->whereIn('e.kind', array_keys(array_filter(config('online.features'))));
            });
        }
        $row = $query->first();
        abort_unless($row, 404);
        $file = config('online.private_root').'/media/'.$row->path;
        abort_unless(is_file($file), 404);

        return response()->file($file, ['Content-Type' => 'image/png', 'Cache-Control' => $preview ? 'no-store' : 'public, max-age=0, must-revalidate',
            'ETag' => '"'.$row->sha256.'"', 'X-Content-Type-Options' => 'nosniff']);
    }
}
