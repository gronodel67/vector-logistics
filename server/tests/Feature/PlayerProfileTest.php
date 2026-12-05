<?php

namespace Tests\Feature;

use App\Accounts\AccountService;
use App\Models\User;
use Illuminate\Http\UploadedFile;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Queue;
use Tests\TestCase;

final class PlayerProfileTest extends TestCase
{
    protected function setUp(): void
    {
        parent::setUp();
        config(['online.features.accounts' => true, 'online.features.social' => true]);
        Queue::fake();
    }

    public function test_web_registration_is_open_and_keeps_email_verification(): void
    {
        $this->get('/account/register')->assertOk()->assertDontSee('name="invite"', false)
            ->assertSee('data-password-strength', false);
        $this->post('/account/register', [
            'email' => 'new_player@example.test', 'handle' => 'new_player', 'displayName' => 'New Player',
            'password' => 'a long test passphrase',
        ])->assertRedirect('/account/login');
        $this->assertDatabaseHas('users', ['email' => 'new_player@example.test', 'email_verified_at' => null]);
    }

    public function test_avatar_details_and_explicit_birthday_visibility(): void
    {
        $owner = $this->person('avatar_owner');
        $viewer = $this->person('avatar_viewer');
        $this->as($owner)->post('/account/profile/details', [
            'about' => "Rail networks\nSteel production", 'birth_date' => '1990-05-04',
            'website' => 'https://example.test/rail',
        ])->assertRedirect('/account#profile-details');
        $this->post('/account/profile/details', [
            'website' => 'https://user:pass@example.test', 'birth_date' => '3000-01-01',
        ])->assertSessionHasErrors('birth_date');
        $this->post('/account/profile/details', ['website' => 'https://user:pass@example.test'])
            ->assertSessionHasErrors('website');
        $this->post('/account/profile/avatar', ['avatar' => UploadedFile::fake()->image('tiny.png', 32, 32)])
            ->assertSessionHasErrors('avatar');
        $this->post('/account/profile/avatar', ['avatar' => UploadedFile::fake()->image('portrait.png', 160, 96)])
            ->assertRedirect('/account#avatar');
        $key = DB::table('profiles')->where('user_id', $owner->id)->value('avatar_key');
        $url = '/avatars/'.$key;
        $response = $this->get($url)->assertOk()->assertHeader('Content-Type', 'image/webp');
        $this->assertSame([256, 256, IMAGETYPE_WEBP], array_slice(getimagesizefromstring($response->getContent()), 0, 3));
        $this->get('/account')->assertOk()->assertSee($url)->assertSee('type="date"', false);
        DB::table('profiles')->where('user_id', $owner->id)->update(['profile_visibility' => 'players']);
        $this->as($viewer)->get('/account/portal/profile/avatar_owner')->assertOk()->assertSee($url)
            ->assertSee('Rail networks')->assertSee('https://example.test/rail')->assertDontSee('1990-05-04');
        $this->as($owner)->post('/account/profile/details', ['birth_date' => '1990-05-04', 'show_birth_date' => '1']);
        $this->as($viewer)->get('/account/portal/profile/avatar_owner')->assertOk()->assertSee('1990-05-04');
        $this->as($owner)->post('/account/profile/avatar', ['avatar' => UploadedFile::fake()->image('replacement.jpg', 96, 160)])
            ->assertRedirect('/account#avatar');
        $this->get($url)->assertNotFound();
        $newKey = DB::table('profiles')->where('user_id', $owner->id)->value('avatar_key');
        $this->delete('/account/profile/avatar')->assertRedirect('/account#avatar');
        $this->get('/avatars/'.$newKey)->assertNotFound();
    }

    public function test_revocation_is_owned_and_all_devices_include_game_tokens(): void
    {
        $owner = $this->person('device_owner');
        $other = $this->person('device_other');
        $addSession = static fn (string $id, User $user) => DB::table('sessions')->insert([
            'id' => $id, 'user_id' => $user->id, 'payload' => '', 'last_activity' => now()->timestamp,
            'user_agent' => 'Mozilla Firefox Linux',
        ]);
        $addSession('reachable_owner_session', $owner);
        $addSession('foreign_session', $other);
        $ownerHash = hash('sha256', 'reachable_owner_session');
        $foreignHash = hash('sha256', 'foreign_session');
        $this->as($owner)->get('/account')->assertOk()->assertSee('Firefox · Linux')
            ->assertSee($ownerHash)->assertDontSee('reachable_owner_session')->assertDontSee($foreignHash);
        $this->post('/account/sessions/browser/'.$foreignHash)->assertNotFound();
        $this->post('/account/sessions/browser/'.$ownerHash)->assertRedirect('/account#sessions');
        $this->assertDatabaseMissing('sessions', ['id' => 'reachable_owner_session']);
        $this->assertDatabaseHas('revoked_browser_sessions', ['session_hash' => $ownerHash]);
        $addSession('reachable_owner_session', $owner);
        $this->get('/account')->assertOk()->assertDontSee($ownerHash);
        $token = app(AccountService::class)->signIn($owner, 'Test player')['token'];
        $this->post('/account/sessions/all', ['confirm' => '1'])->assertRedirect('/account/login?lang=ru');
        $this->assertDatabaseMissing('sessions', ['id' => 'reachable_owner_session']);
        $this->assertDatabaseHas('sessions', ['id' => 'foreign_session']);
        $this->withToken($token)->getJson('/api/v1/me')->assertUnauthorized();
        $this->assertEquals(1, $owner->fresh()->session_epoch);
    }

    private function person(string $handle): User
    {
        $user = app(AccountService::class)->create([
            'email' => $handle.'@example.test', 'handle' => $handle, 'displayName' => $handle,
            'password' => 'a long test passphrase',
        ]);
        $user->forceFill(['email_verified_at' => now()])->save();
        return $user;
    }

    private function as(User $user): self
    {
        return $this->actingAs($user, 'web')->withSession(['account_epoch' => (int) $user->session_epoch]);
    }
}
