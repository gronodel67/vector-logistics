<?php

namespace App\Forum;

use Illuminate\Validation\ValidationException;
use League\CommonMark\Environment\Environment;
use League\CommonMark\Extension\CommonMark\CommonMarkCoreExtension;
use League\CommonMark\Extension\CommonMark\Node as Common;
use League\CommonMark\Node\Inline\Text;
use League\CommonMark\Parser\MarkdownParser;
use League\CommonMark\Renderer\HtmlRenderer;

final class ForumMarkdown
{
    private readonly Environment $environment;

    public function __construct()
    {
        $this->environment = new Environment([
            'html_input' => 'strip', 'allow_unsafe_links' => false, 'max_nesting_level' => 12,
            'max_delimiters_per_line' => 250,
        ]);
        $this->environment->addExtension(new CommonMarkCoreExtension());
    }

    public function render(string $source, bool $validate = false): array
    {
        if (strlen($source) > 80000 || mb_strlen($source) > 20000 || str_contains($source, "\0")) {
            throw ValidationException::withMessages(['body' => __('forum.body_length')]);
        }
        $document = (new MarkdownParser($this->environment))->parse($source);
        $visual = true;
        $quotes = [];
        foreach (iterator_to_array($document->iterator(), false) as $node) {
            if ($node instanceof Common\Block\BlockQuote) {
                $quotes[] = $node;
            } elseif ($node instanceof Common\Inline\HtmlInline || $node instanceof Common\Block\HtmlBlock) {
                $visual = false;
                $node->detach();
            } elseif ($node instanceof Common\Inline\Image) {
                $visual = false;
                $node->replaceWith(new Text(implode('', array_map(
                    fn ($child) => $child instanceof Text ? $child->getLiteral() : '', iterator_to_array($node->children(), false)
                ))));
            } elseif ($node instanceof Common\Inline\Link) {
                if (! $this->validLink($node->getUrl())) {
                    $visual = false;
                    foreach (iterator_to_array($node->children(), false) as $child) {
                        $node->insertBefore($child);
                    }
                    $node->detach();
                } elseif (str_starts_with(strtolower($node->getUrl()), 'https://')) {
                    $node->data->set('attributes/rel', 'ugc nofollow noopener noreferrer');
                    $node->appendChild(new Text(' ('.__('forum.external').')'));
                }
            } elseif ($node instanceof Common\Block\Heading && ! in_array($node->getLevel(), [2, 3], true)) {
                $visual = false;
                $node->setLevel(3);
            }
        }
        $renderer = new HtmlRenderer($this->environment);
        $html = (string) $renderer->renderDocument($document);
        $plain = $this->plain($html);
        if ($validate && mb_strlen($plain) < 2) {
            throw ValidationException::withMessages(['body' => __('forum.body_length')]);
        }
        foreach ($quotes as $quote) {
            $quote->detach();
        }
        return ['html' => $html, 'plain' => $quotes ? $this->plain((string) $renderer->renderDocument($document)) : $plain, 'visual' => $visual];
    }

    private function plain(string $html): string
    {
        $text = html_entity_decode(strip_tags($html), ENT_QUOTES | ENT_HTML5, 'UTF-8');

        return trim(preg_replace('/\s+/u', ' ', $text));
    }

    private function validLink(string $url): bool
    {
        if (preg_match('~[\x00-\x20\x7f\\\\]|%(?:0[0-9a-f]|1[0-9a-f]|2f|5c|7f)~i', $url)) {
            return false;
        }
        if (str_starts_with($url, '#') || (str_starts_with($url, '/') && ! str_starts_with($url, '//'))) {
            return true;
        }
        $parts = parse_url($url);

        return strtolower($parts['scheme'] ?? '') === 'https' && ! empty($parts['host']) &&
            ! isset($parts['user']) && ! isset($parts['pass']);
    }
}
