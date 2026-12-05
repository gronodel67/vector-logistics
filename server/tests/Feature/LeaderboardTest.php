<?php

namespace Tests\Feature;

use App\Leaderboard\Attempts;
use App\Leaderboard\Leaderboard;
use App\Models\User;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;
use Tests\TestCase;

final class LeaderboardTest extends TestCase
{
    protected function setUp(): void
    {
        parent::setUp();
        config(['online.features.accounts' => true, 'online.features.social' => true,
            'online.features.statistics' => true, 'online.features.leaderboard' => true]);
    }

    public function test_top_boundaries_friends_and_global_use_the_same_order(): void
    {
        [$viewer, $viewerProfile] = $this->player('viewer', 101);
        $this->entry($viewer, $viewerProfile);
        $now = now();
        for ($i = 1; $i <= 100; $i++) {
            $handle = sprintf('board_%03d', $i);
            $user = DB::table('users')->insertGetId(['name' => $handle, 'email' => "$handle@example.test",
                'password' => 'unused', 'email_verified_at' => $now]);
            $profile = sprintf('00000000-0000-4000-8000-%012d', $i);
            DB::table('profiles')->insert(['id' => $profile, 'user_id' => $user, 'handle' => $handle,
                'display_name' => $handle, 'profile_visibility' => 'players', 'statistics_visibility' => 'players']);
            DB::table('consents')->insert(['user_id' => $user, 'purpose' => 'leaderboard', 'version' => 1,
                'granted' => true, 'changed_at' => $now]);
            $this->entry($user, $profile);
            if ($i === 100) $neighbor = $user;
        }
        $this->token($viewer);
        $top = '/api/v1/leaderboard?view=top';
        $first = $this->getJson($top)->assertOk()->assertJsonCount(20, 'rows')
            ->assertJsonPath('rows.0.globalRank', 1)->assertJsonPath('rows.0.handle', 'board_001')
            ->assertJsonPath('totalRanked', 101)->assertJsonPath('me.globalRank', 101);
        $cursor = $first->json('nextCursor');
        $last = $first;
        for ($i = 0; $i < 4; $i++) {
            $last = $this->getJson($top.'&cursor='.$last->json('nextCursor'))->assertOk();
        }
        $last->assertJsonPath('rows.19.globalRank', 100)->assertJsonPath('nextCursor', null);
        foreach ([$viewer, DB::table('profiles')->where('handle', 'board_021')->value('user_id')] as $user) {
            app(Leaderboard::class)->guestConsent($user, true);
        }
        $guest = app(Leaderboard::class)->guestTop('normal', null);
        $this->assertSame([], $guest['rows']);
        $page = app(Leaderboard::class)->guestTop('normal', $guest['nextCursor']);
        $this->assertSame(['board_021'], array_column($page['rows'], 'displayName'));
        $this->assertSame(21, $page['rows'][0]['globalRank']);
        $this->assertNull($page['nextCursor']);
        DB::table('friendships')->insert(['low_id' => min($viewer, $neighbor), 'high_id' => max($viewer, $neighbor),
            'initiator_id' => $neighbor, 'state' => 'accepted', 'requested_at' => now(), 'changed_at' => now()]);
        $this->getJson('/api/v1/leaderboard?view=friends')->assertOk()->assertJsonPath('rows.0.friendsRank', 1)
            ->assertJsonPath('rows.0.globalRank', 100)->assertJsonPath('rows.1.friendsRank', 2);
        DB::table('blocks')->insert(['blocker_id' => $neighbor, 'blocked_id' => $viewer, 'created_at' => now()]);
        $this->getJson($top.'&cursor='.$cursor)->assertConflict()->assertJsonPath('error.code', 'cursor_stale')
            ->assertJsonPath('error.details.page.rows.0.globalRank', 1);
        $this->getJson('/api/v1/leaderboard?view=global')->assertOk()->assertJsonCount(6, 'rows')
            ->assertJsonPath('rows.0.globalRank', 95)->assertJsonPath('rows.4.globalRank', 99)
            ->assertJsonPath('rows.5.globalRank', 101)->assertJsonPath('totalRanked', 101);
        $this->getJson('/api/v1/leaderboard?difficulty=hard')->assertOk()->assertJsonPath('totalRanked', 0)
            ->assertJsonPath('me.globalRank', null);

        $firstPage = DB::table('profiles')->where('handle', 'like', 'board_%')->orderBy('id')->limit(20)->pluck('user_id');
        DB::table('blocks')->insert($firstPage->map(fn (int $blocked) => [
            'blocker_id' => $viewer, 'blocked_id' => $blocked, 'created_at' => $now,
        ])->all());
        $hidden = $this->getJson($top)->assertOk()->assertJsonCount(0, 'rows')->assertJsonPath('me.globalRank', 101);
        $this->getJson($top.'&cursor='.$hidden->json('nextCursor'))->assertOk()->assertJsonPath('rows.0.globalRank', 21);
        DB::table('leaderboard_entries')->where(['board_id' => 'm4-rival-normal-v1', 'user_id' => $viewer])
            ->update(['best_ticks' => 21109]);
        $this->getJson($top.'&cursor='.$hidden->json('nextCursor'))->assertConflict()
            ->assertJsonPath('error.details.page.me.globalRank', 1)->assertJsonPath('error.details.page.rows.0.handle', 'viewer');
    }

