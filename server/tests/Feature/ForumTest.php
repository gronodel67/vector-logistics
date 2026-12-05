<?php

namespace Tests\Feature;

use App\Forum\ForumCatalog;
use App\Forum\ForumInbox;
use App\Forum\ForumReputation;
use App\Models\User;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\Auth;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;
use Illuminate\Support\Str;
use PragmaRX\Google2FA\Google2FA;
use Tests\TestCase;

final class ForumTest extends TestCase
{
    private const F = '/ru/forum';
    private const PASSWORD = 'synthetic account passphrase';

    protected function setUp(): void
    {
        parent::setUp();
        config(['online.features.accounts' => true, 'online.features.forum' => true, 'online.features.forum_write' => true]);
        app(ForumCatalog::class)->initialize();
    }

    public function test_f01_flags_portal_verification_epoch_and_totp_grant(): void
    {
        config(['online.features.forum' => false]);
        $this->get(self::F)->assertNotFound();
        $this->get('/ru')->assertOk()->assertDontSee('href="/ru/forum"', false);
        config(['online.features.forum' => true]);
        app(ForumCatalog::class)->initialize();
        $this->assertDatabaseCount('forum_categories', 7);
        $this->assertDatabaseCount('forum_reaction_types', 18);
        $this->get(self::F)->assertOk()->assertSee('Транспорт и маршруты');
        $this->get(self::F.'/new')->assertRedirect('/account/login');
        $this->postJson(self::F.'/topics')->assertUnauthorized();
        $player = $this->person('pending_member', verified: false);
        $this->post('/account/login', ['email' => $player->email, 'password' => self::PASSWORD])->assertRedirect('/account/login/code');
        $this->finishWebLogin($player->email)->assertRedirect('/account');
        $this->get(self::F.'/new')->assertRedirect('/account');
        $this->get(self::F)->assertOk();
        $player->forceFill(['email_verified_at' => now()])->save();
        $this->get(self::F.'/new')->assertOk();
        config(['online.features.forum_write' => false]);
        $this->postJson(self::F.'/topics')->assertForbidden();
        $player->increment('session_epoch');
        $this->get(self::F.'/new')->assertRedirect('/account/login');
        $editor = $this->person('section_staff', 'moderator');
        $totp = new Google2FA;
        $this->post('/admin/login', ['email' => $editor->email,'password' => self::PASSWORD,'otp' => $totp->getCurrentOtp($editor->totp_secret)])
            ->assertRedirect('/account/login/code');
        $this->finishWebLogin($editor->email)->assertRedirect('/admin/reports');
        $this->get('/admin/forum')->assertForbidden();
        DB::table('forum_staff_grants')->insert(['user_id' => $editor->id, 'category' => 'help']);
        $this->get('/admin/forum')->assertOk();
        DB::table('forum_staff_grants')->where('user_id', $editor->id)->update(['revoked_at' => now()]);
        $this->get('/admin/forum')->assertForbidden();
    }

    public function test_f02_draft_revision_idempotent_publication_reply_and_move(): void
    {
        $author = $this->person('first_author');
        $replier = $this->person('second_author');
        $admin = $this->person('forum_admin', 'admin', scope: 'global');
        $draft = (string) Str::uuid();
        $this->as($author)->postJson(self::F.'/drafts', ['draft_id' => $draft, 'draft_revision' => 0, 'body' => 'Draft first version.'])
            ->assertOk()->assertJsonPath('revision', 1);
        $this->putJson(self::F.'/drafts/'.$draft, ['draft_id' => $draft,'draft_revision' => 0,'body' => 'Stale independent text.'])->assertConflict();
        $input = $this->topicInput(['draft_id' => $draft, 'draft_revision' => 1]);
        $topic = $this->postJson(self::F.'/topics', $input)->assertOk()->json();
        $this->postJson(self::F.'/topics', $input)->assertOk()->assertJsonPath('topic_id', $topic['topic_id']);
        $this->postJson(self::F.'/topics', ['title' => 'A changed operation'] + $input)->assertConflict();
        $this->assertDatabaseMissing('forum_drafts', ['id' => $draft]);
        $url = self::F.'/t/'.$topic['topic_id'];
        $edit = self::F.'/post/'.$topic['post_id'];
        $this->post($edit, ['_method' => 'PATCH', 'body' => 'Current version of the post.','expected_revision' => '1'])->assertRedirect();
        $this->post($edit, ['_method' => 'PATCH', 'body' => 'My saved text in the other tab.','expected_revision' => '1'])
            ->assertConflict()->assertSee('My saved text in the other tab.')->assertSee('Current version of the post.');
        $reply = $this->as($replier)->reply($topic, 'A visible response to the author.', $topic['post_id']);
        $nested = $this->as($author)->reply($topic, 'An answer to the response.', $reply);
        $this->putJson($url.'/solution', ['post' => $reply])->assertOk();
        $direct = self::F.'/post/'.$nested;
        $firstLink = $this->get($direct)->assertRedirect()->headers->get('Location');
        $this->get($firstLink)->assertOk()->assertSee('A visible response to the author.')->assertSee('К решению');
        $this->get(str_replace('/ru/', '/en/', $firstLink))->assertOk()->assertSee('Jump to solution');
        $this->as($admin)->post('/admin/forum/topics/'.$topic['topic_id'], ['expected_revision' => '2','action' => 'move','category' => 'general','reason' => 'Move the discussion.'])->assertRedirect();
        $this->get($direct)->assertRedirect($firstLink);
        $this->postJson('/admin/forum/posts/'.$reply, ['expected_revision' => 1,'action' => 'hide','reason' => 'Visible moderation reason.'])->assertOk();
        $this->get(self::F.'/post/'.$reply)->assertNotFound();
        $this->get($firstLink)->assertOk()->assertDontSee('A visible response to the author.');
    }

