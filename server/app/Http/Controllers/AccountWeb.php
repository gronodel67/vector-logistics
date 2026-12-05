<?php

namespace App\Http\Controllers;

use App\Accounts\AccountService;
use App\Accounts\BrowserSessions;
use App\Accounts\WebLogin;
use App\Forum\ProfileActivity;
use App\Http\ApiErrors;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Illuminate\Support\Facades\Hash;
use Illuminate\Validation\ValidationException;

final class AccountWeb
{
    public function link(Request $request, string $purpose)
    {
        $locale = $request->query('locale') === 'en' ? 'en' : 'ru';
        app()->setLocale($locale);
        $token = $request->query('token', '');
        abort_unless(is_string($token) && preg_match('/^[a-f0-9]{64}$/D', $token), 404);

        return response()->view('account.link', compact('token', 'purpose', 'locale'))->header('Cache-Control', 'no-store');
    }

    public function complete(Request $request, AccountService $accounts, string $purpose)
    {
        app()->setLocale($request->input('locale') === 'en' ? 'en' : 'ru');
        $data = $request->validate([
            'token' => ['required', 'regex:/^[a-f0-9]{64}$/D'],
            'password' => [$purpose === 'reset' ? 'required' : 'nullable', 'string', 'min:12', 'max:128', 'confirmed'],
        ]);
        $complete = $accounts->complete($purpose, $data['token'], $data['password'] ?? null);

        return response()->view('account.result', compact('complete'), $complete ? 200 : 410)->header('Cache-Control', 'no-store');
    }

    public function login(Request $request, AccountService $accounts, WebLogin $login)
    {
        $data = $request->validate([
            'email' => ['required', 'email:rfc', 'max:254'],
            'password' => ['required', 'string', 'max:128'],
            'chapter' => ['nullable', 'regex:~^(?:/|[a-z0-9-]{1,100})$~D'],
            'reserve' => ['sometimes', 'boolean'],
        ]);
        try {
            $user = $accounts->authenticate($data['email'], $data['password']);
        } catch (ApiErrors) {
            throw ValidationException::withMessages(['email' => $this->message('Проверьте данные для входа.', 'Check your sign-in details.')]);
        }
        abort_unless($user->role === 'player', 403);
        return $login->start($request, $user, $data['chapter'] ?? null, $request->boolean('reserve'));
    }

    public function loginCode(Request $request, WebLogin $login)
    {
        return view('account.login-code', ['challenge' => $login->challenge($request)]);
    }

    public function confirmLogin(Request $request, WebLogin $login)
    {
        $data = $request->validate(['code' => ['required', 'digits:6'], 'factor' => ['nullable', 'string', 'max:20']]);
        return $login->complete($request, $data['code'], $data['factor'] ?? '');
    }

    public function index(Request $request, AccountService $accounts, BrowserSessions $browserSessions, ProfileActivity $activity)
    {
        $user = $request->user();
        $account = $accounts->view($user, portal: true);
        $devices = $accounts->gameSessions($user);
        $browserDevices = $browserSessions->list($user, $request->session()->getId());
        $heatmap = $user->email_verified_at && config('online.features.forum') ? $activity->calendar($user->id) : null;

        return view('account.home', compact('account', 'devices', 'browserDevices', 'heatmap'));
    }

    public function register(Request $request, AccountService $accounts)
    {
        try {
            $accounts->register($request->all());
        } catch (ApiErrors) {
            throw ValidationException::withMessages(['registration' => $this->message(
                'Проверьте адрес и имя игрока.', 'Check the email and player handle.'
            )]);
        }

        return redirect('/account/login')->with('notice', $this->message('Подтвердите адрес по ссылке из письма.', 'Confirm your address using the link in your email.'));
    }

    public function forgot(Request $request, AccountService $accounts)
    {
        $data = $request->validate(['email' => ['required', 'email:rfc', 'max:254']]);
        if ($request->boolean('reserve')) {
            AccountSecurityWeb::requestBackupReset($data['email']);
        } else {
            $accounts->requestReset($data['email']);
        }

        return redirect('/account/login')->with('notice', $this->message('Если аккаунт существует, письмо будет отправлено.', 'If the account exists, we will send an email.'));
    }

    public function resend(Request $request, AccountService $accounts)
    {
        $accounts->issue($request->user(), 'verify');

        return redirect('/account')->with('notice', $this->message('Проверьте почту. Повтор доступен через 60 секунд.', 'Check your inbox. You can try again after 60 seconds.'));
    }

    public function revokeSession(Request $request, AccountService $accounts, string $id)
    {
        $accounts->revokeGameSession($request->user(), $id);

        return redirect('/account#sessions')->with('notice', $this->message('Сеанс отозван.', 'The session was revoked.'));
    }

    public function revokeBrowserSession(Request $request, BrowserSessions $sessions, string $id)
    {
        $sessions->revoke($request->user(), $id);
        if ($id === hash('sha256', $request->session()->getId())) {
            return $this->logout($request);
        }
        return redirect('/account#sessions')->with('notice', __('profile.signed_out_device'));
    }

    public function revokeAllSessions(Request $request, AccountService $accounts)
    {
        $request->validate(['confirm' => ['accepted']]);
        $accounts->revokeAll($request->user());
        return $this->logout($request)->with('notice', __('profile.signed_out_all'));
    }

    public function export(Request $request, AccountService $accounts)
    {
        $input = $request->validate(['password' => ['required', 'string', 'max:128']]);
        if (! Hash::check($input['password'], $request->user()->password)) {
            throw ValidationException::withMessages(['password' => $this->message('Проверьте пароль.', 'Check your password.')]);
        }

        return response()->json($accounts->export($request->user()))
            ->header('Content-Disposition', 'attachment; filename="vector-logistics-account.json"');
    }

    public function close(Request $request, AccountService $accounts)
    {
        $input = $request->validate(['password' => ['required', 'string', 'min:12', 'max:128'], 'confirm' => ['accepted']]);
        try {
            $accounts->close($request->user(), $input['password']);
        } catch (ApiErrors) {
            throw ValidationException::withMessages(['password' => $this->message('Проверьте пароль.', 'Check your password.')]);
        }

        return $this->logout($request)->with('notice', $this->message('Аккаунт закрыт.', 'The account is closed.'));
    }

    public function logout(Request $request)
    {
        if ($request->session()->has('account_epoch')) {
            Auth::guard('web')->logout();
            $request->session()->invalidate();
            $request->session()->regenerateToken();
        }

        return redirect('/account/login?lang='.app()->getLocale());
    }

    private function message(string $ru, string $en): string
    {
        return app()->getLocale() === 'ru' ? $ru : $en;
    }
}
