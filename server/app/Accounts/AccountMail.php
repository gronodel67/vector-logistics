<?php

namespace App\Accounts;

use Illuminate\Mail\Mailer;
use Illuminate\Support\Facades\Mail;

final class AccountMail
{
    public static function for(string $recipient): Mailer
    {
        return app()->environment('staging') && config('mail.mailers.staging_test.host')
            && str_ends_with(strtolower($recipient), '@example.test')
            ? Mail::mailer('staging_test') : Mail::mailer();
    }
}
