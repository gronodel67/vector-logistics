<?php

namespace App\Http\Controllers;

use App\Accounts\AccountAuthenticator;
use App\Accounts\AccountService;
use App\Accounts\SecurityTokens;
use App\Jobs\SendSecurityMail;
use App\Models\User;
use Illuminate\Database\UniqueConstraintViolationException;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Crypt;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;
use Illuminate\Validation\ValidationException;

final class AccountSupportWeb
{
    public function __construct(private AccountService $accounts) {}

    public function submit(Request $request)
    {
        $input = $request->validate([
            'email' => ['required', 'email:rfc', 'max:254'],
            'contact' => ['required', 'email:rfc', 'max:254'],
            'description' => ['required', 'string', 'min:20', 'max:3000'],
            'image' => ['nullable', 'file', 'max:2048', 'mimetypes:image/jpeg,image/png,image/webp',
                'dimensions:min_width=32,min_height=32,max_width=2048,max_height=2048'],
        ]);
        $email = AccountService::email($input['email']);
        $contact = AccountService::email($input['contact']);
        $id = (string) Str::uuid();
        $secret = bin2hex(random_bytes(32));
        $user = User::whereEmail($email)->where('role', 'player')->whereNull('closed_at')->first(['id', 'session_epoch']);
        DB::transaction(function () use ($request, $input, $email, $contact, $id, $secret, $user): void {
            $details = [
                'email' => $email, 'contact' => $contact, 'description' => $input['description'],
                'locale' => app()->getLocale(), 'image' => $this->encodeImage($request), 'access' => $secret,
            ];
            DB::table('account_support_cases')->insert([
                'id' => $id, 'user_id' => $user?->id, 'account_epoch' => $user?->session_epoch,
                'access_hash' => SecurityTokens::hash($secret, 'support:'.$id), 'state' => 'awaiting',
                'details' => $this->pack($details), 'created_at' => now(), 'updated_at' => now(),
                'expires_at' => now()->addMinutes(30),
            ]);
            SendSecurityMail::send($contact, 'support_verify', $this->link($id, $secret, $details['locale']));
        });
        return redirect('/account/support')->with('notice', __('security.support_sent'));
    }

    public function show(Request $request, string $id)
    {
        $secret = $request->query('access', '');
        abort_unless(is_string($secret), 404);
        $case = $this->privateCase($id, $secret);
        $details = $this->unpack($case);
        return view('account.support-case', ['case' => $case, 'access' => $secret, 'feedback' => $details['rating'] ?? null]);
    }

    public function customer(Request $request, string $id)
    {
        $input = $request->validate([
            'access' => ['required', 'regex:/^[a-f0-9]{64}$/D'],
            'operation' => ['required', 'in:confirm,close,feedback'],
            'rating' => ['nullable', 'integer', 'between:1,5'],
            'feedback' => ['nullable', 'string', 'max:1000'],
        ]);
        DB::transaction(function () use ($id, $input): void {
            $case = $this->privateCase($id, $input['access'], lock: true);
            $details = $this->unpack($case);
            $url = $this->link($id, $input['access'], $details['locale']);
            if ($input['operation'] === 'confirm') {
                abort_unless($case->state === 'awaiting', 409);
                $this->change($case, 'open', $details);
                SendSecurityMail::send($details['contact'], 'support_open', $url, locale: $details['locale']);
                $staffMailbox = config('online.support_mailbox');
                $recipients = $staffMailbox ? [$staffMailbox] : User::whereIn('role', ['moderator', 'admin'])
                    ->whereNull('closed_at')->whereNotNull('email_verified_at')->whereNotNull('totp_secret')->pluck('email')->all();
                foreach ($recipients as $recipient) {
                    SendSecurityMail::send($recipient, 'support_inbox', rtrim(config('app.url'), '/').'/admin/recovery/'.$id);
                }
                return;
            }
            if ($input['operation'] === 'close') {
                abort_unless($case->state === 'open', 409);
                $this->change($case, 'cancelled', $details);
                SendSecurityMail::send($details['contact'], 'support_closed', $url, locale: $details['locale']);
                return;
            }
            abort_unless(in_array($case->state, ['cancelled', 'approved', 'denied'], true) && ! isset($details['rating']), 409);
            $requestRating = $input['rating'] ?? null;
            abort_unless($requestRating, 422);
            $details['rating'] = $requestRating;
            $details['feedback'] = $input['feedback'] ?? '';
            $this->change($case, $case->state, $details);
            SendSecurityMail::send($details['contact'], 'support_feedback', $url, locale: $details['locale']);
        }, 3);

        return redirect('/account/support/'.$id.'?'.http_build_query(['access' => $input['access']]))
            ->with('notice', __('security.saved'));
    }