    public function test_f03_preview_and_publication_share_safe_semantic_html(): void
    {
        $author = $this->person('markdown_author');
        $body = "## Heading\n\n**bold** and *italic* with `code`.\n\n- first\n- second\n\n1. ordered\n\n> quotation\n\n```text\nliteral <token>\n```\n\n[Portal](/ru/help) [Outside](https://example.test/)"; 
        $preview = $this->as($author)->postJson(self::F.'/preview', ['body' => $body,'candidate' => $body])
            ->assertOk()->assertJsonPath('visual', true)->assertJsonPath('equivalent', true)->json('html');
        $topic = $this->postJson(self::F.'/topics', $this->topicInput(['body' => $body]))->assertOk()->json();
        $this->followingRedirects()->get(self::F.'/post/'.$topic['post_id'])->assertSee($preview, false);
        $danger = "[js](javascript:alert%281%29) [user](https://user@example.test) [relative](//example.test)\n\n![image](https://example.test/x)\n\n<script>bad()</script>";
        $html = $this->postJson(self::F.'/preview',['body' => $danger])->assertOk()->assertJsonPath('visual', false)->json('html');
        $this->assertStringNotContainsString('href=', $html);
        $this->assertStringNotContainsString('<img', $html);
        $this->assertStringNotContainsString('<script', $html);
        $this->from(self::F.'/new')->post(self::F.'/topics', ['intent' => 'preview','body' => $body])->assertRedirect(self::F.'/new');
        $this->get(self::F.'/new')->assertSee($preview, false);
    }

    public function test_f04_poll_review_repeat_private_ballot_close_and_comments(): void
    {
        $owner = $this->person('poll_owner');
        $voter = $this->person('poll_voter');
        $staff = $this->person('poll_staff', 'moderator', scope: 'ideas');
        $topic = $this->as($owner)->createPoll();
        $id = $topic['topic_id'];
        $submit = self::F."/t/$id/poll/submit";
        $decision = "/admin/forum/polls/$id/decision";
        $this->post($submit, ['operation' => (string) Str::uuid(), 'expected_revision' => '1'])->assertRedirect();
        $this->as($voter)->get(self::F."/t/$id/poll/request")->assertNotFound();
        $this->get(self::F."/t/$id")->assertNotFound();
        $this->as($staff)->postJson($decision, ['operation' => (string) Str::uuid(),'decision' => 'changes','reason' => 'Refine the question.','expected_revision' => 2])
            ->assertOk()->assertJsonPath('state','changes_requested');
        $this->as($owner)->postJson($submit, ['operation' => (string) Str::uuid(),'expected_revision' => 3])->assertOk();
        $approval = ['operation' => (string) Str::uuid(),'decision' => 'approve','expected_revision' => 4];
        $this->as($staff)->postJson($decision, $approval)->assertOk()->assertJsonPath('state','open');
        $this->postJson($decision, $approval)->assertOk()->assertJsonPath('state','open');
        $this->postJson($decision, ['operation' => (string) Str::uuid()] + $approval)->assertConflict();
        $this->assertDatabaseCount('forum_outbox', 2);
        $this->as($voter)->followingRedirects()->get(self::F."/t/$id")->assertDontSee('Голосов:');
        $options = DB::table('forum_poll_options')->where('poll_id', $id)->orderBy('position')->pluck('id');
        $vote = self::F."/t/$id/vote";
        $this->putJson($vote, ['option' => $options[0]])->assertOk()->assertJsonPath('total', 1);
        $this->putJson($vote, ['option' => $options[1]])->assertOk()->assertJsonPath('choice', $options[1]);
        $this->assertDatabaseCount('forum_votes', 1);
        $this->deleteJson($vote)->assertOk()->assertJsonPath('total', null);
        $this->putJson($vote, ['option' => $options[1]])->assertOk();
        DB::table('forum_polls')->where('topic_id',$id)->update(['closes_at' => now()->subSecond()]);
        $this->putJson($vote, ['option' => $options[0]])->assertConflict();
        $this->guest()->followingRedirects()->get(self::F."/t/$id")->assertOk()->assertSee('Голосов: 1');
        $this->as($voter)->reply($topic, 'Comments stay open after the poll.');
        app(ForumInbox::class)->maintain();
        app(ForumInbox::class)->maintain();
        $this->assertSame(1, DB::table('forum_outbox')->where('kind','poll_closed')->count());
    }

