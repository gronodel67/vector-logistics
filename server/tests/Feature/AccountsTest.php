<?php

namespace Tests\Feature;

use App\Accounts\AccountService;
use App\Models\User;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Mail;
use Tests\TestCase;

final class AccountsTest extends TestCase
{
    protected function setUp(): void
    {
        parent::setUp();
        config(['online.features.accounts' => true, 'online.features.social' => true,
            'mail.from.address' => 'sender@example.test', 'app.url' => 'https://localhost']);
    }

    public function test_smtp_transport_applies_tls_and_timeout(): void
    {
        config(['mail.mailers.smtp.host' => 'smtp.example.test', 'mail.mailers.smtp.scheme' => 'smtp',
            'mail.mailers.smtp.port' => 587, 'mail.mailers.smtp.require_tls' => true, 'mail.mailers.smtp.timeout' => 8.0]);

        $transport = Mail::mailer('smtp')->getSymfonyTransport();
        $this->assertTrue($transport->isTlsRequired());
        $this->assertSame(8.0, $transport->getStream()->getTimeout());
    }

    public function test_account_mail_has_localized_html_and_plain_text_with_the_same_action(): void
    {
        $user = User::create(['name' => 'Mail fixture', 'email' => 'mail@example.test', 'password' => 'a long test passphrase']);
        $cases = [
            ['ru', 'verify', 'Подтверждение почты', 'Подтвердить почту', '24 часа'],
            ['ru', 'reset', 'Восстановление пароля', 'Задать новый пароль', '30 минут'],
            ['en', 'verify', 'Confirm your email', 'Confirm email', '24 hours'],
            ['en', 'reset', 'Reset your password', 'Set a new password', '30 minutes'],
        ];

        foreach ($cases as [$locale, $purpose, $subject, $action, $duration]) {
            app()->setLocale($locale);
            $this->assertTrue(app(AccountService::class)->issue($user, $purpose, first: true));
            $token = $this->consumeMail($subject);
            $message = Mail::getSymfonyTransport()->messages()->last()->getOriginalMessage();
            $link = "https://localhost/account/$purpose?token=$token&locale=$locale";

            $this->assertSame($subject, $message->getSubject());
            $this->assertSame($user->email, $message->getTo()[0]->getAddress());
            $this->assertStringContainsString('Content-Type: multipart/alternative', $message->toString());
            $this->assertStringContainsString('<html lang="'.$locale.'">', $message->getHtmlBody());
            $this->assertSame(2, substr_count($message->getHtmlBody(), 'href="'.e($link).'"'));
            $this->assertStringContainsString($action, $message->getHtmlBody());
            $this->assertStringContainsString($duration, $message->getHtmlBody());
            $this->assertStringContainsString($action."\n".$link, $message->getTextBody());
            $this->assertStringContainsString($duration, $message->getTextBody());
            $this->assertCount(1, $message->getAttachments());
            $artwork = $message->getAttachments()[0];
            $this->assertSame('jpeg', $artwork->getMediaSubtype());
            $this->assertStringContainsString('src="cid:'.$artwork->getContentId().'"', $message->getHtmlBody());
        }
    }

