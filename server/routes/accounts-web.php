<?php

use App\Http\Controllers\AccountWeb;
use App\Http\Controllers\AccountSecurityWeb;
use App\Http\Controllers\AccountSupportWeb;
use App\Http\Controllers\ModerationWeb;
use App\Http\Controllers\PlayerPortal;
use App\Http\Controllers\PlayerProfile;
use App\Http\Middleware\BrowserAccount;
use App\Http\Middleware\EditorialSession;
use App\Http\Middleware\OnlineFeature;
use Illuminate\Support\Facades\Route;

Route::get('/avatars/{key}', [PlayerProfile::class, 'avatar'])->whereUuid('key')->name('player.avatar');
Route::get('/account/login/code', [AccountWeb::class, 'loginCode']);
Route::post('/account/login/code', [AccountWeb::class, 'confirmLogin'])->middleware('throttle:25,10,login-code:');
Route::get('/account/security/{action}', [AccountSecurityWeb::class, 'link'])->whereIn('action', ['sign-out', 'backup-reset']);
Route::post('/account/security/{action}', [AccountSecurityWeb::class, 'act'])
    ->whereIn('action', ['sign-out', 'backup-reset'])->middleware('throttle:15,10,security-action:');

Route::prefix('account')->middleware(OnlineFeature::class.':accounts')->group(function () {
    Route::view('/support', 'account.support');
    Route::post('/support', [AccountSupportWeb::class, 'submit'])->middleware('throttle:5,30,recovery-submit:');
    Route::get('/support/{id}', [AccountSupportWeb::class, 'show'])->whereUuid('id');
    Route::post('/support/{id}', [AccountSupportWeb::class, 'customer'])->whereUuid('id')->middleware('throttle:20,10,recovery-case:');
    Route::get('/support-reset', [AccountSupportWeb::class, 'reset']);
    Route::post('/support-reset', [AccountSupportWeb::class, 'complete'])->middleware('throttle:15,10,recovery-reset:');
    Route::view('/login', 'account.login');
    Route::post('/login', [AccountWeb::class, 'login'])->middleware('throttle:5,15,web-login:');
    Route::post('/logout', [AccountWeb::class, 'logout']);
    Route::view('/register', 'account.entry', ['purpose' => 'register']);
    Route::post('/register', [AccountWeb::class, 'register'])->middleware('throttle:5,15,register:');
    Route::view('/forgot', 'account.entry', ['purpose' => 'forgot']);
    Route::post('/forgot', [AccountWeb::class, 'forgot'])->middleware('throttle:5,15,forgot:');
    Route::get('/{purpose}', [AccountWeb::class, 'link'])->whereIn('purpose', ['verify', 'reset']);
    Route::post('/{purpose}', [AccountWeb::class, 'complete'])->whereIn('purpose', ['verify', 'reset'])->middleware('throttle:10,15,account-link:');
    Route::middleware(BrowserAccount::class.':issued')->group(function () {
        Route::get('/', [AccountWeb::class, 'index']);
        Route::post('/resend', [AccountWeb::class, 'resend'])->middleware('throttle:5,15,resend:');
        Route::post('/sessions/{id}', [AccountWeb::class, 'revokeSession'])->whereNumber('id');
        Route::post('/sessions/browser/{id}', [AccountWeb::class, 'revokeBrowserSession'])->where('id', '[a-f0-9]{64}');
        Route::post('/sessions/all', [AccountWeb::class, 'revokeAllSessions']);
        Route::post('/export', [AccountWeb::class, 'export'])->middleware('throttle:2,5,export:');
        Route::post('/close', [AccountWeb::class, 'close'])->middleware('throttle:5,15,close:');
    });
    Route::middleware(BrowserAccount::class)->group(function () {
        Route::get('/security', [AccountSecurityWeb::class, 'index']);
        Route::prefix('security')->controller(AccountSecurityWeb::class)->middleware('throttle:12,10,settings-action:')->group(function () {
            Route::post('/totp/start', 'startTotp');
            Route::post('/totp/confirm', 'confirmTotp');
            Route::post('/totp/codes', 'replaceCodes');
            Route::post('/totp/disable', 'disableTotp');
            Route::post('/backup/start', 'startBackup');
            Route::post('/backup/confirm', 'confirmBackup');
            Route::post('/backup/remove', 'removeBackup');
            Route::post('/game-code', 'gameCode');
        });
        Route::post('/profile/details', [PlayerProfile::class, 'details']);
        Route::post('/profile/avatar', [PlayerProfile::class, 'uploadAvatar'])->middleware('throttle:8,1,profile-avatar:');
        Route::delete('/profile/avatar', [PlayerProfile::class, 'removeAvatar']);
    });
    Route::middleware(BrowserAccount::class)->prefix('portal')->group(function () {
        Route::get('/friends', [PlayerPortal::class, 'friends'])->middleware(OnlineFeature::class.':social');
        Route::get('/players', [PlayerPortal::class, 'players'])->middleware([OnlineFeature::class.':social', 'throttle:player-search']);
        Route::get('/profile/{handle}', [PlayerPortal::class, 'profile'])->where('handle', '[A-Za-z0-9_]{3,24}')
            ->middleware(OnlineFeature::class.':social');
        Route::get('/statistics/{id?}', [PlayerPortal::class, 'statistics'])->whereUuid('id')->middleware(OnlineFeature::class.':statistics');
        Route::get('/cloud/{id?}', [PlayerPortal::class, 'cloud'])->whereUuid('id')->middleware(OnlineFeature::class.':cloud');
        Route::get('/assistant', [PlayerPortal::class, 'assistant'])->middleware(OnlineFeature::class.':help,assistant');
    });
    require __DIR__.'/browser-operations.php';
});
Route::middleware([OnlineFeature::class.':accounts', EditorialSession::class.':moderator,admin'])
    ->prefix('admin/recovery')->controller(AccountSupportWeb::class)->group(function () {
        Route::get('/', 'queue');
        Route::get('/{id}', 'review')->whereUuid('id');
        Route::get('/{id}/image', 'image')->whereUuid('id');
        Route::post('/{id}', 'decision')->whereUuid('id')->middleware('throttle:20,10,recovery-review:');
    });
Route::middleware(EditorialSession::class.':moderator,admin')->prefix('admin/reports')->group(function () {
    Route::get('/', [ModerationWeb::class, 'index']);
    Route::post('/{id}', [ModerationWeb::class, 'resolve'])->whereNumber('id');
});