    public function test_visibility_consent_portal_and_disabled_flag(): void
    {
        [$owner, $profile] = $this->player('operator');
        [$viewer] = $this->player('observer');
        $this->entry($owner, $profile);
        $this->get('/en/leaderboard?view=friends&difficulty=easy')->assertOk()->assertSee('Sign in')->assertDontSee('operator');
        $this->token($viewer);
        $path = '/api/v1/leaderboard/players/'.$profile;
        $this->getJson($path)->assertOk()->assertJsonPath('player.globalRank', 1)
            ->assertJsonPath('metrics.deliveriesByProduct.Furniture', 5)->assertJsonPath('metrics.deliveryRevenue', 700);
        $this->getJson('/api/v1/leaderboard/challenges')->assertOk()->assertJsonCount(6, 'challenges');
        $this->getJson('/api/v1/me/leaderboard/participation')->assertOk()->assertJsonPath('enabled', true);
        $avatarKey = (string) Str::uuid();
        $image = imagecreatetruecolor(256, 256);
        ob_start();
        imagewebp($image);
        $thumbnail = ob_get_clean();
        DB::table('profiles')->where('id', $profile)->update(['avatar_key' => $avatarKey]);
        DB::table('profile_avatars')->insert(['user_id' => $owner, 'webp' => base64_encode($thumbnail)]);
        $avatar = '/api/v1/leaderboard/avatars/'.$profile.'/'.$avatarKey;
        $png = $this->get($avatar)->assertOk()->assertHeader('Content-Type', 'image/png')->getContent();
        $this->assertSame([128, 128], array_slice(getimagesizefromstring($png), 0, 2));
        $newAvatarKey = (string) Str::uuid();
        DB::table('profiles')->where('id', $profile)->update(['avatar_key' => $newAvatarKey]);
        $this->get($avatar)->assertNotFound();
        $avatar = '/api/v1/leaderboard/avatars/'.$profile.'/'.$newAvatarKey;
        $this->get($avatar)->assertOk();
        foreach ([[$owner, $viewer], [$viewer, $owner]] as [$blocker, $blocked]) {
            DB::table('blocks')->insert(['blocker_id' => $blocker, 'blocked_id' => $blocked, 'created_at' => now()]);
            $this->getJson($path)->assertNotFound();
            $this->get($avatar)->assertNotFound();
            $this->getJson('/api/v1/leaderboard')->assertOk()->assertJsonCount(0, 'rows')->assertJsonPath('totalRanked', 1);
            DB::table('blocks')->where(['blocker_id' => $blocker, 'blocked_id' => $blocked])->delete();
        }
        $this->actingAs(User::findOrFail($viewer), 'web')->withSession(['account_epoch' => 0]);
        $this->get('/en/leaderboard')->assertOk()->assertSee('operator');
        $this->get('/en/leaderboard/players/operator')->assertOk()->assertSee('Delivery revenue');
        app(Attempts::class)->consent($owner, false);
        $this->getJson($path)->assertOk()->assertJsonPath('metrics', null);
        $this->getJson('/api/v1/leaderboard')->assertOk()->assertJsonPath('totalRanked', 0);
        app(Attempts::class)->consent($owner, true);
        $this->getJson('/api/v1/leaderboard')->assertOk()->assertJsonPath('totalRanked', 1);
        User::whereKey($viewer)->update(['email_verified_at' => null]);
        $this->token($viewer);
        $this->getJson($path)->assertForbidden();
        $this->get($avatar)->assertForbidden();
        User::whereKey($viewer)->update(['email_verified_at' => now()]);
        $this->token($viewer);
        DB::table('profiles')->where('id', $profile)->update(['profile_visibility' => 'private']);
        $this->getJson($path)->assertNotFound();
        $this->getJson($avatar)->assertNotFound();
        $this->actingAs(User::findOrFail($viewer), 'web')->withSession(['account_epoch' => 0]);
        $this->get('/en/leaderboard/players/operator')->assertNotFound();
        $this->token($viewer);
        DB::table('profiles')->where('id', $profile)->update(['profile_visibility' => 'players']);
        User::whereKey($owner)->update(['closed_at' => now()]);
        $this->getJson($path)->assertNotFound();
        $this->getJson($avatar)->assertNotFound();
        $this->getJson('/api/v1/leaderboard')->assertOk()->assertJsonPath('totalRanked', 0);
        config(['online.features.leaderboard' => false]);
        $this->getJson('/api/v1/leaderboard')->assertServiceUnavailable()->assertJsonPath('error.code', 'feature_unavailable');
        $this->get('/en/leaderboard')->assertOk()->assertSee('Leaderboard unavailable')->assertDontSee('operator');
        $this->getJson('/api/v1/capabilities')->assertOk()->assertJsonPath('features.leaderboard', false);
    }

