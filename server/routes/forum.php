<?php

use App\Http\Controllers\ForumAdmin;
use App\Http\Controllers\ForumWeb;
use App\Http\Controllers\ForumWrite;
use App\Http\Middleware\EditorialSession;
use App\Http\Middleware\ForumSession;
use Illuminate\Support\Facades\Route;

Route::prefix('{locale}/forum')->where(['locale' => 'ru|en', 'id' => '[1-9][0-9]{0,17}'])->name('forum.')->group(function () {
    Route::get('/t/{id}/edit', [ForumWeb::class, 'editTopic'])->middleware(ForumSession::class.':member')->name('edit_topic');
    Route::get('/t/{id}/reply', [ForumWeb::class, 'replyForm'])->middleware(ForumSession::class.':member')->name('reply_form');
    Route::middleware(ForumSession::class)->controller(ForumWeb::class)->group(function () {
        Route::get('/', 'index')->name('index');
        Route::get('/c/{key}', 'category')->where('key', '[a-z0-9_]{1,32}')->name('category');
        Route::get('/tags/{key}', 'tag')->where('key', '[a-z0-9_]{1,32}')->name('tag');
        Route::get('/t/{id}/{slug?}', 'topic')->where('slug', '[a-z0-9-]{1,120}')->name('topic');
        Route::get('/post/{id}', 'post')->name('post');
        Route::get('/tracker', 'tracker')->name('tracker');
        Route::get('/tracker/latest', 'latest')->middleware('throttle:forum-search')->name('latest');
        Route::get('/polls', 'polls')->name('polls');
        Route::get('/search', 'search')->middleware('throttle:forum-search')->name('search');
        Route::get('/rules', 'rules')->name('rules');
        Route::get('/u/{handle}', 'profile')->where('handle', '[a-z0-9_]{3,24}')->name('profile');
    });
    Route::middleware(ForumSession::class.':member')->controller(ForumWeb::class)->group(function () {
        Route::get('/new', 'newTopic')->name('new');
        Route::get('/post/{id}/edit', 'edit')->name('edit');
        Route::get('/post/{id}/history', 'history')->name('history');
        Route::get('/t/{id}/poll/request', 'pollRequest')->name('poll_request');
        Route::get('/me', 'me')->name('me');
        Route::get('/me/drafts', 'drafts')->name('drafts');
        Route::get('/me/subscriptions', 'subscriptions')->name('subscriptions');
        Route::get('/me/notifications', 'notifications')->name('notifications');
        Route::get('/me/notifications/unread-count', 'unread')->name('unread');
        Route::get('/me/sanctions', 'sanctions')->name('sanctions');
    });
    Route::middleware(ForumSession::class.':member')->controller(ForumWrite::class)->group(function () {
        Route::put('/t/{id}/read', 'read')->name('read');
        Route::post('/me/notifications/read', 'readNotification')->name('read_notification');
    });
    Route::middleware(ForumSession::class.':write')->controller(ForumWrite::class)->group(function () {
        Route::post('/rules', 'accept')->name('accept');
        Route::post('/me', 'profile')->name('save_profile');
        Route::post('/me/title', 'selectTitle')->name('select_title');
        Route::post('/topics', 'create')->middleware('throttle:forum-topic')->name('create');
        Route::post('/t/{id}/posts', 'reply')->middleware('throttle:forum-reply')->name('reply');
        Route::patch('/post/{id}', 'edit')->name('save_edit');
        Route::post('/drafts', 'draft')->name('save_draft');
        Route::put('/drafts/{draft}', 'draft')->whereUuid('draft')->name('update_draft');
        Route::delete('/drafts/{draft}', 'deleteDraft')->whereUuid('draft')->name('delete_draft');
        Route::post('/preview', 'preview')->middleware('throttle:forum-preview')->name('preview');
        Route::post('/t/{id}/poll/{action}', 'poll')->whereIn('action', ['submit','withdraw','edit'])->name('poll_action');
        Route::match(['PUT','DELETE'], '/t/{id}/vote', 'vote')->middleware('throttle:forum-vote')->name('vote');
        Route::match(['PUT','DELETE'], '/post/{id}/reaction', 'reaction')->middleware('throttle:forum-reaction')->name('reaction');
        Route::match(['PUT','DELETE'], '/t/{id}/subscription', 'subscription')->name('subscription');
        Route::put('/t/{id}/solution', 'solution')->name('solution');
        Route::post('/post/{id}/reports', 'report')->middleware('throttle:forum-report')->name('report');
    });
});

Route::prefix('admin/forum')->where(['id' => '[1-9][0-9]{0,17}'])->name('forum.admin.')
    ->middleware([ForumSession::class.':feature', EditorialSession::class.':moderator,admin', ForumSession::class.':staff'])->controller(ForumAdmin::class)->group(function () {
        Route::get('/', 'index')->name('index');
        Route::post('/polls/{id}/decision', 'poll')->name('poll');
        Route::post('/reports/{id}/resolve', 'report')->name('report');
        Route::post('/topics/{id}', 'topic')->name('topic');
        Route::post('/posts/{id}', 'post')->name('post');
        Route::post('/posts/{id}/recognition', 'recognition')->name('recognition');
        Route::post('/sanctions', 'sanction')->name('sanction');
        Route::post('/catalog/{type}', 'catalog')->whereIn('type', ['category','tag','reaction','title','rules'])->name('catalog');
        Route::post('/reputation/reverse', 'reverse')->name('reverse_form');
        Route::post('/reputation/{id}/reverse', 'reverse')->name('reverse');
    });
