<?php

namespace App\Jobs;

use App\Accounts\AccountMail;
use Illuminate\Contracts\Queue\ShouldBeEncrypted;
use Illuminate\Contracts\Queue\ShouldQueue;
use Illuminate\Foundation\Queue\Queueable;
use Symfony\Component\Mailer\Exception\TransportExceptionInterface;

final class SendSecurityMail implements ShouldQueue, ShouldBeEncrypted
{
    use Queueable;

    public function __construct(
        private string $recipient,
        private string $purpose,
        private string $locale,
        private ?string $url = null,
        private array $details = [],
    ) {}

    public static function send(string $recipient, string $purpose, ?string $url = null, array $details = [], ?string $locale = null): void
    {
        self::dispatch($recipient, $purpose, $locale ?? app()->getLocale(), $url, $details)->onQueue('system')->afterCommit();
    }

    public function handle(): void
    {
        $locale = $this->locale === 'en' ? 'en' : 'ru';
        $purpose = $this->purpose;
        $url = $this->url;
        $copy = __('security-mail.'.$purpose, [], $locale);
        $details = $this->details;
        try {
            AccountMail::for($this->recipient)->send(
                ['html' => 'mail.security', 'text' => 'mail.security-text'],
                compact('locale', 'purpose', 'url', 'copy', 'details'),
                fn ($message) => $message->to($this->recipient)->subject($copy['title']),
            );
        } catch (TransportExceptionInterface) {
            throw new \RuntimeException('security_mail_transport_failed');
        }
    }

    public function failed(): void
    {
        logger()->warning('security_mail_failed', ['purpose' => $this->purpose]);
    }
}
