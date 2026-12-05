<?php

use App\Http\Controllers\StatisticsApi;
use App\Http\Middleware\GameAccount;
use App\Http\Middleware\OnlineFeature;
use Illuminate\Support\Facades\Route;

Route::middleware([OnlineFeature::class.':accounts,statistics', 'auth:sanctum', GameAccount::class])->group(function () {
    Route::post('/me/statistics/runs', [StatisticsApi::class, 'submit'])->middleware('throttle:30,1,statistics-submit:');
    Route::get('/me/statistics', [StatisticsApi::class, 'own']);
    Route::get('/profiles/{id}/statistics', [StatisticsApi::class, 'others'])->whereUuid('id');
});