    public function test_f05_reaction_ledger_cap_replacement_disable_and_reversal(): void
    {
        $owner = $this->person('ledger_owner');
        $voter = $this->person('ledger_voter');
        $admin = $this->person('ledger_admin', 'admin', scope: 'global');
        $topic = $this->as($owner)->createTopic();
        $reply = $this->reply($topic, 'Another contribution by the author.');
        $post = self::F.'/post/'.$topic['post_id'].'/reaction';
        $receipt = ['operation' => (string) Str::uuid(), 'reaction' => 'solution'];
        $this->as($voter)->putJson($post, $receipt)->assertOk();
        $this->putJson($post, $receipt)->assertOk();
        $this->putJson(self::F."/post/$reply/reaction", ['reaction' => 'solution'])->assertOk();
        $this->assertDatabaseHas('forum_profiles', ['user_id' => $owner->id, 'reputation' => 5]);
        $event = DB::table('forum_post_reactions')->where('post_id',$reply)->value('event_id');
        $this->as($admin)->postJson("/admin/forum/reputation/$event/reverse", ['reason' => 'Synthetic reversal.'])->assertOk();
        $this->as($voter)->deleteJson(self::F."/post/$reply/reaction")->assertOk();
        $this->putJson($post, ['reaction' => 'helpful'])->assertOk();
        $this->assertDatabaseHas('forum_profiles', ['user_id' => $owner->id, 'reputation' => 0]);
        DB::table('forum_reaction_types')->where('key','solution')->update(['active' => false]);
        $this->putJson($post, ['reaction' => 'solution'])->assertForbidden();
        $this->assertDatabaseHas('forum_post_reactions', ['post_id' => $topic['post_id'], 'reaction' => 'helpful']);
        $this->assertSame(0, app(ForumReputation::class)->rebuild());
    }

    public function test_f06_titles_and_awards_are_audited_and_idempotent(): void
    {
        $owner = $this->person('title_owner');
        $staff = $this->person('title_staff','moderator',scope: 'help');
        $topic = $this->as($owner)->createTopic();
        $endpoint = '/admin/forum/posts/'.$topic['post_id'].'/recognition';
        $title = ['operation' => (string) Str::uuid(),'action' => 'title','title' => 'dispatcher','reason' => 'Helped community readers.'];
        $id = $this->as($staff)->postJson($endpoint, $title)->assertOk()->json('id');
        $this->postJson($endpoint, $title)->assertOk()->assertJsonPath('id', $id);
        $this->postJson($endpoint, ['operation' => (string) Str::uuid(),'action' => 'award','points' => 7,'reason' => 'Clear contribution.'])->assertOk();
        $this->as($owner)->postJson(self::F.'/me/title',['title' => $id])->assertOk();
        $this->get('/en/forum/u/title_owner')->assertOk()->assertSee('Dispatcher');
        $this->as($staff)->postJson($endpoint, ['operation' => (string) Str::uuid(),'action' => 'revoke_title','award_id' => $id,'reason' => 'Revoke the synthetic title.'])->assertOk();
        $this->get('/en/forum/u/title_owner')->assertDontSee('Dispatcher');
        app(ForumInbox::class)->maintain();
        $this->assertDatabaseCount('forum_audit_events', 3);
        $this->as($owner)->get(self::F.'/me/notifications')->assertSee('Вам начислена награда');
    }

