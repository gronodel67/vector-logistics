<?php

namespace App\Http\Controllers;

use App\Accounts\AccountAuthenticator;
use App\Accounts\AccountService;
use App\Accounts\SecurityTokens;
use App\Jobs\SendSecurityMail;
use App\Models\User;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Illuminate\Support\Facades\Crypt;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Hash;
use Illuminate\Validation\ValidationException;
use PragmaRX\Google2FA\Google2FA;

final class AccountSecurityWeb
{
    public function __construct(private AccountAuthenticator $authenticator, private AccountService $accounts) {}

    public function index(Request $request)
    {
        return view('account.security', [
            'user' => $request->user(),
            'setup' => $this->setup($request),
            'backupPending' => $request->session()->has('backup_challenge'),
            'gameCode' => $request->session()->pull('game_login_code'),
        ]);
    }

    public function startTotp(Request $request, Google2FA $totp)
    {
        $data = $request->validate(['password' => ['required', 'string', 'max:128']]);
        $this->withUser($request, function (User $user) use ($request, $data, $totp): void {
            $this->recheck($user, $data);
            abort_if($user->totp_secret, 409);
            $request->session()->put('totp_setup', Crypt::encryptString(json_encode([
                'secret' => $totp->generateSecretKey(), 'epoch' => (int) $user->session_epoch,
                'user' => $user->id, 'expires' => now()->addMinutes(10)->timestamp,
            ], JSON_THROW_ON_ERROR)));
        });
        return redirect('/account/security');
    }

    public function confirmTotp(Request $request, Google2FA $totp)
    {
        $data = $request->validate(['factor' => ['required', 'digits:6']]);
        $setup = $this->setup($request);
        abort_unless($setup, 409);
        $codes = $this->withUser($request, function (User $user) use ($setup, $totp, $data): array {
            abort_if($user->totp_secret || (int) $user->session_epoch !== $setup['epoch'], 409);
            $counter = $totp->verifyKeyNewer($setup['secret'], $data['factor'], 0, 1);
            if ($counter === false) {
                throw ValidationException::withMessages(['factor' => __('security.invalid_code')]);
            }
            $user->forceFill(['totp_secret' => $setup['secret'], 'totp_counter' => $counter])->save();
            $this->accounts->revokeLocked($user);
            return $this->authenticator->rotateCodes($user);
        });

        $request->session()->forget('totp_setup');
        $this->refreshSession($request);
        return $this->download($codes);
    }

    public function replaceCodes(Request $request)
    {
        $data = $request->validate($this->recheckFields());
        $codes = $this->withUser($request, function (User $user) use ($data): array {
            abort_unless($user->totp_secret, 409);
            $this->recheck($user, $data, allowRecovery: false);
            return $this->authenticator->rotateCodes($user);
        });
        return $this->download($codes);
    }

    public function disableTotp(Request $request)
    {
        $data = $request->validate($this->recheckFields());
        $this->withUser($request, function (User $user) use ($data): void {
            $this->recheck($user, $data);
            AccountAuthenticator::remove($user);
            $this->accounts->revokeLocked($user);
        });
        $this->refreshSession($request);
        return redirect('/account/security')->with('notice', __('security.saved'));
    }

    public function startBackup(Request $request)
    {
        $data = $request->validate($this->recheckFields() + ['email' => ['required', 'email:rfc', 'max:254']]);
        $email = AccountService::email($data['email']);
        $id = $this->withUser($request, function (User $user) use ($data, $request, $email): string {
            $this->recheck($user, $data);
            if ($email === $user->email) {
                throw ValidationException::withMessages(['email' => __('security.different_email')]);
            }
            DB::table('account_security_tokens')->where(['user_id' => $user->id, 'purpose' => 'backup_change'])->delete();
            [$id, $code] = SecurityTokens::issue($user, 'backup_change', 10, [
                'email' => $email, 'binding' => SecurityTokens::hash($request->session()->getId(), 'web-session'),
            ], numeric: true);
            SendSecurityMail::send($email, 'backup_code', details: ['code' => $code]);
            return $id;
        });
        $request->session()->put('backup_challenge', $id);
        return redirect('/account/security')->with('notice', __('security.code_sent'));
    }

    public function confirmBackup(Request $request)
    {
        $data = $request->validate(['code' => ['required', 'digits:6']]);
        $id = $request->session()->get('backup_challenge');
        $confirmed = $this->withUser($request, function (User $user) use ($request, $id, $data): bool {
            $row = SecurityTokens::active('backup_change')->where('user_id', $user->id)->lockForUpdate()->find($id);
            if (! $row || (int) $row->epoch !== (int) $user->session_epoch) {
                return false;
            }
            $payload = SecurityTokens::payload($row);
            if (! hash_equals($payload['binding'], SecurityTokens::hash($request->session()->getId(), 'web-session'))
                || ! SecurityTokens::matchCode($row, $data['code'])) {
                return false;
            }
            DB::table('account_security_tokens')->where('id', $id)->delete();
            $user->forceFill(['recovery_email' => $payload['email']])->save();
            SendSecurityMail::send($user->email, 'backup_changed');
            return true;
        });
        if (! $confirmed) {
            throw ValidationException::withMessages(['code' => __('security.invalid_code')]);
        }
        $request->session()->forget('backup_challenge');
        return redirect('/account/security')->with('notice', __('security.saved'));
    }

