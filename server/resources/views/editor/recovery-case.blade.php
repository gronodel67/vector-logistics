@extends('layout')
@section('title', __('security.support_case'))
@section('body')
<p><a href="/admin/recovery">{{ __('security.support_queue') }}</a></p>
<h1>{{ __('security.support_case') }} · {{ substr($case->id, 0, 8) }}</h1>
<p class="notice">{{ __('security.states.'.$case->state) }}</p>
<div class="panel">
    <dl>
        <dt>{{ __('security.original_email') }}</dt><dd>{{ $details['email'] }}</dd>
        <dt>{{ __('security.contact') }}</dt><dd>{{ $details['contact'] }}</dd>
        <dt>{{ __('security.description') }}</dt><dd class="profile-about">{{ $details['description'] }}</dd>
    </dl>
    @if($details['image'])
        <a href="/admin/recovery/{{ $case->id }}/image">{{ __('security.image_open') }}</a>
    @endif
    @if(isset($details['reason']))<p><strong>{{ __('security.reason') }}</strong> · {{ $details['reason'] }}</p>@endif
    @if(isset($details['rating']))<p><strong>{{ __('security.feedback') }}</strong> · {{ $details['rating'] }}/5 {{ $details['feedback'] }}</p>@endif
</div>
@if($case->state === 'open')
    <form class="panel form-grid" method="post" action="/admin/recovery/{{ $case->id }}">
        @csrf
        <label>{{ __('security.reason') }} <textarea name="reason" minlength="5" maxlength="1000" required>{{ old('reason') }}</textarea></label>
        <label class="check"><input type="checkbox" name="confirm" value="1"> {{ __('security.approve_warning') }}</label>
        @if($case->user_id)
            <button class="button primary" name="decision" value="approve">{{ __('security.approve') }}</button>
        @endif
        <button class="button" name="decision" value="deny">{{ __('security.deny') }}</button>
    </form>
@endif
@endsection