    public function test_owned_replay_verification_and_idempotence(): void
    {
        [$owner, $profile] = $this->player('driver');
        [$other] = $this->player('dispatcher');
        $this->token($owner);
        $base = '/api/v1/me/leaderboard/attempts';
        $challenge = 'm4-rival-easy-v1-furniture-1';
        $issued = $this->postJson($base, ['challengeId' => $challenge])->assertCreated()
            ->assertJsonPath('configuration.ruleset', 'm4.1')->assertJsonPath('configuration.seed', 31)->json();
        $this->postJson($base, ['challengeId' => $challenge])->assertConflict()->assertJsonPath('error.code', 'attempt_conflict');
        $path = $base.'/'.$issued['attemptId'].'/replay';
        $key = (string) Str::uuid();
        $this->token($other);
        $this->getJson($base.'/'.$issued['attemptId'])->assertNotFound();
        $this->upload($path, '{}', $key)->assertNotFound();
        $this->token($owner);
        $this->upload($path, '{}', $key)->assertServiceUnavailable()->assertJsonPath('error.code', 'worker_unavailable');
        $worker = getenv('VL_LEADERBOARD_TEST_WORKER');
        $fixture = getenv('VL_LEADERBOARD_TEST_FIXTURES');
        if ($worker && $fixture) {
            config(['online.leaderboard_worker' => $worker]);
            $body = file_get_contents($fixture.'/'.$challenge.'.json');
            $this->upload($path, $body, $key)->assertAccepted()->assertJsonPath('state', 'queued');
            $this->upload($path, $body, $key)->assertAccepted();
            $this->upload($path, '{}', $key)->assertConflict()->assertJsonPath('error.code', 'replay_conflict');
            $this->assertTrue(app(Attempts::class)->work());
            $this->getJson($base.'/'.$issued['attemptId'])->assertOk()->assertJsonPath('state', 'verified_win')
                ->assertJsonPath('result.terminalTick', 22566);
            $this->upload($path, $body, $key)->assertOk()->assertJsonPath('state', 'verified_win');
            $this->getJson('/api/v1/leaderboard/players/'.$profile.'?difficulty=easy')->assertOk()
                ->assertJsonPath('player.globalRank', 1)->assertJsonPath('metrics.wins', 1);
            $this->assertDatabaseCount('leaderboard_replays', 0);
            $next = $this->postJson($base, ['challengeId' => $challenge])->assertCreated()->json('attemptId');
            $this->upload($base.'/'.$next.'/replay', str_replace('"Seed":31', '"Seed":32', $body), (string) Str::uuid())->assertAccepted();
            $this->assertTrue(app(Attempts::class)->work());
            $this->getJson($base.'/'.$next)->assertOk()->assertJsonPath('state', 'rejected');
        }
        $this->putJson('/api/v1/me/leaderboard/participation', ['enabled' => false, 'consentVersion' => 1])
            ->assertOk()->assertJsonPath('enabled', false);
        $this->postJson($base, ['challengeId' => $challenge])->assertForbidden();
    }

