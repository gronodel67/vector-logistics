<?php

namespace Tests\Feature;

use App\Accounts\SignInDetails;
use App\Models\User;
use Illuminate\Http\UploadedFile;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Hash;
use PragmaRX\Google2FA\Google2FA;
use Symfony\Component\Mime\Email;
use Tests\TestCase;

final class AccountSecurityTest extends TestCase
{
    private const PASSWORD = 'long personal passphrase';

    protected function setUp(): void
    {
        parent::setUp();
        config(['online.features.accounts' => true, 'app.url' => 'https://localhost']);
    }

    public function test_email_code_is_mandatory_and_alert_only_revokes_on_confirmation(): void
    {
        $user = $this->user('sign-in');
        $this->withCredentials();
        $game = $user->createToken('fixture', ['game'], now()->addHour())->plainTextToken;
        $this->withServerVariables(['REMOTE_ADDR' => '8.8.8.8', 'HTTP_USER_AGENT' => 'Mozilla Firefox Linux']);
        $this->start($user);
        $this->get('/account')->assertRedirect('/account/login');
        $this->get('/account/login/code')->assertOk()->assertSee(__('security.email_code'));
        $this->postJson('/account/login/code', ['code' => 'invalid'])->assertUnprocessable();
        $this->finishWebLogin($user->email)->assertRedirect('/account');
        $this->postJson('/account/login/code', ['code' => '000000'])->assertUnprocessable();
        $alert = $this->systemMail('Новый вход в аккаунт', $user->email);
        foreach (['Firefox', 'Linux', 'UTC', \Locale::getDisplayRegion('und-US', 'ru'), 'IP Geolocation by DB-IP'] as $label) {
            $this->assertStringContainsString($label, $alert->getTextBody());
        }
        $this->assertSame('US', SignInDetails::country('8.8.8.8'));
        $this->assertNull(SignInDetails::country('100.98.175.55'));
        $link = $this->url($alert);
        parse_str(parse_url($link, PHP_URL_QUERY), $payload);
        $this->get($link)->assertOk();
        $this->assertDatabaseHas('personal_access_tokens', ['tokenable_id' => $user->id]);
        $this->post('/account/security/sign-out', $payload)->assertRedirect('/account/login');
        $this->post('/account/security/sign-out', $payload)->assertGone();
        $this->withToken($game)->getJson('/api/v1/me')->assertUnauthorized();
        $this->get('/account')->assertRedirect('/account/login');
    }

    public function test_totp_enrollment_downloads_codes_and_recovery_codes_are_single_use(): void
    {
        $user = $this->user('factor');
        $this->start($user);
        $this->finishWebLogin($user->email)->assertRedirect('/account');
        $this->post('/account/security/totp/start', ['password' => self::PASSWORD])->assertRedirect('/account/security');
        $body = $this->get('/account/security')->assertOk()->getContent();
        $this->assertSame(1, preg_match('/data-totp-key>([A-Z2-7]+)</', $body, $setup));
        $totp = new Google2FA;
        $download = $this->post('/account/security/totp/confirm', ['factor' => $totp->getCurrentOtp($setup[1])])
            ->assertOk()->assertHeader('Content-Disposition', 'attachment; filename="vector-logistics-recovery-codes.txt"');
        $this->assertSame(10, preg_match_all('/^([a-f0-9]{4}(?:-[a-f0-9]{4}){2})$/m', $download->getContent(), $codes));
        $this->assertDatabaseCount('account_recovery_codes', 10);
        $this->assertSame($setup[1], $user->fresh()->totp_secret);
        $this->post('/account/logout')->assertRedirect();
        $this->start($user);
        $this->finishWebLogin($user->email, factor: $totp->getCurrentOtp($setup[1]))->assertSessionHasErrors('code');
        $this->finishWebLogin($user->email, factor: $codes[1][0])->assertRedirect('/account');
        $this->assertDatabaseCount('account_recovery_codes', 9);
        $this->post('/account/logout')->assertRedirect();
        $this->start($user);
        $this->finishWebLogin($user->email, factor: $codes[1][0])->assertSessionHasErrors('code');
        $this->finishWebLogin($user->email, factor: $codes[1][1])->assertRedirect('/account');
        $this->assertDatabaseCount('account_recovery_codes', 8);
    }

