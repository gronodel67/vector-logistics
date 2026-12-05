<?php

namespace App\Console\Commands;

use App\Content\Editorial;
use App\Content\HelpEdition;
use App\Content\MarkdownBlocks;
use App\Models\User;
use Illuminate\Console\Command;
use Illuminate\Support\Facades\DB;

final class ContentSamples extends Command
{
    protected $signature = 'online:content-samples
        {--draft-for= : Адрес редактора или администратора, от имени которого создаются черновики}
        {--export-help= : Каталог экспорта встроенной справки}
        {--publish-help-as= : Адрес администратора для публикации утверждённого издания}
        {--base-version= : Версия проверенного опубликованного каталога перед заменой его глав}
        {--check : Проверить ожидаемые изменения без публикации}';

    protected $description = 'Экспортирует, проверяет и публикует издание энциклопедии или создаёт черновики';

    public function handle(Editorial $editorial, MarkdownBlocks $markdown, HelpEdition $edition): int
    {
        $email = $this->option('draft-for');
        $publisher = $this->option('publish-help-as');
        $baseVersion = $this->option('base-version');
        $check = $this->option('check');
        $directory = $this->option('export-help');
        if (count(array_filter([$email, $publisher, $directory])) !== 1 ||
            (($check || $baseVersion !== null) && ! $publisher) ||
            ($baseVersion !== null && ! preg_match('/^[1-9][0-9]{0,17}$/D', $baseVersion))) {
            $this->error('Укажите один режим. --check и числовой --base-version применяются с --publish-help-as.');
            return self::FAILURE;
        }
        $samples = $edition->samples();
        $articles = $edition->articles($samples);
        if ($directory) {
            if (! is_dir($directory) && ! mkdir($directory, 0755, true)) {
                return self::FAILURE;
            }
            foreach (config('online.locales') as $locale) {
                $localized = array_filter($articles, fn ($item) => $item['locale'] === $locale);
                $documents = array_values(array_map(fn ($item) => $edition->document($item, $markdown), $localized));
                $export = ['schema' => 1, 'version' => HelpEdition::BUNDLED_VERSION, 'locale' => $locale, 'articles' => $documents];
                if (file_put_contents($directory.'/'.$locale.'.json', Editorial::encode($export)."\n") === false) {
                    return self::FAILURE;
                }
            }
            foreach ($edition->media() as $id => $entry) {
                if (! copy(database_path("content/media/{$id}.png"), "{$directory}/{$id}.png")) {
                    return self::FAILURE;
                }
            }

            return self::SUCCESS;
        }

        if ($publisher) {
            $actor = User::whereEmail(mb_strtolower($publisher))->where('role', 'admin')->whereNull('closed_at')->first();
            if (! $actor) {
                $this->error('Администратор не найден.');

                return self::FAILURE;
            }
            $count = $this->publish($articles, $samples, $actor->id, $edition, $editorial, $markdown, $check,
                $baseVersion === null ? null : (int) $baseVersion);
            $this->info(($check ? 'Будут опубликованы ревизии: ' : 'Опубликованы ревизии: ').$count);

            return self::SUCCESS;
        }
        if ($email) {
            $actor = User::whereEmail(mb_strtolower($email))->whereIn('role', ['editor', 'admin'])->whereNull('closed_at')->first();
            if (! $actor) {
                $this->error('Редактор не найден.');
                return self::FAILURE;
            }
            $items = array_merge($articles, array_values(array_filter($samples, fn ($item) => $item['kind'] === 'news')));
            $this->installMedia($actor->id, $edition);
            DB::transaction(function () use ($items, $actor, $editorial): void {
                foreach ($items as $item) {
                    $id = $editorial->draft($item, $actor->id);
                    $this->line("{$item['locale']}/{$item['kind']}/{$item['key']} → {$id}");
                }
            });
        }

        return self::SUCCESS;
    }

    private function publish(array $articles, array $samples, int $actor, HelpEdition $edition,
        Editorial $editorial, MarkdownBlocks $markdown, bool $check, ?int $baseVersion): int
    {
        $baseline = [];
        foreach ($samples as $item) {
            if ($item['kind'] === 'help') {
                $baseline[$item['key']][$item['locale']] = $edition->document($item, $markdown);
            }
        }

        return DB::transaction(function () use ($articles, $baseline, $actor, $edition, $editorial, $markdown, $check, $baseVersion): int {
            $pending = [];
            foreach ($articles as $item) {
                $key = $item['key'];
                $locale = $item['locale'];
                $entries = DB::table('content_entries')->where(['kind' => 'help', 'key' => $key]);
                if (! $check) {
                    DB::table('content_entries')->insertOrIgnore(['kind' => 'help', 'key' => $key]);
                    $entries->lockForUpdate();
                }
                $entry = $entries->first();
                $current = $entry ? DB::table('published_locales as p')->join('content_revisions as r', 'r.id', '=', 'p.revision_id')
                    ->where(['p.entry_id' => $entry->id, 'p.locale' => $locale])->value('r.document') : null;
                $prior = $current === null ? null : json_decode($current, true, flags: JSON_THROW_ON_ERROR);
                $document = $edition->document($item, $markdown);
                if ($prior == $document) {
                    continue;
                }
                if (($baseVersion === null && $prior !== null && $prior != ($baseline[$key][$locale] ?? null)) ||
                    ($prior === null && $entry && DB::table('content_revisions')->where(['entry_id' => $entry->id, 'locale' => $locale])->exists()) ||
                    ($entry && DB::table('scheduled_publications')->where(['entry_id' => $entry->id, 'locale' => $locale])->exists())) {
                    throw new \RuntimeException("Сначала согласуйте существующую редакцию или публикацию: {$locale}/help/{$key}");
                }
                $pending[] = $item;
            }
            if ($baseVersion !== null) {
                $catalogue = DB::table('content_catalogue');
                if (! $check) {
                    $catalogue->lockForUpdate();
                }
                if ((int) $catalogue->value('version') !== $baseVersion) {
                    throw new \RuntimeException('Версия опубликованного каталога изменилась.');
                }
            }
            if (! $check && $pending !== []) {
                $this->installMedia($actor, $edition);
                foreach ($pending as $item) {
                    $editorial->act($editorial->draft($item, $actor), 'publish', $actor);
                }
            }

            return count($pending);
        }, attempts: 3);
    }

    private function installMedia(int $author, HelpEdition $edition): void
    {
        $origin = $edition->media();
        $target = config('online.private_root').'/media';
        if (! is_dir($target) && ! mkdir($target, 0700, true) && ! is_dir($target)) {
            throw new \RuntimeException('Приватное хранилище медиа недоступно.');
        }
        foreach ($origin as $id => $entry) {
            $name = $id.'.png';
            $source = database_path('content/media/'.$name);
            $digest = hash_file('sha256', $source);
            if (! is_file($target.'/'.$name)) {
                if (! copy($source, $target.'/'.$name)) throw new \RuntimeException('Не удалось установить иллюстрацию.');
                chmod($target.'/'.$name, 0600);
            }
            if (! hash_equals($digest, hash_file('sha256', $target.'/'.$name))) {
                throw new \RuntimeException('Контрольная сумма иллюстрации отличается.');
            }
            DB::table('media')->insertOrIgnore(['id' => $id, 'path' => $name, 'sha256' => $digest,
                'origin' => $entry['author'].' / '.$entry['source'], 'author_id' => $author, 'created_at' => now()]);
        }
    }
}
