<?php

namespace App\Accounts;

use App\Jobs\SendSecurityMail;
use App\Models\User;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Illuminate\Support\Facades\DB;
use Illuminate\Validation\ValidationException;

final class WebLogin
{
    public function __construct(private AccountAuthenticator $authenticator) {}

    public function start(Request $request, User $identity, ?string $chapter = null, bool $reserve = false): RedirectResponse
    {
        if (Auth::guard('web')->check()) {
            Auth::guard('web')->logout();
        }
        $request->session()->forget(['account_epoch', 'editorial_epoch', 'account_challenge', 'account_email_confirmed']);
        $request->session()->regenerate(true);
        $binding = SecurityTokens::hash($request->session()->getId(), 'web-session');
        $id = DB::transaction(function () use ($identity, $binding, $chapter, $reserve): string {
            $user = User::whereKey($identity->id)->whereNull('closed_at')->lockForUpdate()->first();
            abort_unless($user && (int) $user->session_epoch === (int) $identity->session_epoch &&
                $user->role === $identity->role && $user->email === $identity->email, 403);
            $recipient = $reserve && $user->recovery_email ? $user->recovery_email : $user->email;
            [$id, $code] = SecurityTokens::issue($user, 'web_login', 10, [
                'binding' => $binding, 'chapter' => $chapter, 'recipient' => $recipient, 'role' => $user->role,
                'totp' => $user->role === 'player' && (bool) $user->totp_secret,
            ], numeric: true);
            SendSecurityMail::send($recipient, 'login_code', details: ['code' => $code]);
            return $id;
        });
        $request->session()->put('account_challenge', $id);
        return redirect('/account/login/code');
    }

    public function challenge(Request $request): ?array
    {
        $row = SecurityTokens::active('web_login')->find($request->session()->get('account_challenge'));
        if (! $row || $row->attempts >= 5) {
            return null;
        }
        $payload = SecurityTokens::payload($row);
        return $this->matchesSession($request, $payload) ? $payload : null;
    }

    public function complete(Request $request, string $code, string $factor): RedirectResponse
    {
        $id = $request->session()->get('account_challenge');
        $identity = SecurityTokens::active('web_login')->where('id', $id)->value('user_id');
        $result = $identity ? DB::transaction(function () use ($identity, $id, $request, $code, $factor): ?array {
            $user = User::whereKey($identity)->whereNull('closed_at')->lockForUpdate()->first();
            $row = SecurityTokens::active('web_login')->lockForUpdate()->find($id);
            if (! $user || ! $row || (int) $row->epoch !== (int) $user->session_epoch) {
                return null;
            }
            $payload = SecurityTokens::payload($row);
            if (! $this->matchesSession($request, $payload) || $payload['role'] !== $user->role ||
                ! in_array($payload['recipient'], [$user->email, $user->recovery_email], true) ||
                ! SecurityTokens::matchCode($row, $code)) {
                return null;
            }
            if ($user->role === 'player' && $user->totp_secret && ! $this->authenticator->check($user, $factor)) {
                DB::table('account_security_tokens')->where('id', $id)->increment('attempts');
                return null;
            }
            DB::table('account_security_tokens')->where('id', $id)->delete();
            return [$user, $payload['chapter']];
        }, 3) : null;
        if (! $result) {
            throw ValidationException::withMessages(['code' => __('security.invalid_code')]);
        }
        [$user, $chapter] = $result;
        Auth::guard('web')->login($user);
        $request->session()->regenerate();
        $request->session()->forget(['account_challenge', 'account_epoch', 'editorial_epoch']);
        $request->session()->put($user->role === 'player' ? 'account_epoch' : 'editorial_epoch', (int) $user->session_epoch);
        $request->session()->put('account_email_confirmed', true);
        SignInDetails::notify($user, $request);

        if ($user->role !== 'player') {
            return redirect($user->role === 'moderator' ? '/admin/reports' : '/admin');
        }
        $leaderboard = $request->session()->pull('leaderboard_return');
        if (is_string($leaderboard) && preg_match('~^/(ru|en)/leaderboard(?:/players/[a-z0-9_]{3,24})?\\?~D', $leaderboard)) {
            return redirect($leaderboard);
        }
        $forum = $request->session()->pull('forum_return');
        if ($user->email_verified_at && config('online.features.forum') && is_string($forum) &&
            preg_match('~^/(?:ru|en)/forum(?:/[a-z0-9_/-]*)?$~D', $forum)) {
            return redirect($forum);
        }
        if ($chapter !== null && config('online.features.help') && config('online.features.assistant')) {
            return redirect('/'.app()->getLocale().'/help'.($chapter === '/' ? '' : '/'.$chapter).'#guide-assistant');
        }
        return redirect('/account');
    }

    private function matchesSession(Request $request, array $payload): bool
    {
        return hash_equals($payload['binding'], SecurityTokens::hash($request->session()->getId(), 'web-session'));
    }
}