    public function queue(Request $request)
    {
        $state = $request->query('state') === 'closed' ? 'closed' : 'open';
        $cases = DB::table('account_support_cases')->where('expires_at', '>', now())
            ->whereIn('state', $state === 'open' ? ['open'] : ['approved', 'denied', 'cancelled'])
            ->orderByDesc('updated_at')->orderBy('id')->simplePaginate(25, ['id', 'state', 'created_at', 'updated_at'])->withQueryString();
        return view('editor.recovery-queue', compact('state', 'cases'));
    }

    public function review(string $id)
    {
        $case = $this->caseForStaff($id);
        return view('editor.recovery-case', ['case' => $case, 'details' => $this->unpack($case)]);
    }

    public function image(string $id)
    {
        $image = $this->unpack($this->caseForStaff($id))['image'] ?? null;
        abort_unless($image, 404);
        return response(base64_decode($image, true), 200, [
            'Content-Type' => 'image/webp', 'Cache-Control' => 'no-store', 'X-Content-Type-Options' => 'nosniff',
        ]);
    }

    public function decision(Request $request, string $id)
    {
        $input = $request->validate(['decision' => ['required', 'in:approve,deny'],
            'reason' => ['required', 'string', 'min:5', 'max:1000'],
        ]);
        if ($input['decision'] === 'approve') {
            $request->validate(['confirm' => ['accepted']]);
        }
        $reviewer = $request->user()->id;
        DB::transaction(function () use ($id, $input, $reviewer): void {
            $case = DB::table('account_support_cases')->where('expires_at', '>', now())->lockForUpdate()->find($id);
            abort_unless($case?->state === 'open', 409);
            $details = $this->unpack($case);
            $details['reason'] = $input['reason'];
            $approved = $input['decision'] === 'approve';
            $url = $this->link($id, $details['access'], $details['locale']);
            if ($approved) {
                $user = User::whereKey($case->user_id)->where('role', 'player')->whereNull('closed_at')->lockForUpdate()->first();
                if (! $user || $user->email !== $details['email'] || (int) $user->session_epoch !== (int) $case->account_epoch ||
                    User::whereEmail($details['contact'])->whereKeyNot($user->id)->exists()) {
                    throw ValidationException::withMessages(['decision' => __('security.cannot_approve')]);
                }
                $original = $user->email;
                $backup = $user->recovery_email;
                AccountAuthenticator::remove($user);
                try {
                    $user->forceFill([
                        'email' => $details['contact'], 'email_verified_at' => now(), 'recovery_email' => null,
                        'password' => Str::random(48),
                    ])->save();
                } catch (UniqueConstraintViolationException) {
                    throw ValidationException::withMessages(['decision' => __('security.cannot_approve')]);
                }
                DB::table('account_codes')->where('user_id', $user->id)->delete();
                $this->accounts->revokeLocked($user);
                [, $secret] = SecurityTokens::issue($user, 'support_reset', 1440);
                $url = rtrim(config('app.url'), '/').'/account/support-reset?'.http_build_query(['token' => $secret, 'lang' => $details['locale']]);
                foreach (array_diff(array_unique(array_filter([$original, $backup])), [$details['contact']]) as $recipient) {
                    SendSecurityMail::send($recipient, 'support_security_notice', locale: $details['locale']);
                }
            }
            $this->change($case, $approved ? 'approved' : 'denied', $details, $reviewer);
            SendSecurityMail::send($details['contact'], $approved ? 'support_approved' : 'support_denied', $url,
                ['reason' => $input['reason']], $details['locale']);
        }, 3);
        return redirect('/admin/recovery/'.$id)->with('notice', __('security.saved'));
    }