    public function test_guest_sees_only_explicitly_published_top_rows(): void
    {
        [$owner, $profile] = $this->player('guest_sample');
        [$other, $otherProfile] = $this->player('members_only', 1);
        $this->entry($owner, $profile);
        $this->entry($other, $otherProfile);
        DB::table('profiles')->where('id', $profile)->update(['display_name' => 'Public Sample']);
        $path = '/en/leaderboard';
        $this->get($path)->assertOk()->assertSee('header-leaderboard')->assertSee('M3 20v-6h6v6')
            ->assertDontSee('Public Sample')->assertDontSee('members_only');
        $this->post($path.'/guest-visibility', ['enabled' => '1'])->assertRedirect('/account/login');

        $this->actingAs(User::findOrFail($owner), 'web')->withSession(['account_epoch' => 0]);
        $this->get($path)->assertOk()->assertSee('Share with visitors');
        $this->post($path.'/guest-visibility', ['enabled' => '1'])->assertRedirect($path.'?difficulty=normal&view=top&section=ranked#participation');
        $this->get($path)->assertOk()->assertSee('Hide from visitors');
        app('auth')->forgetGuards();

        $this->get($path)->assertOk()->assertSee('Public Sample')->assertSee('35.2 d')
            ->assertDontSee($profile)->assertDontSee('guest_sample')->assertDontSee('members_only');
        $this->get($path.'?view=friends')->assertOk()->assertSee('Sign in')->assertDontSee('Public Sample');
        $this->get($path.'/players/guest_sample')->assertOk()->assertSee('Sign in')->assertDontSee('Public Sample');
        DB::table('profiles')->where('id', $profile)->update(['statistics_visibility' => 'friends']);
        $this->get($path)->assertOk()->assertDontSee('Public Sample');
        DB::table('profiles')->where('id', $profile)->update(['statistics_visibility' => 'players']);
        $this->get($path)->assertOk()->assertSee('Public Sample');
        app(Leaderboard::class)->guestConsent($owner, false);
        $this->get($path)->assertOk()->assertDontSee('Public Sample');
        app(Leaderboard::class)->guestConsent($owner, true);
        app(Attempts::class)->consent($owner, false);
        $this->get($path)->assertOk()->assertDontSee('Public Sample');
        app(Attempts::class)->consent($owner, true);
        $this->get($path)->assertOk()->assertDontSee('Public Sample');
    }