    public function test_verified_backup_address_can_receive_login_code_and_recover_password(): void
    {
        $user = $this->user('primary');
        $backup = 'backup@example.test';
        $this->start($user);
        $this->finishWebLogin($user->email)->assertRedirect('/account');
        $this->post('/account/security/backup/start', ['password' => self::PASSWORD, 'email' => $backup])->assertRedirect('/account/security');
        $this->assertNull($user->fresh()->recovery_email);
        $message = $this->systemMail('Подтвердите резервную почту', $backup);
        $this->assertSame(1, preg_match('/^([0-9]{6})$/m', $message->getTextBody(), $found));
        $this->post('/account/security/backup/confirm', ['code' => $found[1]])->assertRedirect('/account/security');
        $this->assertSame($backup, $user->fresh()->recovery_email);
        $this->post('/account/logout')->assertRedirect();
        $this->post('/account/forgot', ['email' => $user->email, 'reserve' => 1])->assertRedirect('/account/login');
        $reset = $this->systemMail('Сброс пароля через резервную почту', $backup);
        parse_str(parse_url($this->url($reset), PHP_URL_QUERY), $input);
        $newPassword = 'new long passphrase from recovery';
        $input += ['password' => $newPassword, 'password_confirmation' => $newPassword];
        $this->post('/account/security/backup-reset', $input)->assertRedirect('/account/login');
        $this->post('/account/security/backup-reset', $input)->assertGone();
        $this->assertTrue(Hash::check($newPassword, $user->fresh()->password));
        $this->post('/account/login', ['email' => $user->email, 'password' => $newPassword, 'reserve' => 1])
            ->assertRedirect('/account/login/code');
        $this->finishWebLogin($backup)->assertRedirect('/account');
    }

    public function test_game_password_sends_email_without_issuing_token_and_code_is_not_replayed(): void
    {
        $user = $this->user('game-login');
        $input = ['email' => $user->email, 'password' => self::PASSWORD, 'device' => 'Game fixture'];
        $this->postJson('/api/v1/auth/login', $input)->assertUnauthorized()->assertJsonPath('error.code', 'game_code_required');
        $this->assertSame(0, $user->tokens()->count());
        $mail = $this->systemMail('Код входа в игру', $user->email);
        $this->assertSame(1, preg_match('/^(vl-game-[a-f0-9]{64})$/m', $mail->getTextBody(), $found));
        $input['password'] = $found[1];
        $token = $this->postJson('/api/v1/auth/login', $input)->assertOk()->json('token');
        $this->postJson('/api/v1/auth/login', $input)->assertUnauthorized();
        $this->withToken($token)->getJson('/api/v1/me')->assertOk();
    }