    public function reset(Request $request)
    {
        $token = $request->query('token', '');
        abort_unless(is_string($token) && preg_match('/^[a-f0-9]{64}$/D', $token), 404);
        return view('account.security-link', ['action' => 'support-reset', 'token' => $token]);
    }

    public function complete(Request $request)
    {
        $input = $request->validate([
            'token' => ['required', 'regex:/^[a-f0-9]{64}$/D'],
            'password' => ['required', 'string', 'min:12', 'max:128', 'confirmed'],
        ]);
        $done = SecurityTokens::consume('support_reset', $input['token'], function (User $user) use ($input): bool {
            $user->forceFill(['password' => $input['password']])->save();
            $this->accounts->revokeLocked($user);
            return true;
        });
        abort_unless($done, 410, __('security.invalid_code'));
        return redirect('/account/login')->with('notice', __('security.finished'));
    }

    private function privateCase(string $id, string $secret, bool $lock = false): object
    {
        abort_unless(preg_match('/^[a-f0-9]{64}$/D', $secret), 404);
        $query = DB::table('account_support_cases')->where('expires_at', '>', now())
            ->where('access_hash', SecurityTokens::hash($secret, 'support:'.$id));
        $case = ($lock ? $query->lockForUpdate() : $query)->find($id);
        abort_unless($case, 404);
        return $case;
    }

    private function caseForStaff(string $id): object
    {
        $case = DB::table('account_support_cases')->where('state', '<>', 'awaiting')->where('expires_at', '>', now())->find($id);
        abort_unless($case, 404);
        return $case;
    }

    private function link(string $id, string $secret, string $locale): string
    {
        return rtrim(config('app.url'), '/').'/account/support/'.$id.'?'.http_build_query(['access' => $secret, 'lang' => $locale]);
    }

    private function change(object $case, string $state, array $details, ?int $reviewer = null): void
    {
        $details['history'][] = ['event' => $state === $case->state ? 'feedback' : $state,
            'time' => now()->utc()->toIso8601String(), 'reviewer' => $reviewer];
        DB::table('account_support_cases')->where('id', $case->id)->update([
            'state' => $state, 'details' => $this->pack($details), 'updated_at' => now(),
            'expires_at' => now()->addDays(30), 'reviewer_id' => $reviewer ?? $case->reviewer_id,
        ]);
    }

    private function pack(array $details): string
    {
        return Crypt::encryptString(json_encode($details, JSON_THROW_ON_ERROR));
    }

    private function unpack(object $case): array
    {
        return json_decode(Crypt::decryptString($case->details), true, flags: JSON_THROW_ON_ERROR);
    }

    private function encodeImage(Request $request): ?string
    {
        if (! $request->hasFile('image')) {
            return null;
        }
        $image = @imagecreatefromstring($request->file('image')->get());
        if (! $image) {
            throw ValidationException::withMessages(['image' => __('profile.avatar_invalid')]);
        }
        ob_start();
        try {
            $encoded = imagewebp($image, null, 83);
            $bytes = ob_get_contents();
        } finally {
            ob_end_clean();
        }
        if (! $encoded || ! $bytes || strlen($bytes) > 2_097_152) {
            throw ValidationException::withMessages(['image' => __('security.invalid_image')]);
        }
        return base64_encode($bytes);
    }
}