    public function test_expired_permits_size_limit_and_retry_after_worker_failure(): void
    {
        [$owner] = $this->player('retry_driver');
        $this->token($owner);
        $base = '/api/v1/me/leaderboard/attempts';
        $input = ['challengeId' => 'm4-rival-easy-v1-furniture-1'];
        $attempt = $this->postJson($base, $input)->assertCreated()->json('attemptId');
        $key = (string) Str::uuid();
        $this->upload($base.'/'.$attempt.'/replay', str_repeat('x', Attempts::MAX_BYTES + 1), $key)
            ->assertStatus(413)->assertJsonPath('error.code', 'size_limit');
        DB::table('leaderboard_attempts')->where('id', $attempt)->update(['expires_at' => now()->subSecond()]);
        $this->upload($base.'/'.$attempt.'/replay', '{}', $key)->assertGone()->assertJsonPath('error.code', 'attempt_expired');
        $this->getJson($base.'/'.$attempt)->assertOk()->assertJsonPath('state', 'expired');

        $worker = '/bin/false';
        if (! is_executable($worker)) return;
        config(['online.leaderboard_worker' => $worker]);
        $attempt = $this->postJson($base, $input)->assertCreated()->json('attemptId');
        $path = $base.'/'.$attempt.'/replay';
        $this->upload($path, '{}', $key)->assertAccepted();
        $this->assertTrue(app(Attempts::class)->work());
        $this->getJson($base.'/'.$attempt)->assertOk()->assertJsonPath('state', 'queued');
        $this->assertTrue(app(Attempts::class)->work());
        $this->getJson($base.'/'.$attempt)->assertOk()->assertJsonPath('state', 'retryable');
        $this->upload($path, '[]', $key)->assertConflict()->assertJsonPath('error.code', 'replay_conflict');
        $this->upload($path, '{}', $key)->assertAccepted()->assertJsonPath('state', 'queued');
        app(Attempts::class)->consent($owner, false);
        $this->getJson($base.'/'.$attempt)->assertOk()->assertJsonPath('state', 'revoked');
        $this->assertDatabaseCount('leaderboard_replays', 0);
    }

