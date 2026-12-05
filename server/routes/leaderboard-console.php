<?php

use App\Leaderboard\Attempts;
use App\Models\User;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\Schedule;
use Illuminate\Support\Str;

Artisan::command('online:leaderboard-work {--once}', function (Attempts $attempts) {
    do {
        $worked = $attempts->work();
        if ($this->option('once')) return 0;
        if (! $worked) sleep(2);
    } while (true);
});

Artisan::command('online:leaderboard-clean', function (Attempts $attempts) {
    $attempts->cleanup();
});

Artisan::command('online:leaderboard-decision {attempt} {operator} {action}', function (Attempts $attempts) {
    $id = $this->argument('attempt');
    $action = $this->argument('action');
    $operator = User::whereEmail($this->argument('operator'))->first();
    $reason = trim((string) $this->ask('Причина изменения зачёта'));
    if (! Str::isUuid($id) || ! $operator || ! in_array($action, ['cancel', 'restore'], true) ||
        $reason === '' || mb_strlen($reason) > 160) return 1;
    $attempts->decide($operator, $id, $action === 'restore', $reason);
});

Schedule::command('online:leaderboard-clean')->hourly()->withoutOverlapping();