    public function test_support_requires_contact_proof_and_approval_preserves_identity_while_resetting_access(): void
    {
        $user = $this->user('lost');
        $staff = $this->user('support');
        $staff->forceFill(['role' => 'moderator', 'totp_secret' => (new Google2FA)->generateSecretKey()])->save();
        $other = $user->createToken('previous', ['game'], now()->addHour())->plainTextToken;
        $this->submitCase($user->email, 'contact@example.test', UploadedFile::fake()->image('proof.jpg', 96, 96));
        $case = DB::table('account_support_cases')->first();
        $this->assertSame('awaiting', $case->state);
        $this->assertStringNotContainsString('contact@example.test', $case->details);
        $initial = $this->systemMail('Подтвердите почту для заявки', 'contact@example.test');
        parse_str(parse_url($this->url($initial), PHP_URL_QUERY), $customer);
        $path = '/account/support/'.$case->id;
        $this->get($path.'/image')->assertNotFound();
        $this->get($path.'?access='.str_repeat('a', 64))->assertNotFound();
        $this->post($path, $customer + ['operation' => 'confirm'])->assertRedirect();
        $this->systemMail('Заявка принята', 'contact@example.test');
        $this->get('/admin/recovery/'.$case->id.'/image')->assertRedirect('/admin/login');
        $this->actingAs($staff, 'web')->withSession(['editorial_epoch' => (int) $staff->session_epoch]);
        $this->get('/admin/recovery')->assertOk();
        $detail = '/admin/recovery/'.$case->id;
        $this->get($detail)->assertOk()->assertSee('contact@example.test');
        $this->get($detail.'/image')->assertOk()->assertHeader('Content-Type', 'image/webp');
        $this->post($detail, ['decision' => 'approve', 'reason' => 'Evidence checked.', 'confirm' => '1'])->assertRedirect($detail);
        $this->assertSame('contact@example.test', $user->fresh()->email);
        $this->assertDatabaseHas('profiles', ['user_id' => $user->id, 'handle' => 'lost']);
        $this->withToken($other)->getJson('/api/v1/me')->assertUnauthorized();
        $approved = $this->systemMail('Восстановление одобрено', 'contact@example.test');
        parse_str(parse_url($this->url($approved), PHP_URL_QUERY), $reset);
        $reset += ['password' => self::PASSWORD, 'password_confirmation' => self::PASSWORD];
        $this->post('/account/support-reset', $reset)->assertRedirect('/account/login');
        $this->post('/account/support-reset', $reset)->assertGone();
        $this->post($path, $customer + ['operation' => 'feedback', 'rating' => 5, 'feedback' => 'Solved.'])->assertRedirect();
        $this->systemMail('Отзыв о поддержке получен', 'contact@example.test');
    }

    public function test_requester_closes_and_moderator_can_deny_without_replacing_account(): void
    {
        $user = $this->user('declined');
        $this->submitCase($user->email, 'closed@example.test');
        $this->submitCase($user->email, 'denied@example.test');
        foreach (['closed', 'denied'] as $state) {
            $address = $state.'@example.test';
            $link = $this->url($this->systemMail('Подтвердите почту для заявки', $address));
            $path = parse_url($link, PHP_URL_PATH);
            parse_str(parse_url($link, PHP_URL_QUERY), $customer);
            $this->post($path, $customer + ['operation' => 'confirm'])->assertRedirect();
            if ($state === 'closed') {
                $this->post($path, $customer + ['operation' => 'close'])->assertRedirect();
                $this->systemMail('Заявка закрыта', $address);
            } else {
                $staff = $this->user('reviewer');
                $staff->forceFill(['role' => 'moderator', 'totp_secret' => (new Google2FA)->generateSecretKey()])->save();
                $this->actingAs($staff, 'web')->withSession(['editorial_epoch' => (int) $staff->session_epoch]);
                $this->post('/admin/recovery/'.basename($path), ['decision' => 'deny', 'reason' => 'Insufficient evidence.'])->assertRedirect();
                $this->systemMail('Заявка отклонена', $address);
            }
        }
        $this->assertSame($user->email, $user->fresh()->email);
    }

    private function user(string $handle): User
    {
        $user = User::create(['name' => $handle, 'email' => $handle.'@example.test', 'password' => self::PASSWORD]);
        $user->forceFill(['email_verified_at' => now()])->save();
        DB::table('profiles')->insert(['user_id' => $user->id, 'id' => \Illuminate\Support\Str::uuid(),
            'handle' => str_replace('-', '_', $handle), 'display_name' => $handle]);
        return $user->refresh();
    }

    private function start(User $user): void
    {
        $this->post('/account/login', ['email' => $user->email, 'password' => self::PASSWORD])->assertRedirect('/account/login/code');
    }

    private function submitCase(string $email, string $contact, ?UploadedFile $image = null): void
    {
        $this->post('/account/support', ['email' => $email, 'contact' => $contact,
            'description' => 'I lost access to my original mailbox.', 'image' => $image])->assertRedirect('/account/support');
    }

    private function url(Email $email): string
    {
        $this->assertSame(1, preg_match('~https://localhost/account/[^\s]+~', $email->getTextBody(), $found));
        return $found[0];
    }
}
