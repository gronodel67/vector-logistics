<?php

namespace App\Content;

use RuntimeException;

final class HelpEdition
{
    public const BUNDLED_VERSION = 2;

    public function samples(): array
    {
        return array_merge($this->read('first-edition.json'), $this->read('reference-edition.json'));
    }

    public function articles(array $samples): array
    {
        $articles = [];
        foreach (glob(database_path('content/handbook/*/*.md')) as $file) {
            $category = basename(dirname($file));
            [$key, $locale] = explode('.', basename($file, '.md'));
            $source = str_replace("\r\n", "\n", file_get_contents($file));
            if (! preg_match('/\A# ([^\n]+)\n<!-- synonyms: ([^\n]+) -->\n([^\n]+)\n\n(.+)\z/su', $source, $parts)) {
                throw new RuntimeException("Invalid handbook header: {$key}.{$locale}");
            }
            $articles[$key][$locale] = [
                'kind' => 'help', 'key' => $key, 'locale' => $locale, 'title' => $parts[1],
                'summary' => $parts[3], 'category' => $category, 'synonyms' => explode(', ', $parts[2]),
                'tags' => [$category], 'rulesets' => [], 'clientBuilds' => [], 'markdown' => rtrim($parts[4]),
            ];
        }

        $related = $this->read('handbook/related.json');
        foreach ($samples as $item) {
            if ($item['kind'] !== 'help') {
                continue;
            }
            $key = $item['key'];
            $locale = $item['locale'];
            $links = array_map(fn (string $target) => "[{$articles[$target][$locale]['title']}](help:{$target})", $related[$key] ?? []);
            if ($links !== []) {
                $heading = $locale === 'ru' ? 'Подробные главы' : 'Further reading';
                $item['markdown'] = rtrim($item['markdown'])."\n\n## {$heading} {#further-reading}\n\n".implode(' · ', $links);
            }
            $articles[$key][$locale] = $item;
        }
        ksort($articles);

        $result = [];
        foreach ($articles as $key => $translations) {
            if (! isset($translations['ru'], $translations['en']) || count($translations) !== 2 ||
                $translations['ru']['category'] !== $translations['en']['category']) {
                throw new RuntimeException("Handbook chapter needs matching RU and EN versions: {$key}");
            }
            array_push($result, $translations['ru'], $translations['en']);
        }

        return $result;
    }

    public function document(array $item, MarkdownBlocks $markdown): array
    {
        $item['blocks'] = $markdown->parse($item['markdown']);
        unset($item['markdown']);

        return $item + ['synonyms' => [], 'tags' => [], 'rulesets' => [], 'clientBuilds' => []];
    }

    public function media(): array
    {
        return $this->read('media-origin.json');
    }

    private function read(string $path): array
    {
        return json_decode(file_get_contents(database_path('content/'.$path)), true, flags: JSON_THROW_ON_ERROR);
    }
}
