<?php

use App\Http\Controllers\ContentWeb;
use App\Http\Controllers\EditorialWeb;
use App\Http\Controllers\PortalWeb;
use App\Http\Middleware\EditorialSession;
use Illuminate\Support\Facades\Route;

Route::get('/', fn (\Illuminate\Http\Request $request) => redirect('/'.$request->getPreferredLanguage(['ru', 'en'])));
Route::get('/{locale}', [PortalWeb::class, 'landing'])->whereIn('locale', ['ru', 'en'])->name('portal.home');
Route::get('/{locale}/download', [PortalWeb::class, 'downloads'])->whereIn('locale', ['ru', 'en'])->name('portal.download');
Route::get('/downloads/{id}', [PortalWeb::class, 'artifact'])->where('id', '[a-z0-9][a-z0-9.-]{1,90}')->name('portal.artifact');
Route::get('/{locale}/{kind}', [ContentWeb::class, 'index'])->where(['locale' => 'ru|en', 'kind' => 'help|news'])->name('content.index');
Route::get('/{locale}/{kind}/{key}', [ContentWeb::class, 'detail'])->where([
    'locale' => 'ru|en', 'kind' => 'help|news', 'key' => '[a-z0-9-]{1,100}',
])->name('content.detail');
Route::get('/media/{id}', [ContentWeb::class, 'media'])->whereUuid('id')->name('content.media');

Route::prefix('admin')->group(function () {
    Route::view('/login', 'editor.login')->name('editor.login');
    Route::post('/login', [EditorialWeb::class, 'login'])->middleware('throttle:5,15,editor-login:');
    Route::post('/logout', [EditorialWeb::class, 'logout'])->name('editor.logout');
    Route::middleware(EditorialSession::class.':editor,admin')->group(function () {
        Route::get('/', [EditorialWeb::class, 'index'])->name('editor.index');
        Route::post('/revisions', [EditorialWeb::class, 'draft'])->name('editor.draft');
        Route::post('/render', [EditorialWeb::class, 'render'])->middleware('throttle:30,1,editor-render:')->name('editor.render');
        Route::get('/references', [EditorialWeb::class, 'references'])->middleware('throttle:30,1,editor-references:')->name('editor.references');
        Route::get('/revisions/{revision}', [EditorialWeb::class, 'preview'])->whereNumber('revision')->name('editor.preview');
        Route::post('/media', [EditorialWeb::class, 'upload'])->name('editor.upload');
        Route::get('/media/{id}', [ContentWeb::class, 'media'])->whereUuid('id')->defaults('preview', true)->name('editor.media');
    });
    Route::post('/revisions/{revision}/action', [EditorialWeb::class, 'act'])
        ->whereNumber('revision')->middleware(EditorialSession::class.':admin')->name('editor.act');
});
require __DIR__.'/accounts-web.php';
require __DIR__.'/forum.php';
require __DIR__.'/leaderboard-web.php';
