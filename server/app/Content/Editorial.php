<?php

namespace App\Content;

use Illuminate\Support\Facades\DB;

final class Editorial
{
    public function __construct(private MarkdownBlocks $markdown) {}

    public function draft(array $input, int $actor): int
    {
        $input['blocks'] = $this->markdown->parse($input['markdown']);
        $source = $input['markdown'];
        unset($input['markdown']);
        $input['synonyms'] ??= [];
        $input['rulesets'] ??= [];
        $input['clientBuilds'] ??= [];
        $input['tags'] ??= [];

        return DB::transaction(function () use ($input, $source, $actor) {
            $identity = ['kind' => $input['kind'], 'key' => $input['key']];
            DB::table('content_entries')->insertOrIgnore($identity);
            $entry = DB::table('content_entries')->where($identity)->first();
            $id = DB::table('content_revisions')->insertGetId([
                'entry_id' => $entry->id, 'locale' => $input['locale'], 'author_id' => $actor,
                'document' => self::encode($input), 'markdown' => $source, 'created_at' => now(),
            ]);
            $rows = array_map(fn ($mediaId) => ['revision_id' => $id, 'media_id' => $mediaId], MarkdownBlocks::mediaIds($input['blocks']));
            if ($rows !== []) {
                DB::table('published_media')->insert($rows);
            }
            $this->audit($actor, 'draft', $id);

            return $id;
        });
    }

    public function act(int $revision, string $action, ?int $actor, ?string $publishAt = null): void
    {
        DB::transaction(function () use ($revision, $action, $actor, $publishAt): void {
            $row = DB::table('content_revisions')->where('id', $revision)->first();
            abort_unless($row, 404);
            // Entry lock serializes changes to its locale pointers, including scheduled activation.
            DB::table('content_entries')->where('id', $row->entry_id)->lockForUpdate()->first();
            $keys = ['entry_id' => $row->entry_id, 'locale' => $row->locale];
            $schedule = DB::table('scheduled_publications')->where($keys);
            if ($action === 'activate') {
                $due = $schedule->where('revision_id', $revision)->where('publish_at', '<=', now())->first();
                if (! $due) {
                    return;
                }
                $actor = $due->actor_id;
            }
            if ($action === 'schedule') {
                DB::table('scheduled_publications')->updateOrInsert($keys, [
                    'revision_id' => $revision, 'actor_id' => $actor, 'publish_at' => $publishAt,
                ]);
            } elseif ($action === 'withdraw') {
                $scheduled = $schedule->where('revision_id', $revision)->delete();
                $published = DB::table('published_locales')->where($keys)->where('revision_id', $revision)->delete();
                if ($published) DB::table('content_catalogue')->increment('version');
                if (! $scheduled && ! $published) return;
            } else {
                $schedule->delete();
                $document = json_decode($row->document, true, flags: JSON_THROW_ON_ERROR);
                $synonyms = implode(' ', $document['synonyms']);
                $configuration = $row->locale === 'ru' ? 'russian' : 'english';
                DB::statement(
                    'INSERT INTO published_locales (entry_id, locale, revision_id, published_at, category, title, synonyms, search_vector)
                    VALUES (?, ?, ?, ?, ?, ?, ?, to_tsvector(?::regconfig, ?))
                    ON CONFLICT (entry_id, locale) DO UPDATE SET revision_id=excluded.revision_id, published_at=excluded.published_at,
                    category=excluded.category, title=excluded.title, synonyms=excluded.synonyms, search_vector=excluded.search_vector',
                    [$row->entry_id, $row->locale, $revision, now(), $document['category'], $document['title'], $synonyms,
                        $configuration, implode(' ', [$document['key'], $document['title'], $document['summary'], $synonyms, MarkdownBlocks::plain($document['blocks'])])],
                );
                DB::table('content_catalogue')->increment('version');
            }
            $this->audit($actor, $action, $revision);
        });
    }

    public function publishDue(): void
    {
        foreach (DB::table('scheduled_publications')->where('publish_at', '<=', now())->pluck('revision_id') as $id) {
            $this->act($id, 'activate', null);
        }
    }

    private function audit(?int $actor, string $action, int $revision): void
    {
        DB::table('audit_events')->insert(['actor_id' => $actor, 'action' => $action, 'target_id' => $revision, 'created_at' => now()]);
    }

    public static function encode(array $data): string
    {
        return json_encode($data, JSON_THROW_ON_ERROR | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
    }
}