    public function test_registration_mail_expiry_recovery_export_and_revocation(): void
    {
        $email = 'alpha@example.test';
        $old = 'safe long passphrase';
        $new = 'another long passphrase';
        $this->postJson('/api/v1/auth/register', ['email' => 'ALPHA@example.test', 'handle' => 'Alpha',
            'displayName' => 'Альфа', 'password' => $old, 'role' => 'admin'])->assertCreated();
        $user = User::whereEmail($email)->firstOrFail();
        $this->assertSame('player', $user->role);
        $verification = $this->consumeMail();
        $this->get('/account/verify?token='.$verification)->assertOk();
        $this->travel(25)->hours();
        $this->post('/account/verify', ['token' => $verification])->assertGone();
        $this->postJson('/api/v1/auth/login', ['email' => $email, 'password' => 'wrong', 'device' => 'A'])->assertUnauthorized();
        $game = $this->login($email, $old, 'device A');
        $this->auth($game)->getJson('/api/v1/me')->assertOk()->assertJsonPath('verified', false);
        $this->auth($game)->getJson('/api/v1/profiles/alpha')->assertForbidden()->assertJsonPath('error.code', 'verification_required');
        $this->auth($game)->postJson('/api/v1/auth/verification/resend')->assertAccepted();
        $verification = $this->consumeMail();
        $this->post('/account/verify', ['token' => $verification])->assertOk();
        $this->post('/account/verify', ['token' => $verification])->assertGone();
        $this->auth($game)->getJson('/api/v1/me')->assertOk()->assertJsonPath('verified', true);

        $second = $this->login($email, $old, 'device B');
        $sessions = $this->auth($game)->getJson('/api/v1/me/sessions')->assertOk()->assertJsonCount(2, 'items');
        $this->auth($game)->deleteJson('/api/v1/me/sessions/'.$sessions->json('items.0.id'))->assertNoContent();
        $this->auth($second)->getJson('/api/v1/me')->assertUnauthorized();
        $extra = $this->login($email, $old, 'device C');
        $this->auth($extra)->postJson('/api/v1/auth/logout')->assertNoContent();
        $this->auth($extra)->getJson('/api/v1/me')->assertUnauthorized();
        $this->auth($game)->postJson('/api/v1/me/export')->assertOk()
            ->assertJsonPath('account.email', $email)->assertHeader('Cache-Control', 'no-store, private');

        $this->flushHeaders();
        $this->withHeaders(['Accept-Language' => 'ru']);
        $this->post('/account/login', ['email' => $email, 'password' => $old])->assertRedirect('/account/login/code');
        $this->finishWebLogin($email)->assertRedirect('/account');
        $this->get('/account')->assertOk();
        $this->postJson('/api/v1/auth/password/forgot', ['email' => $email])->assertAccepted()->assertJson(['status' => 'accepted']);
        $this->postJson('/api/v1/auth/password/forgot', ['email' => 'missing@example.test'])->assertAccepted()->assertJson(['status' => 'accepted']);
        $reset = $this->consumeMail('Восстановление пароля');
        $this->post('/account/reset', ['token' => $reset, 'password' => $new, 'password_confirmation' => $new])->assertOk();
        $this->get('/account')->assertRedirect('/account/login');
        $this->auth($game)->getJson('/api/v1/me')->assertUnauthorized();

        $game = $this->login($email, $new, 'device A');
        $this->auth($game)->deleteJson('/api/v1/me', ['password' => $new])->assertNoContent();
        $this->auth($game)->getJson('/api/v1/me')->assertUnauthorized();
        $this->assertNotNull($user->fresh()->closed_at);
        $this->assertDatabaseHas('account_deletions', ['user_id' => $user->id]);
    }

