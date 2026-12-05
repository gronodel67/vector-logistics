<?php

namespace Tests\Feature;

use App\Content\Editorial;
use App\Content\HelpEdition;
use App\Models\User;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\File;
use RuntimeException;
use Tests\TestCase;

final class HelpEditionTest extends TestCase
{
    public function test_bundled_and_published_chapters_share_blocks_and_media(): void
    {
        $admin = $this->admin();
        $options = ['--publish-help-as' => $admin->email];
        $root = storage_path('framework/testing/handbook-'.bin2hex(random_bytes(6)));
        config(['online.private_root' => $root.'/private']);
        try {
            $this->assertSame(0, Artisan::call('online:content-samples', ['--export-help' => $root.'/bundle']));
            $this->assertSame(0, Artisan::call('online:content-samples', $options + ['--check' => true]));
            $this->assertDatabaseCount('published_locales', 0);
            $this->assertSame(0, Artisan::call('online:content-samples', $options));
            $version = DB::table('content_catalogue')->value('version');
            $this->assertSame(0, Artisan::call('online:content-samples', $options));
            $this->assertSame($version, DB::table('content_catalogue')->value('version'));

            foreach (['ru', 'en'] as $locale) {
                $bundle = json_decode(file_get_contents($root.'/bundle/'.$locale.'.json'), true, flags: JSON_THROW_ON_ERROR);
                $this->withHeader('Accept-Language', $locale);
                $manifest = $this->getJson('/api/v1/help/manifest?ruleset=m4.1')->assertOk()
                    ->assertJsonCount(count($bundle['articles']), 'articles')->json();
                $this->assertGreaterThan(43, count($manifest['articles']));
                $byKey = array_column($manifest['articles'], null, 'key');
                foreach ($bundle['articles'] as $chapter) {
                    $key = $chapter['key'];
                    $response = $this->getJson('/api/v1/help/articles/'.$key.'?ruleset=m4.1')->assertOk();
                    $document = $response->json();
                    unset($document['revision'], $document['publishedAt']);
                    $this->assertEquals($chapter, $document);
                    $this->assertSame($byKey[$key]['sha256'], hash('sha256', $response->getContent()));
                }
                foreach ($manifest['media'] as $media) {
                    $file = $root.'/bundle/'.$media['id'].'.png';
                    $this->assertSame($media['sha256'], hash_file('sha256', $file));
                }
                $this->get("/$locale/help/station-yard")->assertOk()->assertSee('id="transfer"', false)
                    ->assertSee('/media/', false);
            }
            $this->assertDatabaseCount('published_locales', count($bundle['articles']) * 2);
        } finally {
            File::deleteDirectory($root);
        }
    }

    public function test_publication_refuses_to_replace_a_manual_revision(): void
    {
        $admin = $this->admin();
        $edition = app(HelpEdition::class);
        $article = collect($edition->samples())->firstWhere('key', 'workers-town');
        $article['markdown'] .= "\n\nРедакционная правка.";
        $editorial = app(Editorial::class);
        $revision = $editorial->draft($article, $admin->id);
        $editorial->act($revision, 'publish', $admin->id);
        try {
            Artisan::call('online:content-samples', ['--publish-help-as' => $admin->email]);
            $this->fail('A running manual revision should be preserved.');
        } catch (RuntimeException $error) {
            $this->assertStringContainsString('help/workers-town', $error->getMessage());
        }
        $this->assertDatabaseCount('published_locales', 1);
        $this->assertDatabaseCount('content_entries', 1);
        $this->assertDatabaseHas('published_locales', ['revision_id' => $revision]);
        $options = ['--publish-help-as' => $admin->email, '--check' => true];
        $version = DB::table('content_catalogue')->value('version');
        $this->assertSame(0, Artisan::call('online:content-samples', $options + ['--base-version' => $version]));
        $this->expectExceptionMessage('Версия опубликованного каталога изменилась.');
        Artisan::call('online:content-samples', $options + ['--base-version' => $version - 1]);
    }

    private function admin(): User
    {
        $actor = User::create(['name' => 'Review', 'email' => 'handbook-review@example.test', 'password' => 'long test passphrase']);
        $actor->forceFill(['role' => 'admin'])->save();

        return $actor;
    }
}
