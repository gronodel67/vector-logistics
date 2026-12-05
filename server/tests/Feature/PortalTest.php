<?php

namespace Tests\Feature;

use App\Accounts\AccountService;
use App\Content\Editorial;
use App\Models\User;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Storage;
use Illuminate\Support\Str;
use Tests\TestCase;

final class PortalTest extends TestCase
{
    protected function setUp(): void
    {
        parent::setUp();
        foreach (array_keys(config('online.features')) as $feature) config(['online.features.'.$feature => true]);
        config(['online.ai.key' => null]);
    }

    public function test_localized_public_pages_preserve_content_urls_and_release_admission(): void
    {
        $editor = User::create(['name' => 'Author', 'email' => 'author@example.test', 'password' => Str::random(20), 'role' => 'editor']);
        $revision = app(Editorial::class)->draft([
            'kind' => 'help', 'key' => 'first-contract', 'locale' => 'en', 'title' => 'First contract',
            'summary' => 'Build your network.', 'category' => 'first-contract', 'synonyms' => ['startup'],
            'markdown' => "## Start {#start}\n\nFirst step.",
        ], $editor->id);
        app(Editorial::class)->act($revision, 'publish', $editor->id);
        $this->get('/', ['Accept-Language' => 'en'])->assertRedirect('/en');
        $this->get('/en')->assertOk()->assertSee('Download game')->assertSee('data-route', false);
        $this->get('/ru/download?platform=linux')->assertOk()->assertSee('Сборка недоступна')->assertSee('VectorLogistics.x86_64');
        $this->get('/downloads/1.0.3-linux-x64')->assertNotFound();
        $this->get('/en/help?q=startup')->assertOk()->assertSee('First contract')->assertSee('/ru/help?q=startup', false);
        $this->get('/ru/help/first-contract')->assertOk()->assertSee('Перевод недоступен')->assertSee('id="start"', false)
            ->assertSee('aria-current="page"', false)->assertSee('chapter=first-contract', false)->assertDontSee('data-assistant data-csrf', false);
    }