    public function test_f07_moderation_scope_private_report_muting_and_ban_isolation(): void
    {
        $owner = $this->person('sanctioned_member');
        $reporter = $this->person('a_reporter');
        $staff = $this->person('help_staff','moderator',scope: 'help');
        $outside = $this->person('outside_staff','moderator',scope: 'ideas');
        $admin = $this->person('global_staff','admin',scope: 'global');
        $topic = $this->as($owner)->createTopic();
        $report = $this->as($reporter)->postJson(self::F.'/post/'.$topic['post_id'].'/reports',
            ['code' => 'privacy','expected_revision' => 1,'explanation' => 'Synthetic concern.'])->assertOk()->json('id');
        $resolve = ['expected_revision' => 1,'decision' => 'dismiss','reason' => 'Reviewed the synthetic report.'];
        $this->as($outside)->postJson("/admin/forum/reports/$report/resolve", $resolve)->assertForbidden();
        $this->as($staff)->postJson("/admin/forum/reports/$report/resolve", $resolve)->assertOk();
        $this->postJson('/admin/forum/sanctions', ['user_id' => $owner->id,'category' => 'help','kind' => 'mute','days' => 8,'code' => 'spam','reason' => 'Synthetic restriction.'])->assertForbidden();
        $this->postJson('/admin/forum/sanctions', ['user_id' => $owner->id,'category' => 'help','kind' => 'mute','days' => 7,'code' => 'spam','reason' => 'Synthetic restriction.'])->assertOk();
        $this->as($owner)->postJson(self::F.'/topics', $this->topicInput())->assertForbidden();
        $this->get(self::F)->assertOk();
        DB::table('forum_sanctions')->where('user_id', $owner->id)->update(['ends_at' => now()->subSecond()]);
        $this->createTopic();
        $token = $this->postJson('/api/v1/auth/login', ['email' => $owner->email,'password' => $this->gameCode($owner),'device' => 'Fixture'])->assertOk()->json('token');
        $this->as($admin)->postJson('/admin/forum/sanctions', ['user_id' => $owner->id,'kind' => 'ban','days' => 1,'code' => 'spam','reason' => 'Synthetic forum ban.'])->assertOk();
        $this->as($owner)->get(self::F)->assertForbidden();
        $this->get(self::F.'/rules')->assertOk();
        $this->get(self::F.'/me/sanctions')->assertOk()->assertSee('Synthetic forum ban.');
        $this->guest()->getJson('/api/v1/me', ['Authorization' => 'Bearer '.$token])->assertOk();
        $own = $this->as($outside)->createPoll();
        $id = $own['topic_id'];
        $this->postJson(self::F."/t/$id/poll/submit", ['operation' => (string) Str::uuid(),'expected_revision' => 1])->assertOk();
        $this->postJson("/admin/forum/polls/$id/decision", ['operation' => (string) Str::uuid(),'expected_revision' => 2,'decision' => 'approve'])->assertForbidden();
    }

    public function test_f08_delivery_priority_read_boundary_and_hidden_context(): void
    {
        $owner = $this->person('inbox_owner');
        $other = $this->person('inbox_other');
        $admin = $this->person('inbox_admin','admin',scope: 'global');
        $topic = $this->as($owner)->createTopic();
        $parent = $this->as($other)->reply($topic, 'The first reply provides context.', $topic['post_id']);
        $worker = app(ForumInbox::class);
        $worker->maintain();
        $worker->maintain();
        $first = DB::table('forum_notifications')->where('recipient_id', $owner->id)->first();
        $this->assertSame('reply', $first->kind);
        $this->reply($topic, 'The next reply is independent.', $topic['post_id']);
        $worker->maintain();
        $this->as($owner)->postJson(self::F.'/me/notifications/read', ['through' => $first->id])->assertOk();
        $this->getJson(self::F.'/me/notifications/unread-count')->assertJsonPath('count', 1);
        $this->putJson(self::F.'/t/'.$topic['topic_id'].'/read', ['seq' => 2])->assertOk()->assertJsonPath('last_read_seq', 2);
        $this->putJson(self::F.'/t/'.$topic['topic_id'].'/read', ['seq' => 1])->assertOk()->assertJsonPath('last_read_seq', 2);
        $this->as($admin)->postJson('/admin/forum/posts/'.$parent, ['expected_revision' => 1,'action' => 'hide','reason' => 'Hide the source.'])->assertOk();
        $this->as($owner)->postJson(self::F.'/me/notifications/read', ['id' => $first->id,'open' => 1])->assertNotFound();
        $this->get(self::F.'/me/notifications')->assertOk()->assertDontSee('The first reply provides context.');
    }

