<?php

namespace Tests\Feature;

use App\Content\Editorial;
use App\Models\User;
use Illuminate\Support\Facades\DB;
use PragmaRX\Google2FA\Google2FA;
use Tests\TestCase;

final class ContentTest extends TestCase
{
    public function test_admin_signs_in_with_totp_and_publishes_the_same_blocks_to_api_and_web(): void
    {
        $this->getJson('/api/v1/capabilities')->assertOk()->assertJsonPath('apiVersion', 1);
        [$admin, $totp] = $this->editor('admin');
        $this->post('/admin/login', ['email' => $admin->email, 'password' => 'bad', 'otp' => $totp])->assertSessionHasErrors('email');
        $this->post('/admin/login', ['email' => $admin->email, 'password' => 'editor passphrase', 'otp' => $totp])
            ->assertRedirect('/account/login/code');
        $this->finishWebLogin($admin->email)->assertRedirect('/admin');
        $article = $this->post('/admin/revisions', $this->document());
        $article->assertRedirect();
        $articleRevision = (int) basename($article->headers->get('Location'));
        $this->get("/admin/revisions/$articleRevision")->assertOk()->assertSee('Предварительный просмотр')->assertSee('id="stops"', false);
        $this->getJson('/api/v1/help/articles/road-route')->assertNotFound()->assertJsonPath('error.code', 'not_found');
        $this->getJson('/api/v1/help/search?q=маршрут')->assertOk()->assertJsonCount(0, 'items');
        $this->post("/admin/revisions/$articleRevision/action", ['action' => 'publish'])->assertRedirect('/admin');

        $news = $this->post('/admin/revisions', array_replace($this->document(), [
            'kind' => 'news', 'key' => 'help-on-staging', 'title' => 'Справка на стенде',
            'category' => 'announcements', 'markdown' => '[Маршрут](help:road-route#stops)',
        ]));
        $newsRevision = (int) basename($news->headers->get('Location'));
        $this->getJson('/api/v1/news')->assertOk()->assertJsonCount(0, 'items');
        $this->post("/admin/revisions/$newsRevision/action", ['action' => 'publish'])->assertRedirect('/admin');
        $this->post('/admin/logout')->assertRedirect('/admin/login');

        $article = $this->getJson('/api/v1/help/articles/road-route')->assertOk()->assertJsonPath('blocks.0.anchor', 'stops');
        $this->get('/ru/help/road-route')->assertOk()->assertSee('id="stops"', false)->assertSee('Выберите остановки');
        $this->get('/ru/news/help-on-staging')->assertOk()->assertSee('/ru/help/road-route#stops', false);
        $this->getJson('/api/v1/news/help-on-staging')->assertOk()
            ->assertJsonPath('blocks.0.children.0.key', 'road-route')->assertJsonPath('blocks.0.children.0.anchor', 'stops');

        $manifest = $this->getJson('/api/v1/help/manifest')->assertOk();
        $manifest->assertJsonPath('articles.0.sha256', hash('sha256', $article->getContent()));
        $this->getJson('/api/v1/help/manifest', ['If-None-Match' => $manifest->headers->get('ETag')])->assertStatus(304);
        $this->getJson('/api/v1/news?category=updates')->assertOk()->assertJsonCount(0, 'items');
        $this->getJson('/api/v1/news?category=announcements')->assertOk()->assertJsonCount(1, 'items');
        $this->getJson('/api/v1/help/search?q=остановкой')->assertOk()->assertJsonPath('items.0.key', 'road-route');

        $this->post('/admin/login', ['email' => $admin->email, 'password' => 'editor passphrase', 'otp' => $totp])->assertSessionHasErrors('otp');
        $this->get('/admin')->assertRedirect('/admin/login');
    }

