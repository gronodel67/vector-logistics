<?php

namespace App\Assistant;

use App\Content\Catalogue;
use App\Content\MarkdownBlocks;

final class Sources
{
    public function __construct(private Catalogue $catalogue) {}

    public function find(string $question, string $locale, string $ruleset, ?string $build, ?string $openKey): array
    {
        $base = $this->catalogue->query('help', $locale, $ruleset, $build);
        $terms = preg_replace('/^(?:where can i (?:see|find)|how (?:do i|can i)|what is|где (?:увидеть|найти)|как (?:мне|можно))\s+/iu', '', trim($question));
        $ranked = $this->catalogue->rank(clone $base, $locale, $terms)->limit(6)->get();
        if ($ranked->isEmpty()) {
            $words = preg_split('/[^\p{L}\p{N}-]+/u', mb_strtolower($question), -1, PREG_SPLIT_NO_EMPTY);
            $stop = ['why', 'how', 'the', 'what', 'can', 'does', 'which', 'should', 'про', 'как', 'при', 'почему', 'что', 'если', 'где'];
            $terms = array_slice(array_values(array_unique(array_filter($words,
                fn (string $word) => mb_strlen($word) >= 3 && ! in_array($word, $stop, true)))), 0, 5);
            foreach ($terms as $term) {
                foreach ($this->catalogue->rank(clone $base, $locale, $term)->limit(3)->get() as $item) {
                    if ($ranked->every(fn ($existing) => $existing->revision_id !== $item->revision_id)) $ranked->push($item);
                }
            }
        }
        if ($openKey && $ranked->isNotEmpty()) {
            $open = (clone $base)->where('e.key', $openKey)->first();
            if ($open && $ranked->every(fn ($row) => $row->key !== $openKey)) $ranked->prepend($open);
        }

        $sources = [];
        foreach ($ranked->take(6) as $row) {
            $doc = $this->catalogue->document($row);
            $anchor = null;
            foreach ($doc['blocks'] as $block) {
                if ($block['type'] === 'heading') {
                    $anchor = $block['anchor'];
                    break;
                }
            }
            $sources[] = [
                'id' => 's'.(count($sources) + 1), 'key' => $doc['key'], 'anchor' => $anchor,
                'revision' => $doc['revision'], 'title' => $doc['title'],
                'text' => mb_substr($doc['summary']."\n".MarkdownBlocks::plain($doc['blocks']), 0, 1800),
            ];
        }

        return $sources;
    }

    public function links(array $sources): array
    {
        return array_map(fn ($source) => array_intersect_key($source, array_flip(['key', 'anchor', 'revision', 'title'])), $sources);
    }
}
