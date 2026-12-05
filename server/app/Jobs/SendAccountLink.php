<?php

namespace App\Jobs;

use App\Accounts\AccountMail;
use App\Models\User;
use Illuminate\Contracts\Queue\ShouldBeEncrypted;
use Illuminate\Contracts\Queue\ShouldQueue;
use Illuminate\Foundation\Queue\Queueable;
use Illuminate\Support\Facades\DB;
use Symfony\Component\Mailer\Exception\TransportExceptionInterface;

final class SendAccountLink implements ShouldQueue, ShouldBeEncrypted
{
    use Queueable;

    public function __construct(private int $userId, private string $purpose, private string $token, private string $locale) {}

    public function handle(): void
    {
        $user = User::whereKey($this->userId)->whereNull('closed_at')->first();
        $present = DB::table('account_codes')->where('user_id', $this->userId)->where('purpose', $this->purpose)
            ->where('hash', hash('sha256', $this->token))->where('expires_at', '>', now())->exists();
        if (! $user || ! $present) {
            return;
        }
        $locale = $this->locale === 'en' ? 'en' : 'ru';
        $purpose = $this->purpose;
        $url = rtrim(config('app.url'), '/').'/account/'.$purpose.'?token='.$this->token.'&locale='.$locale;
        $copy = __('account-mail.'.$purpose, [], $locale);
        try {
            AccountMail::for($user->email)->send(
                ['html' => 'mail.account-link', 'text' => 'mail.account-link-text'],
                compact('locale', 'purpose', 'url', 'copy'),
                fn ($message) => $message->to($user->email)->subject($copy['subject']),
            );
        } catch (TransportExceptionInterface) {
            // Providers may include addresses or delivery details in their SMTP errors.
            throw new \RuntimeException('account_mail_transport_failed');
        }
    }

    public function failed(): void
    {
        logger()->warning('account_mail_failed', ['purpose' => $this->purpose]);
    }
}