    public function test_editor_previews_and_administrator_schedules_withdraws_and_restores(): void
    {
        [$editor, $otp] = $this->editor('editor');
        $this->post('/admin/login', ['email' => $editor->email, 'password' => 'editor passphrase', 'otp' => $otp])
            ->assertRedirect('/account/login/code');
        $this->finishWebLogin($editor->email)->assertRedirect('/admin');
        $item = $this->post('/admin/revisions', $this->document());
        $revision = (int) basename($item->headers->get('Location'));
        $this->get("/admin/revisions/$revision")->assertOk();
        $this->post("/admin/revisions/$revision/action", ['action' => 'publish'])->assertForbidden();
        $this->post('/admin/logout')->assertRedirect();

        [$admin, $otp] = $this->editor('admin');
        $this->post('/admin/login', ['email' => $admin->email, 'password' => 'editor passphrase', 'otp' => $otp])
            ->assertRedirect('/account/login/code');
        $this->finishWebLogin($admin->email)->assertRedirect('/admin');
        $this->post("/admin/revisions/$revision/action", ['action' => 'schedule',
            'publishAt' => now()->addMinutes(10)->format('Y-m-d\TH:i')])->assertRedirect();
        $this->getJson('/api/v1/help/articles/road-route')->assertNotFound();
        $this->travel(11)->minutes();
        app(Editorial::class)->publishDue();
        $this->getJson('/api/v1/help/articles/road-route')->assertOk();
        $this->post("/admin/revisions/$revision/action", ['action' => 'withdraw'])->assertRedirect();
        $this->getJson('/api/v1/help/articles/road-route')->assertNotFound();
        $this->post("/admin/revisions/$revision/action", ['action' => 'restore'])->assertRedirect();
        $this->getJson('/api/v1/help/articles/road-route')->assertOk()->assertJsonPath('revision', $revision);
        $this->assertSame(5, DB::table('audit_events')->count());
    }

    public function test_locale_compatibility_markdown_and_cursor_contract(): void
    {
        [$admin] = $this->editor('admin');
        $service = app(Editorial::class);
        $documents = [
            $this->document(),
            array_replace($this->document(), [
                'locale' => 'en', 'title' => 'Truck route', 'rulesets' => ['m4.1'], 'clientBuilds' => ['m6.test'],
                'markdown' => "## Stops {#stops}\n\nChoose a stop. [Official](https://example.com/help) [Bad](javascript:alert).\n\n<script>alert(1)</script>",
            ]),
        ];
        foreach ($documents as $document) {
            $id = $service->draft($document, $admin->id);
            $service->act($id, 'publish', $admin->id);
        }
        foreach (['first', 'second', 'third'] as $key) {
            $id = $service->draft(array_replace($this->document(), ['kind' => 'news', 'key' => $key, 'category' => 'updates']), $admin->id);
            $service->act($id, 'publish', $admin->id);
        }

        $headers = ['Accept-Language' => 'en-US,en;q=0.9'];
        $this->getJson('/api/v1/help/articles/road-route?ruleset=m0.1&clientBuild=m6.test', $headers)
            ->assertOk()->assertJsonPath('locale', 'ru')->assertHeader('Content-Language', 'ru');
        $result = $this->getJson('/api/v1/help/articles/road-route?ruleset=m4.1&clientBuild=m6.test', $headers)
            ->assertOk()->assertJsonPath('locale', 'en')->assertHeader('Vary', 'Accept-Language');
        $result->assertDontSee('javascript:')->assertDontSee('<script>', false);
        $this->getJson('/api/v1/help/search?q=stops&ruleset=m4.1&clientBuild=m6.test', $headers)
            ->assertOk()->assertJsonPath('items.0.title', 'Truck route');

        $first = $this->getJson('/api/v1/news?limit=1')->assertOk()->assertJsonPath('items.0.key', 'third');
        $cursor = urlencode($first->json('nextCursor'));
        $this->getJson('/api/v1/news?limit=1&cursor='.$cursor)->assertOk()->assertJsonPath('items.0.key', 'second');
        $this->getJson('/api/v1/news?limit=51')->assertUnprocessable()
            ->assertJsonPath('error.code', 'invalid_data')->assertHeader('Cache-Control', 'no-store, private');
    }

    private function editor(string $role): array
    {
        $totp = new Google2FA();
        $secret = $totp->generateSecretKey();
        $actor = new User(['name' => $role, 'email' => "$role@example.test", 'password' => 'editor passphrase']);
        $actor->forceFill(['role' => $role, 'email_verified_at' => now(), 'totp_secret' => $secret])->save();

        return [$actor, $totp->getCurrentOtp($secret)];
    }

    private function document(): array
    {
        return [
            'kind' => 'help', 'key' => 'road-route', 'locale' => 'ru', 'title' => 'Маршрут машины',
            'summary' => 'Свяжите источник и назначение.', 'category' => 'transport',
            'markdown' => "## Выберите остановки {#stops}\n\nМаршрут связывает источник с другой остановкой.",
        ];
    }
}
