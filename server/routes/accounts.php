<?php

use App\Http\Controllers\AccountApi;
use App\Http\Controllers\CommentApi;
use App\Http\Controllers\SocialApi;
use App\Http\Middleware\GameAccount;
use App\Http\Middleware\OnlineFeature;
use Illuminate\Support\Facades\Route;

Route::middleware(OnlineFeature::class.':accounts')->group(function () {
    Route::post('/auth/register', [AccountApi::class, 'register'])->middleware('throttle:5,15,register:');
    Route::post('/auth/login', [AccountApi::class, 'login'])->middleware('throttle:30,15,login-ip:');
    Route::post('/auth/password/forgot', [AccountApi::class, 'forgot'])->middleware('throttle:5,15,forgot:');
    Route::middleware(['auth:sanctum', GameAccount::class.':issued'])->group(function () {
        Route::get('/me', [AccountApi::class, 'me']);
        Route::post('/auth/logout', [AccountApi::class, 'logout']);
        Route::post('/auth/verification/resend', [AccountApi::class, 'resend'])->middleware('throttle:5,15,resend:');
        Route::get('/me/sessions', [AccountApi::class, 'sessions']);
        Route::delete('/me/sessions/{id}', [AccountApi::class, 'revokeSession']);
        Route::post('/me/export', [AccountApi::class, 'export'])->middleware('throttle:2,5,export:');
        Route::delete('/me', [AccountApi::class, 'close'])->middleware('throttle:5,15,close:');
    });
    Route::middleware(['auth:sanctum', GameAccount::class, OnlineFeature::class.':social'])->group(function () {
        Route::patch('/me/profile', [SocialApi::class, 'updateProfile']);
        Route::get('/profiles/{handle}', [SocialApi::class, 'profile'])->where('handle', '[A-Za-z0-9_]{3,24}');
        Route::get('/players', [SocialApi::class, 'players'])->middleware('throttle:player-search');
        Route::get('/me/friends', [SocialApi::class, 'friends']);
        Route::post('/me/friend-requests', [SocialApi::class, 'addFriend'])->middleware('throttle:friend-request');
        Route::post('/me/friend-requests/{id}/{action}', [SocialApi::class, 'action'])->whereNumber('id')
            ->whereIn('action', ['accept', 'decline', 'cancel']);
        Route::delete('/me/friends/{id}', [SocialApi::class, 'removeFriend'])->whereNumber('id');
        Route::get('/me/blocks', [SocialApi::class, 'blocks']);
        Route::post('/me/blocks', [SocialApi::class, 'block']);
        Route::delete('/me/blocks/{id}', [SocialApi::class, 'unblock'])->whereUuid('id');
        Route::get('/profiles/{id}/comments', [CommentApi::class, 'index'])->whereUuid('id');
        Route::post('/profiles/{id}/comments', [CommentApi::class, 'create'])->whereUuid('id')->middleware('throttle:comment-write');
        Route::patch('/comments/{id}', [CommentApi::class, 'update'])->whereNumber('id')->middleware('throttle:comment-write');
        Route::delete('/comments/{id}', [CommentApi::class, 'delete'])->whereNumber('id');
        Route::post('/comments/{id}/reports', [CommentApi::class, 'report'])->whereNumber('id')->middleware('throttle:comment-write');
    });
});
