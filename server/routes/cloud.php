<?php

use App\Http\Controllers\CloudApi;
use App\Http\Middleware\GameAccount;
use App\Http\Middleware\OnlineFeature;
use Illuminate\Support\Facades\Route;

Route::middleware([OnlineFeature::class.':accounts,cloud', 'auth:sanctum', GameAccount::class])->prefix('/cloud/slots')->group(function () {
    Route::get('/', [CloudApi::class, 'slots']);
    Route::get('/{id}/versions', [CloudApi::class, 'versions'])->whereUuid('id');
    Route::get('/{id}/versions/{revision}/content', [CloudApi::class, 'download'])->whereUuid('id')->whereNumber('revision');
    Route::put('/{id}', [CloudApi::class, 'upload'])->whereUuid('id')->middleware('throttle:10,1,cloud-put:');
    Route::delete('/{id}', [CloudApi::class, 'delete'])->whereUuid('id');
    Route::post('/{id}/restore', [CloudApi::class, 'restore'])->whereUuid('id');
});
