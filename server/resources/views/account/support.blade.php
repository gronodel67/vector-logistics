@extends('account.access')
@section('title', __('security.support'))
@section('access-form')
<h1>{{ __('security.support') }}</h1>
<p>{{ __('security.support_hint') }}</p>
<form class="panel form-grid" method="post" action="/account/support" enctype="multipart/form-data">
    @csrf
    <label>{{ __('security.original_email') }} <input name="email" type="email" required maxlength="254" value="{{ old('email') }}"></label>
    <label>{{ __('security.contact') }} <input name="contact" type="email" required maxlength="254" value="{{ old('contact') }}"></label>
    <label>{{ __('security.description') }} <textarea name="description" rows="5" minlength="20" maxlength="3000" required>{{ old('description') }}</textarea></label>
    <label>{{ __('security.image') }} <input type="file" name="image" accept="image/jpeg,image/png,image/webp" aria-describedby="support-image-note"></label>
    <p class="field-hint" id="support-image-note">{{ __('security.image_rules') }}</p>
    <button class="button primary">{{ __('security.submit_case') }}</button>
</form>
@endsection
