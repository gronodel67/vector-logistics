<?php

use App\Content\Editorial;
use App\Models\User;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\Schedule;
use PragmaRX\Google2FA\Google2FA;

Schedule::call(fn () => app(Editorial::class)->publishDue())->name('editorial-publish')->everyMinute()->withoutOverlapping();

Artisan::command('online:editor {email} {role=admin}', function () {
    $email = mb_strtolower(trim($this->argument('email')));
    $role = $this->argument('role');
    if (! filter_var($email, FILTER_VALIDATE_EMAIL) || ! in_array($role, ['admin', 'editor', 'moderator'], true) ||
        User::whereEmail($email)->exists()) {
        $this->error('Укажите уникальную почту и допустимую роль.');
        return 1;
    }
    $password = $this->secret('Пароль');
    if (! is_string($password) || mb_strlen($password) < 12 || mb_strlen($password) > 128 ||
        $password !== $this->secret('Повторите пароль')) {
        $this->error('Введите одинаковый пароль длиной 12–128 символов.');
        return 1;
    }
    $secret = (new Google2FA())->generateSecretKey();
    $user = new User(['name' => $role, 'email' => $email, 'password' => $password]);
    $user->forceFill(['role' => $role, 'email_verified_at' => now(), 'totp_secret' => $secret])->save();
    $this->line('Добавьте в приложение TOTP (SHA-1, 6 цифр, 30 секунд): '.$secret);

    return 0;
});
Schedule::command('online:maintain')->everyMinute()->withoutOverlapping();
require __DIR__.'/forum-console.php';
require __DIR__.'/leaderboard-console.php';
