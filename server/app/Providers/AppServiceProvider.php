<?php

namespace App\Providers;

use Illuminate\Cache\RateLimiting\Limit;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\RateLimiter;
use Illuminate\Support\ServiceProvider;

final class AppServiceProvider extends ServiceProvider
{
    public function boot(): void
    {
        foreach (array_keys(config('forum.limits', [])) as $action) {
            RateLimiter::for('forum-'.$action, function (Request $request) use ($action) {
                $limit = config('forum.limits.'.$action);
                $owner = $request->user() ? 'user:'.$request->user()->id : 'ip:'.$request->ip();

                return in_array($action, ['report','poll'], true) ? Limit::perDay($limit)->by($owner) : Limit::perMinute($limit)->by($owner);
            });
        }
        RateLimiter::for('player-search', fn (Request $request) => [
            Limit::perMinute(20)->by('account:'.$request->user()->id),
            Limit::perMinute(80)->by('source:'.$request->ip()),
        ]);
        RateLimiter::for('friend-request', fn (Request $request) => [
            Limit::perDay(10)->by('account:'.$request->user()->id),
            Limit::perDay(80)->by('source:'.$request->ip()),
        ]);
        RateLimiter::for('assistant-request', fn (Request $request) => [
            Limit::perMinute(max(1, config('online.ai.minute')))->by('account:'.$request->user()->id),
            Limit::perMinute(30)->by('source:'.$request->ip()),
        ]);
        RateLimiter::for('comment-write', fn (Request $request) => [
            Limit::perMinute(5)->by('account:'.$request->user()->id),
            Limit::perMinute(50)->by('source:'.$request->ip()),
        ]);
    }
}