    public function test_moderator_can_ban_an_account_from_all_boards_and_lift_the_ban(): void
    {
        [$owner, $profile] = $this->player('ranked_driver');
        [$observer, $observerProfile] = $this->player('observer');
        $this->entry($owner, $profile);
        $this->entry($observer, $observerProfile);
        foreach (['easy', 'hard'] as $level) {
            DB::table('leaderboard_entries')->insert(['board_id' => "m4-rival-$level-v1", 'user_id' => $owner,
                'public_profile_id' => $profile, 'wins' => 1, 'best_ticks' => 24000,
                'machine_parts' => 5, 'furniture' => 0, 'industrial_chemicals' => 0, 'revenue' => 700]);
        }
        DB::table('friendships')->insert(['low_id' => $owner, 'high_id' => $observer, 'initiator_id' => $owner,
            'state' => 'accepted', 'requested_at' => now(), 'changed_at' => now()]);
        app(Leaderboard::class)->guestConsent($owner, true);
        $base = '/api/v1/me/leaderboard/attempts';
        $input = ['challengeId' => 'm4-rival-easy-v1-furniture-1'];
        $this->token($owner);
        $attempt = $this->postJson($base, $input)->assertCreated()->json('attemptId');
        DB::table('leaderboard_attempts')->where('id', $attempt)->update(['state' => 'queued']);
        DB::table('leaderboard_replays')->insert(['attempt_id' => $attempt, 'encoded' => base64_encode('{}')]);

        $adminPath = '/admin/leaderboard';
        $decision = ['action' => 'ban', 'reason' => 'Fixture cheating incident'];
        app('auth')->forgetGuards();
        $this->get($adminPath)->assertRedirect('/admin/login');
        $this->actingAs(User::findOrFail($observer), 'web')->withSession(['editorial_epoch' => 0]);
        $this->post($adminPath.'/'.$profile, $decision)->assertForbidden();
        $moderator = User::create(['name' => 'Mod', 'email' => 'moderator@example.test', 'password' => 'test-only passphrase']);
        $moderator->forceFill(['role' => 'moderator', 'email_verified_at' => now()])->save();
        $this->actingAs($moderator, 'web')->withSession(['editorial_epoch' => 0]);
        $this->get($adminPath.'?handle=ranked_driver&lang=en')->assertOk()->assertSee('Ban from rankings');
        $this->post($adminPath.'/'.$profile, $decision)->assertStatus(303);
        $this->post($adminPath.'/'.$profile, $decision)->assertStatus(303);
        $this->assertDatabaseCount('leaderboard_bans', 1);
        $this->get($adminPath.'?lang=en')->assertOk()->assertSee('Lift ban')->assertSee($decision['reason']);
        $this->assertDatabaseCount('leaderboard_replays', 0);
        $this->assertDatabaseHas('leaderboard_attempts', ['id' => $attempt, 'state' => 'revoked', 'reason' => 'leaderboard_banned']);

        $this->token($observer);
        foreach (['easy', 'normal', 'hard'] as $level) {
            $this->getJson('/api/v1/leaderboard?difficulty='.$level)->assertOk()->assertJsonMissing(['profileId' => $profile]);
        }
        $this->getJson('/api/v1/leaderboard?view=global')->assertOk()->assertJsonMissing(['profileId' => $profile]);
        $this->getJson('/api/v1/leaderboard?view=friends')->assertOk()->assertJsonMissing(['profileId' => $profile]);
        $this->getJson('/api/v1/leaderboard?view=friends&section=unranked')->assertOk()->assertJsonCount(0, 'rows');
        $this->getJson('/api/v1/leaderboard/players/'.$profile)->assertOk()->assertJsonPath('metrics', null);
        $this->get('/en/leaderboard')->assertOk()->assertDontSee('ranked_driver');
        $this->token($owner);
        $this->getJson('/api/v1/leaderboard')->assertOk()->assertJsonPath('me.state', 'banned')->assertJsonPath('me.metrics', null);
        $this->getJson('/api/v1/leaderboard/challenges')->assertOk()->assertJsonPath('participation.state', 'banned');
        $this->postJson($base, $input)->assertForbidden()->assertJsonPath('error.code', 'leaderboard_banned');
        $this->upload($base.'/'.$attempt.'/replay', '{}', (string) Str::uuid())->assertForbidden()->assertJsonPath('error.code', 'leaderboard_banned');
        $this->getJson('/api/v1/me')->assertOk();

        $this->actingAs($moderator, 'web')->withSession(['editorial_epoch' => 0]);
        $this->post($adminPath.'/'.$profile, ['action' => 'lift', 'reason' => 'Fixture appeal accepted'])->assertStatus(303);
        $this->assertDatabaseHas('leaderboard_bans', ['user_id' => $owner, 'lifted_by' => $moderator->id]);
        $this->token($owner);
        $this->getJson('/api/v1/leaderboard')->assertOk()->assertJsonPath('me.state', 'ranked');
        $this->getJson($base.'/'.$attempt)->assertOk()->assertJsonPath('state', 'revoked');
        $this->postJson($base, $input)->assertCreated();
        $this->get('/en/leaderboard')->assertOk()->assertSee('ranked_driver');
    }