    public function test_f09_morphology_reply_match_popularity_and_tracker(): void
    {
        $author = $this->person('search_owner');
        $one = $this->person('search_first');
        $two = $this->person('search_second');
        $topic = $this->as($author)->createTopic(['title' => 'BuildId m6.2042.18 — проверка склада','language' => 'ru','tags' => ['rail']]);
        $a = $this->as($one)->reply($topic, 'Станция обеспечивает доставку грузов.');
        $b = $this->as($two)->reply($topic, 'Factories are shipping containers.');
        $this->guest()->get(self::F.'/search?q='.rawurlencode('станции'))->assertOk()->assertSee('/ru/forum/post/'.$a, false);
        $this->get('/en/forum/search?q=shipped')->assertOk()->assertSee('/en/forum/post/'.$b, false);
        $this->get(self::F.'/search?q=m6.2042&titles=1')->assertOk()->assertSee('BuildId m6.2042.18');
        $this->get(self::F)->assertOk()->assertSee('Ответов за 7 дней: 2')->assertSee('Железная дорога');
        $this->get('/en/forum/tracker')->assertOk()->assertSee('/en/forum/post/'.$b, false);
        DB::table('forum_posts')->where('id',$b)->update(['hidden_at' => now()]);
        $this->get('/en/forum/tracker')->assertOk()->assertSee('/en/forum/post/'.$a, false)->assertDontSee('/en/forum/post/'.$b, false);
        $this->get(self::F)->assertOk()->assertDontSee('Ответов за 7 дней: 2');
    }

    public function test_f10_private_sources_never_appear_in_public_counts_snippets_or_metadata(): void
    {
        $owner = $this->person('private_owner');
        $other = $this->person('private_other');
        $draft = (string) Str::uuid();
        $this->as($owner)->postJson(self::F.'/drafts', ['draft_id' => $draft,'draft_revision' => 0,'title' => 'zzydraft confidential','body' => 'zzydraft confidential'])->assertOk();
        $poll = $this->createPoll(['title' => 'zzypoll confidential','body' => 'zzypoll confidential','tags' => ['cargo']]);
        $topic = $this->createTopic(['title' => 'A legitimate public topic.','tags' => ['rail']]);
        $hidden = $this->reply($topic,'zzyhidden confidential');
        DB::table('forum_posts')->where('id',$hidden)->update(['hidden_at' => now()]);
        $this->as($other)->get(self::F.'/new?draft='.$draft)->assertNotFound();
        $this->get(self::F.'/t/'.$poll['topic_id'].'/poll/request')->assertNotFound();
        $this->putJson(self::F.'/drafts/'.$draft, ['draft_id' => $draft,'draft_revision' => 1,'body' => 'Foreign write.'])->assertNotFound();
        $this->guest();
        foreach (['','/tracker','/polls','/tags/cargo','/u/private_owner','/search?q=zzydraft','/search?q=zzypoll','/search?q=zzyhidden'] as $path) {
            $this->get(self::F.$path)->assertOk()->assertDontSee('confidential')->assertDontSee('/ru/forum/post/'.$hidden, false);
        }
        $this->get(self::F)->assertSee('Тем: 1')->assertDontSee('Тем: 2')->assertDontSee('Грузы');
        $this->get(self::F.'/tracker')->assertSee('Ответов: 0');
    }

    public function test_profile_heatmap_counts_only_visible_posts_in_the_last_year(): void
    {
        $author = $this->person('heatmap_owner');
        $topic = $this->as($author)->createTopic();
        $this->reply($topic, 'A visible reply.');
        $hidden = $this->reply($topic, 'A hidden reply.');
        $old = $this->reply($topic, 'A reply from over a year ago.');
        DB::table('forum_posts')->where('id', $hidden)->update(['hidden_at' => now()]);
        DB::table('forum_posts')->where('id', $old)->update(['published_at' => now()->subDays(365)]);

        $profile = $this->guest()->get('/en/forum/u/heatmap_owner')->assertOk()
            ->assertSee('Public topics and replies in the last 365 days: 2');
        $this->assertSame(365, substr_count($profile->getContent(), 'data-activity-date='));
        DB::table('forum_topics')->where('id', $topic['topic_id'])->update(['hidden_at' => now()]);
        $this->get('/en/forum/u/heatmap_owner')->assertOk()
            ->assertSee('Public topics and replies in the last 365 days: 0');
    }

