@extends('layout')
@section('title', __('security.support_queue'))
@section('body')
<h1>{{ __('security.support_queue') }}</h1>
<nav class="actions">
    <a href="/admin/recovery" @if($state === 'open') aria-current="page" @endif>{{ __('security.states.open') }}</a>
    <a href="/admin/recovery?state=closed" @if($state === 'closed') aria-current="page" @endif>{{ __('security.closed_cases') }}</a>
    <a href="/admin/reports">{{ __('security.reports') }}</a>
</nav>
<ul class="panel">
    @forelse($cases as $case)
        <li><a href="/admin/recovery/{{ $case->id }}">{{ __('security.support_case') }} · {{ substr($case->id, 0, 8) }}</a>
            <span>{{ __('security.states.'.$case->state) }} · {{ $case->updated_at }}</span></li>
    @empty
        <li>{{ __('security.empty_queue') }}</li>
    @endforelse
</ul>
{{ $cases->links('content.pagination') }}
@endsection
