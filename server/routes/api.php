<?php

use App\Http\Controllers\ContentApi;
use App\Http\Middleware\OnlineFeature;
use Illuminate\Support\Facades\Route;

Route::get('/capabilities', [ContentApi::class, 'capabilities']);
Route::middleware(OnlineFeature::class.':help')->group(function () {
    Route::get('/help/manifest', [ContentApi::class, 'manifest']);
    Route::get('/help/articles/{key}', [ContentApi::class, 'article'])->where('key', '[a-z0-9-]{1,100}');
    Route::get('/help/search', [ContentApi::class, 'search']);
});
Route::middleware(OnlineFeature::class.':news')->group(function () {
    Route::get('/news', [ContentApi::class, 'news']);
    Route::get('/news/{slug}', [ContentApi::class, 'story'])->where('slug', '[a-z0-9-]{1,100}');
});
require __DIR__.'/accounts.php';
require __DIR__.'/statistics.php';
require __DIR__.'/cloud.php';
require __DIR__.'/assistant.php';
require __DIR__.'/leaderboard.php';
