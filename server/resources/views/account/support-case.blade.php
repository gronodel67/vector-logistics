@extends('account.access')
@section('title', __('security.support_case'))
@section('access-form')
<h1>{{ __('security.support_case') }}</h1>
<p class="notice">{{ __('security.states.'.$case->state) }}</p>
@if($case->state === 'awaiting' || $case->state === 'open')
    <form class="panel form-grid" method="post" action="/account/support/{{ $case->id }}">
        @csrf
        <input type="hidden" name="access" value="{{ $access }}">
        @if($case->state === 'awaiting')
            <button class="button primary" name="operation" value="confirm">{{ __('security.confirm_contact') }}</button>
        @else
            <button class="button" name="operation" value="close">{{ __('security.close_case') }}</button>
        @endif
    </form>
@elseif(!$feedback)
    <form class="panel form-grid" method="post" action="/account/support/{{ $case->id }}">
        @csrf
        <input type="hidden" name="access" value="{{ $access }}">
        <label>{{ __('security.rating') }}
            <select name="rating" required>
                @for($rating = 5; $rating >= 1; $rating--)<option value="{{ $rating }}">{{ $rating }}</option>@endfor
            </select>
        </label>
        <label>{{ __('security.feedback') }} <textarea name="feedback" rows="3" maxlength="1000"></textarea></label>
        <button class="button" name="operation" value="feedback">{{ __('security.send_feedback') }}</button>
    </form>
@else
    <p>{{ __('security.feedback_saved') }}</p>
@endif
@endsection