    public function test_social_visibility_cross_requests_and_comment_permissions(): void
    {
        [$alice, $wall] = $this->player('alice');
        [$bob, $bobProfile] = $this->player('bobby');
        [$eve] = $this->player('eve');
        $this->auth($eve)->getJson('/api/v1/profiles/alice')->assertNotFound();
        $this->auth($alice)->patchJson('/api/v1/me/profile', [
            'searchable' => true, 'profileVisibility' => 'friends', 'statisticsVisibility' => 'private', 'commentAccess' => 'friends',
        ])->assertOk();
        $this->auth($bob)->getJson('/api/v1/players?q=%40alice')->assertOk()->assertJsonPath('items.0.handle', 'alice')
            ->assertJsonMissingPath('items.0.bio')->assertJsonMissingPath('items.0.email');

        $created = $this->auth($bob)->postJson('/api/v1/me/friend-requests', ['handle' => 'alice'])->assertCreated();
        $id = $created->json('id');
        $this->auth($alice)->postJson('/api/v1/me/friend-requests', ['handle' => 'bobby'])->assertConflict()
            ->assertJsonPath('error.code', 'friend_request_inbound');
        $this->assertSame(1, DB::table('friendships')->count());
        $this->auth($eve)->postJson("/api/v1/me/friend-requests/$id/accept")->assertNotFound();
        $this->auth($bob)->postJson("/api/v1/me/friend-requests/$id/accept")->assertNotFound();
        $this->auth($alice)->getJson('/api/v1/me/friends?state=inbound')->assertOk()->assertJsonPath('items.0.id', $id);
        $this->auth($alice)->postJson("/api/v1/me/friend-requests/$id/accept")->assertNoContent();
        $this->auth($bob)->getJson('/api/v1/profiles/alice')->assertOk()->assertJsonPath('canSeeStatistics', false);

        $this->auth($alice)->postJson("/api/v1/profiles/$wall/comments", ['body' => 'My wall'])->assertCreated();
        $body = "<b>plain</b>\n[link](https://example.test)";
        $comment = $this->auth($bob)->postJson("/api/v1/profiles/$wall/comments", ['body' => 'Hello'])->assertCreated()->json('id');
        $this->auth($bob)->patchJson("/api/v1/comments/$comment", ['body' => $body])->assertOk()->assertJsonPath('revision', 2);
        $this->auth($eve)->patchJson("/api/v1/comments/$comment", ['body' => 'An unrelated account'])->assertNotFound();
        $this->auth($alice)->getJson("/api/v1/profiles/$wall/comments")->assertOk()->assertJsonPath('items.0.body', $body);
        $this->auth($alice)->postJson("/api/v1/comments/$comment/reports", ['reason' => 'other'])->assertAccepted();
        $this->auth($alice)->patchJson("/api/v1/comments/$comment", ['hidden' => true])->assertOk();
        $this->auth($bob)->getJson("/api/v1/profiles/$wall/comments")->assertOk()->assertJsonCount(1, 'items');
        $this->auth($bob)->patchJson("/api/v1/comments/$comment", ['body' => 'Hidden edit'])->assertNotFound();
        $this->auth($alice)->deleteJson("/api/v1/comments/$comment")->assertNoContent();
        $this->auth($alice)->deleteJson("/api/v1/me/friends/$id")->assertNoContent();
        $this->auth($alice)->postJson('/api/v1/me/blocks', ['handle' => 'bobby'])->assertNoContent();
        $this->auth($bob)->getJson('/api/v1/players?q=alice')->assertOk()->assertJsonCount(0, 'items');
        $this->auth($bob)->postJson('/api/v1/me/friend-requests', ['handle' => 'alice'])->assertNotFound();
        $this->auth($alice)->getJson('/api/v1/me/blocks')->assertOk()->assertJsonPath('items.0.id', $bobProfile);
        $this->auth($alice)->deleteJson('/api/v1/me/blocks/'.$bobProfile)->assertNoContent();
    }

    private function login(string $email, string $password, string $device): string
    {
        $user = app(AccountService::class)->authenticate($email, $password);
        return $this->postJson('/api/v1/auth/login', ['email' => $email, 'password' => $this->gameCode($user), 'device' => $device])
            ->assertOk()->json('token');
    }

    private function auth(string $token): self
    {
        app('auth')->forgetGuards();
        return $this->withToken($token);
    }

    private function consumeMail(string $subject = 'Подтверждение почты'): string
    {
        $this->assertDatabaseHas('jobs', ['queue' => 'system']);
        $mail = $this->systemMail($subject);
        $this->assertSame(1, preg_match('/token=([a-f0-9]{64})/', $mail->getTextBody(), $found));

        return $found[1];
    }

    private function player(string $name): array
    {
        $email = "$name@example.test";
        $password = 'long safe passphrase';
        $this->postJson('/api/v1/auth/register', ['email' => $email, 'handle' => $name, 'displayName' => ucfirst($name),
            'password' => $password])->assertCreated();
        $user = User::whereEmail($email)->firstOrFail();
        $user->forceFill(['email_verified_at' => now()])->save();
        $id = DB::table('profiles')->where('user_id', $user->id)->value('id');

        return [$this->login($email, $password, 'test'), $id];
    }
}
