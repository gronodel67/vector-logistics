<?php

use App\Http\Controllers\LeaderboardWeb;
use App\Http\Controllers\LeaderboardModerationWeb;
use App\Http\Middleware\BrowserAccount;
use App\Http\Middleware\EditorialSession;
use App\Http\Middleware\OnlineFeature;
use Illuminate\Support\Facades\Route;

Route::prefix('{locale}/leaderboard')->whereIn('locale', ['ru', 'en'])->name('leaderboard.')->group(function () {
    Route::get('/', [LeaderboardWeb::class, 'index'])->name('index');
    Route::get('/sign-in', [LeaderboardWeb::class, 'signIn'])->name('login');
    Route::get('/players/{handle}', [LeaderboardWeb::class, 'profile'])->where('handle', '[a-z0-9_]{3,24}')->name('profile');
    Route::middleware(BrowserAccount::class)->group(function () {
        Route::get('/challenges', [LeaderboardWeb::class, 'challenges'])->name('challenges');
        Route::post('/participation', [LeaderboardWeb::class, 'consent'])->name('consent');
        Route::post('/guest-visibility', [LeaderboardWeb::class, 'guestConsent'])->name('guest-consent');
        Route::get('/avatars/{profileId}/{avatarKey}', [LeaderboardWeb::class, 'avatar'])->whereUuid(['profileId', 'avatarKey'])->name('avatar');
    });
});

Route::middleware([OnlineFeature::class.':accounts,social,leaderboard', EditorialSession::class.':moderator,admin'])
    ->prefix('admin/leaderboard')->name('leaderboard.moderation.')->group(function () {
        Route::get('/', [LeaderboardModerationWeb::class, 'index'])->name('index');
        Route::post('/{profile}', [LeaderboardModerationWeb::class, 'change'])->whereUuid('profile')
            ->middleware('throttle:20,10,leaderboard-moderation:')->name('change');
    });
