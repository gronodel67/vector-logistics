@extends('layout')
@php($ru = app()->isLocale('ru'))
@section('title', $ru ? 'Жалобы' : 'Reports')
@section('body')
<h1>{{ $ru ? 'Жалобы' : 'Reports' }}</h1>
<div class="actions">
    @if(auth()->user()->role === 'admin')<a class="button" href="/admin">{{ $ru ? 'Редакция' : 'Editorial' }}</a>@endif
    @if(config('online.features.accounts'))<a class="button" href="/admin/recovery">{{ __('security.support_queue') }}</a>@endif
    @if(\App\Leaderboard\Leaderboard::enabled())<a class="button" href="{{ route('leaderboard.moderation.index', ['lang' => app()->getLocale()]) }}">{{ __('leaderboard.moderation.title') }}</a>@endif
    <form method="post" action="{{ route('editor.logout') }}">@csrf<button class="button">{{ $ru ? 'Выйти' : 'Sign out' }}</button></form>
</div>
@forelse($reports as $report)
<article class="panel">
    <h2>{{ $ru ? 'Запись' : 'Comment' }} {{ $report->comment_id }} · {{ $ru ? 'версия' : 'revision' }} {{ $report->revision }}</h2>
    <p>{{ $report->reason }}</p>
    <blockquote class="plain-text">{{ $report->snapshot }}</blockquote>
    <form method="post" action="/admin/reports/{{ $report->id }}">
        @csrf
        <button name="action" value="hide">{{ $ru ? 'Скрыть запись' : 'Hide comment' }}</button>
        <button name="action" value="dismiss">{{ $ru ? 'Отклонить жалобу' : 'Dismiss report' }}</button>
    </form>
</article>
@empty
<p>{{ $ru ? 'Открытых жалоб нет.' : 'No open reports.' }}</p>
@endforelse
{{ $reports->links('content.pagination') }}
@endsection
