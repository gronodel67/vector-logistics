<?php

namespace App\Content;

use Illuminate\Support\Facades\DB;
use Illuminate\Validation\ValidationException;
use League\CommonMark\Environment\Environment;
use League\CommonMark\Extension\CommonMark\CommonMarkCoreExtension;
use League\CommonMark\Extension\CommonMark\Node as Common;
use League\CommonMark\Extension\Table as Table;
use League\CommonMark\Node\Block\Paragraph;
use League\CommonMark\Node\Inline\Newline;
use League\CommonMark\Node\Inline\Text;
use League\CommonMark\Node\Node;
use League\CommonMark\Parser\MarkdownParser;

final class MarkdownBlocks
{
    private array $anchors = [];

    public function parse(string $markdown): array
    {
        $environment = new Environment(['html_input' => 'strip', 'allow_unsafe_links' => false, 'max_nesting_level' => 12]);
        $environment->addExtension(new CommonMarkCoreExtension());
        $environment->addExtension(new Table\TableExtension());
        $this->anchors = [];

        return $this->children((new MarkdownParser($environment))->parse($markdown));
    }

    public static function plain(array $nodes): string
    {
        return implode(' ', array_map(
            fn (array $node) => $node['text'] ?? self::plain($node['children'] ?? []),
            $nodes,
        ));
    }

    public static function mediaIds(array $nodes): array
    {
        $ids = [];
        foreach ($nodes as $node) {
            if ($node['type'] === 'image') {
                $ids[] = $node['mediaId'];
            }
            array_push($ids, ...self::mediaIds($node['children'] ?? []));
        }

        return array_values(array_unique($ids));
    }

    public static function containsUnsupportedLink(array $nodes): bool
    {
        foreach ($nodes as $node) {
            if ($node['type'] === 'span' || self::containsUnsupportedLink($node['children'] ?? [])) {
                return true;
            }
        }

        return false;
    }

    private function children(Node $node): array
    {
        $result = [];
        foreach ($node->children() as $child) {
            $block = $this->convert($child);
            if ($block !== null) {
                $result[] = $block;
            }
        }

        return $result;
    }

    private function convert(Node $node): ?array
    {
        if ($node instanceof Text || $node instanceof Common\Inline\Code || $node instanceof Newline) {
            return ['type' => $node instanceof Common\Inline\Code ? 'code' : 'text',
                'text' => $node instanceof Newline ? "\n" : $node->getLiteral()];
        }
        if ($node instanceof Common\Inline\Image) {
            $url = $node->getUrl();
            $alt = trim(self::plain($this->children($node)));
            if (! preg_match('/^media:([0-9a-f-]{36})$/D', $url, $match) ||
                ! \Illuminate\Support\Str::isUuid($match[1]) || $alt === '' ||
                (! is_file(database_path('content/media/'.$match[1].'.png')) && ! DB::table('media')->where('id', $match[1])->exists())) {
                throw ValidationException::withMessages(['markdown' => 'Use a registered image and provide alternative text.']);
            }

            return ['type' => 'image', 'mediaId' => $match[1], 'alt' => $alt, 'text' => $alt];
        }
        if ($node instanceof Common\Inline\Link) {
            $url = $node->getUrl();
            $children = $this->children($node);
            if (preg_match('/^(help|news):([a-z0-9-]{1,100})(?:#([a-z0-9-]{1,80}))?$/D', $url, $match)) {
                return ['type' => 'link', 'kind' => $match[1], 'key' => $match[2],
                    'anchor' => $match[3] ?? null, 'children' => $children];
            }
            $parts = parse_url($url);
            if (is_array($parts) && ($parts['scheme'] ?? null) === 'https' && isset($parts['host']) &&
                ! isset($parts['user'], $parts['pass']) && ! isset($parts['user']) &&
                preg_match('/^[a-z0-9.-]+$/Di', $parts['host']) && ! preg_match('/[\x00-\x20\\\\]/', $url)) {
                return ['type' => 'link', 'url' => $url, 'host' => $parts['host'], 'children' => $children];
            }

            return ['type' => 'span', 'children' => $children];
        }

        $type = match (true) {
            $node instanceof Paragraph => 'paragraph',
            $node instanceof Common\Block\Heading => 'heading',
            $node instanceof Common\Block\ListBlock => $node->getListData()->type === 'ordered' ? 'orderedList' : 'list',
            $node instanceof Common\Block\ListItem => 'item',
            $node instanceof Common\Block\BlockQuote => 'quote',
            $node instanceof Common\Inline\Strong => 'strong',
            $node instanceof Common\Inline\Emphasis => 'emphasis',
            $node instanceof Table\Table => 'table',
            $node instanceof Table\TableSection => 'tableSection',
            $node instanceof Table\TableRow => 'tableRow',
            $node instanceof Table\TableCell => 'tableCell',
            default => null,
        };
        if ($type === null) {
            return null;
        }
        $block = ['type' => $type, 'children' => $this->children($node)];
        if ($type === 'paragraph' && count($block['children']) === 1 && $block['children'][0]['type'] === 'image') {
            return $block['children'][0];
        }
        if ($type === 'heading') {
            $block['level'] = $node->getLevel();
            $last = array_key_last($block['children']);
            $text = $last === null ? '' : ($block['children'][$last]['text'] ?? '');
            if (preg_match('/\s*\{#([a-z0-9-]{1,80})\}$/D', $text, $match)) {
                $anchor = $match[1];
                $block['children'][$last]['text'] = substr($text, 0, -strlen($match[0]));
            } else {
                $anchor = 'section-'.substr(hash('sha256', self::plain($block['children'])), 0, 12);
            }
            if (isset($this->anchors[$anchor])) {
                throw ValidationException::withMessages(['markdown' => 'Each article anchor must be unique.']);
            }
            $this->anchors[$anchor] = true;
            $block['anchor'] = $anchor;
        }
        if ($type === 'tableCell') {
            $block['header'] = $node->getType() === 'header';
        }

        return $block;
    }
}