    public function test_downloads_detect_platform_and_only_serve_current_approved_formats(): void
    {
        $agentSamples = [
            'windows' => 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)',
            'linux' => 'Mozilla/5.0 (X11; Linux x86_64)',
            'android' => 'Mozilla/5.0 (Linux; Android 10; K) Mobile',
            'macos' => 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)',
            'ios' => 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15) Mobile/15E148',
        ];
        $disk = Storage::fake('local');
        $disk->put('latest.apk', 'apk');
        $disk->put('previous.apk', 'old');
        $current = ['version' => '1.0.4', 'buildId' => '1.0.4', 'channel' => 'release', 'status' => 'approved',
            'bytes' => 3, 'archive' => 'apk', 'platform' => 'android', 'architecture' => 'arm64', 'graphics' => 'OpenGLES3',
            'sha256' => hash('sha256', 'apk'), 'date' => '2026-12-03', 'changes' => '#changes-1-0-3'];
        config(['portal.download_root' => $disk->path(''), 'portal.releases' => [
            'latest-apk' => ['file' => 'latest.apk'] + $current,
            'previous-apk' => ['file' => 'previous.apk', 'version' => '1.0.3'] + $current,
        ]]);

        foreach ($agentSamples as $platform => $agent) {
            $this->get('/en/download', ['User-Agent' => $agent])->assertOk()->assertHeader('Vary', 'User-Agent')
                ->assertSee('download-featured" data-platform="'.$platform.'"', false);
        }
        $this->get('/en/download', ['User-Agent' => 'Mozilla/5.0 (X11; CrOS x86_64)'])->assertOk()
            ->assertDontSee('class="download-platform download-featured"', false)->assertSee('Choose your platform.');
        $this->get('/en/download?platform=android', ['User-Agent' => $agentSamples['linux']])->assertOk()
            ->assertSee('download-featured" data-platform="android"', false)->assertSee('/downloads/latest-apk', false)
            ->assertDontSee('/downloads/previous-apk', false);
        $this->get('/downloads/latest-apk')->assertOk()->assertHeader('Content-Type', 'application/vnd.android.package-archive')
            ->assertHeader('X-Accel-Redirect', '/_release-files/latest.apk');
        $this->get('/downloads/previous-apk')->assertNotFound();
        config(['portal.releases.latest-apk.channel' => 'closed-test']);
        $this->get('/downloads/latest-apk')->assertNotFound();
        config(['portal.closed_test_downloads' => true]);
        $this->get('/downloads/latest-apk')->assertOk();
    }

    public function test_closed_platform_rebuild_keeps_the_other_platforms_in_its_release_set(): void
    {
        $disk = Storage::fake('local');
        $disk->put('game.zip', 'zip');
        $disk->put('game.apk', 'apk');
        $base = ['version' => '1.0.4', 'buildId' => 'closed.1', 'channel' => 'closed-test', 'status' => 'approved',
            'bytes' => 3, 'architecture' => 'x64', 'graphics' => 'DX11', 'date' => '2026-12-03', 'changes' => '#changes-1-0-3'];
        config(['portal.download_root' => $disk->path(''), 'portal.releases' => [
            'desktop' => ['platform' => 'windows', 'archive' => 'zip', 'file' => 'game.zip', 'sha256' => hash('sha256', 'zip')] + $base,
            'mobile' => ['platform' => 'android', 'archive' => 'apk', 'file' => 'game.apk', 'sha256' => hash('sha256', 'apk'),
                'buildId' => 'closed.2', 'releaseSet' => 'closed.1', 'publishedAt' => '2026-12-03T19:00:00Z'] + $base,
            'older-same-day' => ['platform' => 'android', 'archive' => 'apk', 'file' => 'game.apk', 'sha256' => hash('sha256', 'apk'),
                'buildId' => 'previous.9', 'publishedAt' => '2026-12-03T15:00:00Z'] + $base,
        ]]);

        $this->get('/downloads/mobile')->assertNotFound();
        config(['portal.closed_test_downloads' => true]);
        $this->get('/en/download')->assertOk()->assertSee('/downloads/desktop', false)->assertSee('/downloads/mobile', false)
            ->assertSee('closed.2');
        $this->get('/downloads/desktop')->assertOk();
        $this->get('/downloads/mobile')->assertOk();
        $this->get('/downloads/older-same-day')->assertNotFound();
    }

    public function test_unsigned_apple_archive_is_available_only_in_closed_testing(): void
    {
        $disk = Storage::fake('local');
        $disk->put('ios.xcarchive.zip', 'zip');
        config(['portal.download_root' => $disk->path(''), 'portal.closed_test_downloads' => false, 'portal.releases.apple-archive' => [
            'version' => '9.0.0', 'buildId' => 'closed.1', 'channel' => 'closed-test', 'status' => 'approved',
            'bytes' => 3, 'architecture' => 'ARM64', 'graphics' => 'Metal', 'date' => '2026-12-04',
            'changes' => '#changes-emoji-ultra', 'platform' => 'ios', 'archive' => 'xcarchive.zip',
            'file' => 'ios.xcarchive.zip', 'sha256' => hash('sha256', 'zip'),
        ]]);
        $this->get('/downloads/apple-archive')->assertNotFound();
        config(['portal.closed_test_downloads' => true]);
        $this->get('/en/download?platform=ios')->assertOk()->assertSee('Unsigned archive')
            ->assertSee('Xcode archive')->assertDontSee('Install the IPA on a registered device');
        $this->get('/ru/download?platform=ios')->assertOk()->assertSee('Архив без подписи');
        $this->get('/downloads/apple-archive')->assertOk()->assertHeader('Content-Type', 'application/zip')
            ->assertHeader('X-Accel-Redirect', '/_release-files/ios.xcarchive.zip');
        config(['portal.releases.apple-archive.channel' => 'release']);
        $this->get('/downloads/apple-archive')->assertNotFound();
    }

    public function test_browser_identity_cannot_issue_game_tokens_and_epoch_changes_revoke_access(): void
    {
        $pass = Str::random(24);
        $this->post('/account/register', ['email' => 'browser@example.test', 'handle' => 'browser',
            'displayName' => 'Browser', 'password' => $pass])->assertRedirect('/account/login');
        $user = User::whereEmail('browser@example.test')->firstOrFail();
        $this->post('/account/login', ['email' => $user->email, 'password' => $pass])->assertRedirect('/account/login/code');
        $this->finishWebLogin($user->email)->assertRedirect('/account');
        $this->get('/account')->assertOk()->assertHeader('Cache-Control', 'no-store, private');
        $this->patchJson('/account/ops/profile', ['displayName' => 'Changed'])->assertForbidden()->assertJsonPath('error.code', 'verification_required');
        $this->get('/ru/help')->assertOk()->assertSee('Подтвердите почту')->assertDontSee('data-assistant data-csrf', false);
        $this->assertCount(0, $user->tokens);
        $user->forceFill(['email_verified_at' => now()])->save();
        $this->patchJson('/account/ops/profile', ['displayName' => 'Changed'])->assertOk()->assertJsonPath('displayName', 'Changed');
        $this->get('/account/portal/statistics')->assertOk()->assertSee('Нет данных');
        $this->get('/account/portal/cloud')->assertOk()->assertSee('Слотов пока нет');
        $this->get('/account/portal/assistant')->assertOk();
        $this->get('/ru/help')->assertOk()->assertSee('data-assistant data-csrf', false);
        $this->post('/account/login?lang=en', ['email' => $user->email, 'password' => $pass, 'chapter' => 'first-contract'])
            ->assertRedirect('/account/login/code');
        $this->finishWebLogin($user->email, 'en')
            ->assertRedirect('/en/help/first-contract#guide-assistant');
        $this->get('/admin')->assertRedirect('/admin/login');
        $this->post('/admin/logout')->assertRedirect('/admin/login');
        $this->get('/account')->assertOk();
        $this->getJson('/api/v1/me')->assertUnauthorized();
        $this->get('/api/v1/me')->assertUnauthorized()->assertJsonPath('error.code', 'sign_in_required');
        $this->postJson('/account/export', ['password' => 'invalid'])->assertUnprocessable();
        $this->post('/account/export', ['password' => $pass])->assertOk()->assertHeader('Cache-Control', 'no-store, private')
            ->assertJsonPath('account.profile.displayName', 'Changed');
        $user->increment('session_epoch');
        $this->get('/account/portal/cloud')->assertRedirect('/account/login');
    }

    public function test_browser_and_player_share_slots_without_sharing_credentials(): void
    {
        $accounts = app(AccountService::class);
        $owner = $accounts->create(['email' => 'owner@example.test', 'handle' => 'owner', 'displayName' => 'Owner', 'password' => Str::random(24)]);
        $owner->forceFill(['email_verified_at' => now()])->save();
        $this->actingAs($owner, 'web')->withSession(['account_epoch' => (int) $owner->session_epoch]);
        $id = (string) Str::uuid();
        $payload = '{"portal":true}';
        $body = 'VLM0SAVE'.pack('V2', 9, strlen($payload)).hash('sha256', $payload, true).$payload;
        $meta = ['displayName' => 'Portal slot', 'lastTick' => 3, 'ruleset' => 'm4.1', 'clientBuild' => 'portal-test'];
        $request = ['CONTENT_TYPE' => 'application/octet-stream', 'CONTENT_LENGTH' => strlen($body), 'HTTP_ACCEPT' => 'application/json',
            'HTTP_X_CONTENT_SHA256' => hash('sha256', $body), 'HTTP_IF_NONE_MATCH' => '*', 'HTTP_IDEMPOTENCY_KEY' => (string) Str::uuid(),
            'HTTP_X_VL_SLOT_METADATA' => rtrim(strtr(base64_encode(json_encode($meta, JSON_THROW_ON_ERROR)), '+/', '-_'), '=')];
        $path = '/account/ops/cloud/'.$id;
        $before = $this->call('PUT', $path, [], [], [], $request, $body)->assertCreated();
        $this->call('PUT', $path, [], [], [], $request, $body)->assertCreated()->assertHeader('ETag', $before->headers->get('ETag'));
        $this->get($path.'/versions/1/content')->assertOk()->assertDownload('vector-logistics-'.$id.'-r1.vlsave');
        $this->get('/account/portal/cloud/'.$id)->assertOk()->assertSee('Portal slot');
        $another = $accounts->create(['email' => 'other@example.test', 'handle' => 'other', 'displayName' => 'Other', 'password' => Str::random(24)]);
        $another->forceFill(['email_verified_at' => now()])->save();
        $this->actingAs($another, 'web')->withSession(['account_epoch' => (int) $another->session_epoch]);
        $this->get($path.'/versions/1/content')->assertNotFound()->assertHeader('Cache-Control', 'no-store, private');
        $this->assertSame(1, DB::table('cloud_versions')->where('slot_id', $id)->count());
    }

    public function test_editor_round_trip_uses_the_server_tree_and_private_media(): void
    {
        $editor = User::create(['name' => 'Editor', 'email' => 'editor@example.test', 'password' => Str::random(20)]);
        $editor->forceFill(['role' => 'editor', 'email_verified_at' => now()])->save();
        $this->actingAs($editor, 'web')->withSession(['editorial_epoch' => (int) $editor->session_epoch]);
        $markdown = "## Station {#station}\n\n[Rail](help:rail-network#station)\n\n| A | B |\n| --- | --- |\n| 1 | 2 |";
        $this->postJson('/admin/render', ['markdown' => $markdown, 'candidate' => $markdown."\n", 'locale' => 'en'])
            ->assertOk()->assertJsonPath('equivalent', true)->assertHeader('Cache-Control', 'no-store, private');
        $this->postJson('/admin/render', ['markdown' => $markdown, 'candidate' => str_replace('station}', 'wrong}', $markdown), 'locale' => 'en'])
            ->assertOk()->assertJsonPath('equivalent', false);
        $preview = $this->postJson('/admin/render', ['markdown' => $markdown, 'locale' => 'en'])->assertOk()->json('html');
        $this->assertStringContainsString('/en/help/rail-network#station', $preview);
        $this->assertStringContainsString('<table>', $preview);
        $this->postJson('/admin/render', ['markdown' => '[Unsafe](http://example.test)', 'locale' => 'en'])
            ->assertOk()->assertJsonPath('unsupportedLink', true)->assertDontSee('http://example.test', false);
        $this->get('/admin')->assertOk()->assertSee('data-editor', false);
        $this->post('/admin/revisions/1/action', ['action' => 'publish'])->assertForbidden();
    }

    public function test_withdraw_from_an_older_tab_keeps_the_other_locale_and_new_schedule(): void
    {
        $actor = User::create(['name' => 'Editor', 'email' => 'editor@example.test', 'password' => Str::random(20)]);
        $editorial = app(Editorial::class);
        $base = ['kind' => 'help', 'key' => 'stations', 'locale' => 'ru', 'title' => 'Stations',
            'summary' => 'Freight terminals.', 'category' => 'transport', 'markdown' => 'Original.'];
        $old = $editorial->draft($base, $actor->id);
        $recent = $editorial->draft(array_replace($base, ['markdown' => 'Next revision.']), $actor->id);
        $english = $editorial->draft(array_replace($base, ['locale' => 'en']), $actor->id);
        $editorial->act($old, 'publish', $actor->id);
        $editorial->act($english, 'publish', $actor->id);
        $editorial->act($recent, 'schedule', $actor->id, now()->addHour()->toIso8601String());
        $editorial->act($old, 'withdraw', $actor->id);
        $this->assertDatabaseHas('scheduled_publications', ['revision_id' => $recent]);
        $this->assertDatabaseHas('published_locales', ['revision_id' => $english]);
        $this->assertDatabaseMissing('published_locales', ['revision_id' => $old]);
    }
}
