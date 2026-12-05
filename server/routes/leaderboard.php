<?php

use App\Http\Controllers\LeaderboardApi;
use App\Http\Middleware\GameAccount;
use App\Http\Middleware\OnlineFeature;
use Illuminate\Support\Facades\Route;

Route::middleware([OnlineFeature::class.':accounts,social,leaderboard', 'auth:sanctum', GameAccount::class])->group(function () {
    Route::get('/leaderboard', [LeaderboardApi::class, 'index'])->middleware('throttle:120,1,leaderboard-read:');
    Route::get('/leaderboard/challenges', [LeaderboardApi::class, 'challenges']);
    Route::get('/leaderboard/players/{profileId}', [LeaderboardApi::class, 'profile'])->whereUuid('profileId');
    Route::get('/leaderboard/avatars/{profileId}/{avatarKey}', [LeaderboardApi::class, 'avatar'])->whereUuid(['profileId', 'avatarKey']);
    Route::get('/me/leaderboard/participation', [LeaderboardApi::class, 'participation']);
    Route::put('/me/leaderboard/participation', [LeaderboardApi::class, 'consent'])->middleware('throttle:12,1,leaderboard-consent:');
    Route::post('/me/leaderboard/attempts', [LeaderboardApi::class, 'issue'])->middleware('throttle:30,1,leaderboard-issue:');
    Route::get('/me/leaderboard/attempts/{attemptId}', [LeaderboardApi::class, 'inspect'])->whereUuid('attemptId');
    Route::put('/me/leaderboard/attempts/{attemptId}/replay', [LeaderboardApi::class, 'upload'])
        ->whereUuid('attemptId')->middleware('throttle:10,60,leaderboard-upload:');
});
