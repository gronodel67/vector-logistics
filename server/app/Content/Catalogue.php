<?php

namespace App\Content;

use Carbon\CarbonImmutable;
use Illuminate\Database\Query\Builder;
use Illuminate\Support\Facades\DB;

final class Catalogue
{
    public function query(string $kind, string $locale, ?string $ruleset, ?string $build): Builder
    {
        return DB::table('published_locales as p')
            ->join('content_entries as e', 'e.id', '=', 'p.entry_id')
            ->join('content_revisions as r', 'r.id', '=', 'p.revision_id')
            ->where('e.kind', $kind)->where('p.locale', $locale)
            ->whereRaw("(jsonb_array_length(r.document->'rulesets') = 0 OR jsonb_exists(r.document->'rulesets', ?))", [$ruleset ?? ''])
            ->whereRaw("(jsonb_array_length(r.document->'clientBuilds') = 0 OR jsonb_exists(r.document->'clientBuilds', ?))", [$build ?? ''])
            ->select('e.key', 'p.entry_id as entry_id', 'p.revision_id', 'p.published_at as published_at', 'p.locale', 'p.category', 'p.title', 'r.document');
    }

    public function rank(Builder $query, string $locale, string $text): Builder
    {
        $configuration = $locale === 'ru' ? 'russian' : 'english';
        $similarity = "word_similarity(lower(?), lower(p.title || ' ' || p.synonyms))";
        $search = 'websearch_to_tsquery(?::regconfig, ?)';
        $exact = 'lower(e.key) = lower(?) OR lower(p.title) = lower(?)';
        $synonym = "EXISTS (SELECT 1 FROM jsonb_array_elements_text(r.document->'synonyms') AS s(term) WHERE lower(s.term) = lower(?))";

        return $query->whereRaw("($exact OR $synonym OR p.search_vector @@ $search OR $similarity >= 0.46)",
            [$text, $text, $text, $configuration, $text, $text])
            ->selectRaw("CASE WHEN $exact THEN 3 WHEN $synonym THEN 2 ELSE 1 END AS tier", [$text, $text, $text])
            ->selectRaw("ts_rank(p.search_vector, $search) + $similarity AS relevance", [$configuration, $text, $text])
            ->orderByDesc('tier')->orderByDesc('relevance')->orderByDesc('p.published_at')->orderByDesc('p.entry_id');
    }

    public function get(string $kind, string $key, string $locale, ?string $ruleset, ?string $build): ?array
    {
        $row = $this->query($kind, $locale, $ruleset, $build)->where('e.key', $key)->first();
        if (! $row && $kind === 'help') {
            $fallback = $locale === 'en' ? 'ru' : 'en';
            $row = $this->query($kind, $fallback, $ruleset, $build)->where('e.key', $key)->first();
        }

        return $row ? $this->document($row) : null;
    }

    public function document(object $row): array
    {
        $document = json_decode($row->document, true, flags: JSON_THROW_ON_ERROR);
        $document['revision'] = (int) $row->revision_id;
        $document['publishedAt'] = CarbonImmutable::parse($row->published_at)->utc()->toIso8601ZuluString();

        return $document;
    }

    public function summary(object $row): array
    {
        $document = $this->document($row);

        return array_intersect_key($document, array_flip(['kind', 'key', 'title', 'summary', 'category', 'locale', 'revision', 'publishedAt', 'tags']));
    }
}