    public function test_fastest_win_replaces_one_contribution_and_moderation_recalculates(): void
    {
        [$owner, $profile] = $this->player('foundry');
        $catalog = DB::table('leaderboard_challenges')->where('board_id', 'm4-rival-normal-v1')
            ->whereIn('product', ['MachineParts', 'Furniture'])->orderBy('product')->limit(4)->get()->unique('product')->values();
        $win = function ($challenge, int $tick, int $delivered, int $revenue) use ($owner): string {
            $id = (string) Str::uuid();
            DB::table('leaderboard_attempts')->insert(['id' => $id, 'user_id' => $owner, 'challenge_id' => $challenge->id,
                'config_hash' => $challenge->config_hash, 'state' => 'verified_win', 'consent_version' => 1,
                'issued_at' => now()->subHour(), 'expires_at' => now()->addDays(7), 'accepted_at' => now()]);
            DB::table('leaderboard_verified_runs')->insert(['attempt_id' => $id, 'won' => true, 'terminal_tick' => $tick,
                'product' => $challenge->product, 'delivered' => $delivered, 'revenue' => $revenue,
                'final_hash' => str_repeat('a', 64), 'validator' => 'test', 'verified_at' => now()]);

            return $id;
        };
        $win($catalog[0], 21110, 30, 200);
        $win($catalog[1], 23000, 50, 400);
        $improved = $win($catalog[0], 20700, 20, 100);
        app(Leaderboard::class)->recalculate('m4-rival-normal-v1', $owner);
        $this->token($owner);
        $url = '/api/v1/leaderboard/players/'.$profile;
        $this->getJson($url)->assertOk()->assertJsonPath('metrics.wins', 2)->assertJsonPath('metrics.bestTicks', 20700)
            ->assertJsonPath('metrics.deliveredUnits', 70)->assertJsonPath('metrics.deliveryRevenue', 500);
        $operator = User::create(['name' => 'Moderator', 'email' => 'moderator@example.test', 'password' => 'test-only passphrase']);
        $operator->forceFill(['role' => 'moderator', 'email_verified_at' => now()])->save();
        app(Attempts::class)->decide($operator, $improved, false, 'Fixture withdrawal');
        $this->getJson($url)->assertOk()->assertJsonPath('metrics.wins', 2)->assertJsonPath('metrics.bestTicks', 21110)
            ->assertJsonPath('metrics.deliveredUnits', 80)->assertJsonPath('metrics.deliveryRevenue', 600);
        app(Attempts::class)->decide($operator, $improved, true, 'Fixture restoration');
        $this->getJson($url)->assertOk()->assertJsonPath('metrics.deliveredUnits', 70);
        $this->assertDatabaseCount('leaderboard_decisions', 2);
    }

    private function upload(string $path, string $body, string $key)
    {
        return $this->call('PUT', $path, [], [], [], [
            'CONTENT_TYPE' => 'application/octet-stream', 'HTTP_ACCEPT' => 'application/json',
            'HTTP_IDEMPOTENCY_KEY' => $key, 'HTTP_X_CONTENT_SHA256' => hash('sha256', $body),
        ] + $this->transformHeadersToServerVars($this->defaultHeaders), $body);
    }

    private function player(string $handle, ?int $order = null): array
    {
        $user = User::create(['name' => $handle, 'email' => "$handle@example.test", 'password' => 'test-only passphrase']);
        $user->forceFill(['email_verified_at' => now()])->save();
        $id = $order === null ? (string) Str::uuid() : sprintf('00000000-0000-4000-8000-%012d', $order);
        DB::table('profiles')->insert(['id' => $id, 'user_id' => $user->id, 'handle' => $handle,
            'display_name' => $handle, 'profile_visibility' => 'players', 'statistics_visibility' => 'players']);
        app(Attempts::class)->consent($user->id, true);

        return [$user->id, $id];
    }

    private function entry(int $user, string $profile): void
    {
        DB::table('leaderboard_entries')->insert(['board_id' => 'm4-rival-normal-v1', 'user_id' => $user, 'public_profile_id' => $profile,
            'wins' => 2, 'best_ticks' => 21110, 'machine_parts' => 3, 'furniture' => 5, 'industrial_chemicals' => 0, 'revenue' => 700]);
    }

    private function token(int $id): void
    {
        app('auth')->forgetGuards();
        $this->withToken(User::findOrFail($id)->createToken('test', ['game'])->plainTextToken);
    }
}