    public function removeBackup(Request $request)
    {
        $data = $request->validate($this->recheckFields());
        $this->withUser($request, function (User $user) use ($data): void {
            $this->recheck($user, $data);
            DB::table('account_security_tokens')->where('user_id', $user->id)
                ->whereIn('purpose', ['backup_change', 'backup_reset'])->delete();
            $user->forceFill(['recovery_email' => null])->save();
            SendSecurityMail::send($user->email, 'backup_changed');
        });
        $request->session()->forget('backup_challenge');
        return redirect('/account/security')->with('notice', __('security.saved'));
    }

    public function gameCode(Request $request)
    {
        if (! $request->session()->get('account_email_confirmed')) {
            return redirect('/account/login')->with('notice', __('security.restart_login'));
        }
        $data = $request->validate($this->recheckFields());
        $secret = $this->withUser($request, function (User $user) use ($data): string {
            $this->recheck($user, $data);
            DB::table('account_security_tokens')->where(['user_id' => $user->id, 'purpose' => 'game_login'])->delete();
            return SecurityTokens::issue($user, 'game_login', 10)[1];
        });
        return redirect('/account/security')->with('game_login_code', 'vl-game-'.$secret);
    }

    public function link(Request $request, string $action)
    {
        $token = $request->query('token', '');
        abort_unless(is_string($token) && preg_match('/^[a-f0-9]{64}$/D', $token), 404);
        return view('account.security-link', compact('action', 'token'));
    }

    public function act(Request $request, string $action)
    {
        $data = $request->validate(['token' => ['required', 'regex:/^[a-f0-9]{64}$/D'],
            'password' => [$action === 'backup-reset' ? 'required' : 'nullable', 'string', 'min:12', 'max:128', 'confirmed'],
        ]);
        $revokedUser = null;
        $done = SecurityTokens::consume($action === 'sign-out' ? 'logout' : 'backup_reset', $data['token'],
            function (User $user, array $payload) use ($action, $data, &$revokedUser): bool {
                if ($action === 'backup-reset') {
                    if ($user->recovery_email !== $payload['email']) {
                        return false;
                    }
                    $user->forceFill(['password' => $data['password']])->save();
                }
                $this->accounts->revokeLocked($user);
                $revokedUser = $user->id;
                return true;
            });
        abort_unless($done, 410, __('security.invalid_code'));
        if ($request->user()?->id === $revokedUser) {
            Auth::guard('web')->logout();
            $request->session()->invalidate();
            $request->session()->regenerateToken();
        }
        return redirect('/account/login')->with('notice', __('security.finished'));
    }

    public static function requestBackupReset(string $email): void
    {
        DB::transaction(function () use ($email): void {
            $user = User::whereEmail(AccountService::email($email))->whereNull('closed_at')->where('role', 'player')->lockForUpdate()->first();
            if (! $user?->recovery_email || SecurityTokens::active('backup_reset')->where('user_id', $user->id)
                ->where('expires_at', '>', now()->addMinutes(29))->exists()) {
                return;
            }
            DB::table('account_security_tokens')->where(['user_id' => $user->id, 'purpose' => 'backup_reset'])->delete();
            [, $secret] = SecurityTokens::issue($user, 'backup_reset', 30, ['email' => $user->recovery_email]);
            $url = rtrim(config('app.url'), '/').'/account/security/backup-reset?'.http_build_query(['token' => $secret, 'lang' => app()->getLocale()]);
            SendSecurityMail::send($user->recovery_email, 'backup_reset', $url);
        });
    }

    private function setup(Request $request): ?array
    {
        $raw = $request->session()->get('totp_setup');
        if (! is_string($raw)) {
            return null;
        }
        $setup = json_decode(Crypt::decryptString($raw), true, flags: JSON_THROW_ON_ERROR);
        return $setup['expires'] >= now()->timestamp && $setup['user'] === $request->user()->id &&
            $setup['epoch'] === (int) $request->user()->session_epoch ? $setup : null;
    }

    private function recheckFields(): array
    {
        return ['password' => ['required', 'string', 'max:128'], 'factor' => ['nullable', 'string', 'max:20']];
    }

    private function withUser(Request $request, callable $action): mixed
    {
        return DB::transaction(function () use ($request, $action): mixed {
            $user = User::whereKey($request->user()->id)->whereNull('closed_at')->lockForUpdate()->firstOrFail();
            abort_unless((int) $user->session_epoch === (int) $request->session()->get('account_epoch'), 403);
            return $action($user);
        }, 3);
    }

    private function recheck(User $user, array $data, bool $allowRecovery = true): void
    {
        if (! Hash::check($data['password'], $user->password)) {
            throw ValidationException::withMessages(['password' => __('security.invalid_password')]);
        }
        if ($user->totp_secret && ! $this->authenticator->check($user, $data['factor'] ?? '', $allowRecovery)) {
            throw ValidationException::withMessages(['factor' => __('security.invalid_code')]);
        }
    }

    private function refreshSession(Request $request): void
    {
        $request->session()->regenerate(true);
        $request->session()->put('account_epoch', (int) $request->user()->fresh()->session_epoch);
    }

    private function download(array $codes)
    {
        return response("Vector Logistics\n".__('security.codes_warning')."\n\n".implode("\n", $codes)."\n", 200, [
            'Content-Type' => 'text/plain; charset=UTF-8',
            'Content-Disposition' => 'attachment; filename="vector-logistics-recovery-codes.txt"',
            'Cache-Control' => 'no-store',
        ]);
    }
}
