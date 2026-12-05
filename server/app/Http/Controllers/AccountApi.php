<?php

namespace App\Http\Controllers;

use App\Accounts\AccountService;
use App\Accounts\SecurityTokens;
use App\Accounts\SignInDetails;
use App\Http\ApiErrors;
use App\Jobs\SendSecurityMail;
use App\Models\User;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\RateLimiter;

final class AccountApi
{
    public function __construct(private AccountService $accounts) {}

    public function register(Request $request)
    {
        $this->accounts->register($request->all());

        return response()->json(['status' => 'verification_required'], 201);
    }

    public function login(Request $request)
    {
        $data = $request->validate([
            'email' => ['required', 'email:rfc', 'max:254'],
            'password' => ['required', 'string', 'max:128'],
            'device' => ['required', 'string', 'max:64', 'regex:/^[^\p{C}]+$/uD'],
        ]);
        $key = 'game-login:'.hash('sha256', AccountService::email($data['email']).'|'.$request->ip());
        if (RateLimiter::tooManyAttempts($key, 5)) {
            return response()->json(['error' => [
                'code' => 'rate_limited', 'requestId' => $request->attributes->get('requestId'), 'details' => (object) [],
            ]], 429, ['Retry-After' => RateLimiter::availableIn($key)]);
        }
        RateLimiter::hit($key, 900);
        $device = AccountService::text($data['device']);
        if (preg_match('/^vl-game-([a-f0-9]{64})$/D', $data['password'], $match)) {
            $user = $session = null;
            $email = AccountService::email($data['email']);
            $accepted = SecurityTokens::consume('game_login', $match[1], function (User $identity) use ($email, $device, &$user, &$session): bool {
                if ($identity->email !== $email || $identity->role !== 'player') {
                    return false;
                }
                $user = $identity;
                $session = $this->accounts->signIn($identity, $device);
                return true;
            });
            if (! $accepted) {
                throw new ApiErrors(401, 'invalid_credentials');
            }
        } else {
            $user = $this->accounts->authenticate($data['email'], $data['password']);
            if ($user->role === 'player' && ! $user->totp_secret) {
                $this->emailGameCode($user);
            }
            throw new ApiErrors(401, 'game_code_required');
        }
        RateLimiter::clear($key);
        SignInDetails::notify($user, $request, $device);

        return response()->json($session);
    }

    private function emailGameCode(User $identity): void
    {
        DB::transaction(function () use ($identity): void {
            $user = User::whereKey($identity->id)->whereNull('closed_at')->lockForUpdate()->first();
            if (! $user || $user->totp_secret || (int) $user->session_epoch !== (int) $identity->session_epoch ||
                SecurityTokens::active('game_login')->where('user_id', $user->id)
                    ->where('expires_at', '>', now()->addMinutes(9))->exists()) {
                return;
            }
            DB::table('account_security_tokens')->where(['user_id' => $user->id, 'purpose' => 'game_login'])->delete();
            $secret = SecurityTokens::issue($user, 'game_login', 10)[1];
            SendSecurityMail::send($user->email, 'game_login_code', details: ['code' => 'vl-game-'.$secret]);
        });
    }

    public function forgot(Request $request)
    {
        $data = $request->validate(['email' => ['required', 'email:rfc', 'max:254']]);
        $this->accounts->requestReset($data['email']);

        return response()->json(['status' => 'accepted'], 202);
    }

    public function resend(Request $request)
    {
        $this->accounts->issue($request->user(), 'verify');

        return response()->json(['status' => 'accepted'], 202);
    }

    public function me(Request $request)
    {
        return response()->json($this->accounts->view($request->user()));
    }

    public function logout(Request $request)
    {
        $request->user()->currentAccessToken()->delete();

        return response()->noContent();
    }

    public function sessions(Request $request)
    {
        $user = $request->user();

        return response()->json(['items' => $this->accounts->gameSessions($user, $user->currentAccessToken()->id)]);
    }

    public function revokeSession(Request $request, string $id)
    {
        $user = $request->user();
        $this->accounts->revokeGameSession($user, $id, $user->currentAccessToken()->id);

        return response()->noContent();
    }

    public function export(Request $request)
    {
        return response()->json($this->accounts->export($request->user()))
            ->header('Content-Disposition', 'attachment; filename="vector-logistics-account.json"');
    }

    public function close(Request $request)
    {
        $data = $request->validate(['password' => ['required', 'string', 'min:12', 'max:128']]);
        $this->accounts->close($request->user(), $data['password']);

        return response()->noContent();
    }
}