    public function test_f12_existing_account_close_hides_identity_and_blocks_delivery(): void
    {
        $owner = $this->person('deleting_member');
        $other = $this->person('active_member');
        $topic = $this->as($owner)->createTopic(['body' => 'The discussion remains public.']);
        $this->as($other)->reply($topic,'A reply arrived right before closure.', $topic['post_id']);
        $this->as($owner)->post('/account/close', ['password' => self::PASSWORD,'confirm' => 'yes'])->assertRedirect();
        $this->assertNotNull($owner->fresh()->closed_at);
        app(ForumInbox::class)->maintain();
        $this->assertDatabaseMissing('forum_notifications', ['recipient_id' => $owner->id]);
        $this->get(self::F.'/u/deleting_member')->assertNotFound();
        $this->followingRedirects()->get(self::F.'/post/'.$topic['post_id'])->assertOk()
            ->assertSee('The discussion remains public.')->assertSee('Удалённый участник')->assertDontSee('deleting_member');
    }

    public function test_f12_additive_migrations_and_local_rollback_preserve_portal(): void
    {
        $person = $this->person('migration_fixture');
        config(['online.features.forum' => false, 'online.features.forum_write' => false]);
        $before = $this->getJson('/api/v1/capabilities')->assertOk()->json();
        $postForum = DB::table('migrations')->where('migration', '>=', '2026_12_04_000001_create_forum')->count();
        $this->assertSame(0, Artisan::call('migrate:rollback', ['--step' => $postForum, '--force' => true]));
        $this->assertFalse(Schema::hasTable('forum_topics'));
        $this->assertDatabaseHas('users', ['id' => $person->id]);
        $this->get('/en')->assertOk();
        $this->assertSame(0, Artisan::call('migrate', ['--force' => true]));
        app(ForumCatalog::class)->initialize();
        $this->assertDatabaseCount('forum_categories', 7);
        $this->assertDatabaseHas('users', ['id' => $person->id]);
        $this->assertSame($before, $this->getJson('/api/v1/capabilities')->assertOk()->json());
    }

    private function person(string $handle, string $role = 'player', bool $verified = true, ?string $scope = null): User
    {
        $user = User::create(['name' => $handle,'email' => $handle.'@example.test','password' => self::PASSWORD]);
        $user->forceFill(['role' => $role,'email_verified_at' => $verified ? now() : null,
            'totp_secret' => $role === 'player' ? null : (new Google2FA)->generateSecretKey()])->save();
        DB::table('forum_profiles')->insert(['user_id' => $user->id,'handle' => $handle,'display_name' => ucfirst($handle)]);
        DB::table('forum_rules_acceptances')->insert(['user_id' => $user->id,'version' => 1]);
        if ($scope) {
            DB::table('forum_staff_grants')->insert(['user_id' => $user->id,'category' => $scope === 'global' ? null : $scope]);
        }
        return $user;
    }

    private function as(User $user): self
    {
        $this->app['session']->forget(['account_epoch','editorial_epoch']);
        return $this->actingAs($user, 'web')->withSession([
            $user->role === 'player' ? 'account_epoch' : 'editorial_epoch' => (int) $user->session_epoch,
        ]);
    }

    private function guest(): self
    {
        $this->app['session']->forget(['account_epoch','editorial_epoch']);
        Auth::guard('web')->logout();
        return $this;
    }

    private function topicInput(array $values = []): array
    {
        return $values + ['operation' => (string) Str::uuid(),'category' => 'help','kind' => 'topic','language' => 'en',
            'title' => 'A question about freight routes','body' => 'A detailed question about freight routes.'];
    }

    private function createTopic(array $values = []): array
    {
        return $this->postJson(self::F.'/topics', $this->topicInput($values))->assertOk()->json();
    }

    private function createPoll(array $values = []): array
    {
        return $this->createTopic($values + ['category' => 'ideas','kind' => 'poll','question' => 'What should we build first?',
            'options' => ['Rail connection','Road connection'],'duration' => 2]);
    }

    private function reply(array $topic, string $body, ?int $parent = null): int
    {
        return $this->postJson(self::F.'/t/'.$topic['topic_id'].'/posts', [
            'operation' => (string) Str::uuid(),'body' => $body,'reply_to' => $parent,
        ])->assertOk()->json('post_id');
    }
}
