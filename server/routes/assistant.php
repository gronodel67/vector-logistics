<?php

use App\Http\Controllers\AssistantApi;
use App\Http\Middleware\GameAccount;
use App\Http\Middleware\OnlineFeature;
use Illuminate\Support\Facades\Route;

Route::middleware([OnlineFeature::class.':accounts,help,assistant', 'auth:sanctum', GameAccount::class])
    ->prefix('/assistant/requests')->group(function () {
        Route::post('/', [AssistantApi::class, 'create'])->middleware('throttle:assistant-request');
        Route::get('/{id}', [AssistantApi::class, 'show'])->whereUuid('id');
        Route::delete('/{id}', [AssistantApi::class, 'cancel'])->whereUuid('id');
    });
