<?php

use App\Http\Controllers\AssistantApi;
use App\Http\Controllers\CloudApi;
use App\Http\Controllers\CommentApi;
use App\Http\Controllers\PlayerPortal;
use App\Http\Controllers\SocialApi;
use App\Http\Middleware\BrowserAccount;
use App\Http\Middleware\OnlineFeature;
use Illuminate\Support\Facades\Route;

Route::middleware(BrowserAccount::class)->prefix('ops')->group(function () {
    Route::middleware(OnlineFeature::class.':social')->group(function () {
        Route::patch('/profile', [SocialApi::class, 'updateProfile']);
        Route::post('/friend-requests', [SocialApi::class, 'addFriend'])->middleware('throttle:friend-request');
        Route::post('/friend-requests/{id}/{action}', [SocialApi::class, 'action'])
            ->whereNumber('id')->whereIn('action', ['accept', 'decline', 'cancel']);
        Route::delete('/friends/{id}', [SocialApi::class, 'removeFriend'])->whereNumber('id');
        Route::post('/blocks', [SocialApi::class, 'block']);
        Route::delete('/blocks/{id}', [SocialApi::class, 'unblock'])->whereUuid('id');
        Route::post('/profiles/{id}/comments', [CommentApi::class, 'create'])->whereUuid('id')->middleware('throttle:comment-write');
        Route::patch('/comments/{id}', [CommentApi::class, 'update'])->whereNumber('id')->middleware('throttle:comment-write');
        Route::delete('/comments/{id}', [CommentApi::class, 'delete'])->whereNumber('id');
        Route::post('/comments/{id}/reports', [CommentApi::class, 'report'])->whereNumber('id')->middleware('throttle:comment-write');
    });
    Route::middleware(OnlineFeature::class.':cloud')->prefix('cloud')->group(function () {
        Route::get('/{id}/versions', [CloudApi::class, 'versions'])->whereUuid('id');
        Route::get('/{id}/versions/{revision}/content', [PlayerPortal::class, 'download'])->whereUuid('id')->whereNumber('revision');
        Route::put('/{id}', [CloudApi::class, 'upload'])->whereUuid('id')->middleware('throttle:10,1,cloud-put:');
        Route::delete('/{id}', [CloudApi::class, 'delete'])->whereUuid('id');
        Route::post('/{id}/restore', [CloudApi::class, 'restore'])->whereUuid('id');
    });
    Route::middleware(OnlineFeature::class.':help,assistant')->prefix('assistant')->group(function () {
        Route::post('/', [AssistantApi::class, 'create'])->middleware('throttle:assistant-request');
        Route::get('/{id}', [AssistantApi::class, 'show'])->whereUuid('id');
        Route::delete('/{id}', [AssistantApi::class, 'cancel'])->whereUuid('id');
    });
});
