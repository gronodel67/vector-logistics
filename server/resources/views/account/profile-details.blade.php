<section class="panel" id="avatar">
    <div class="player-identity">
        @include('account.avatar', ['avatarKey' => $profile['avatarKey'], 'playerName' => $profile['displayName'], 'large' => true])
        <h2>{{ __('profile.avatar') }}</h2>
    </div>
    <form class="form-grid" method="post" action="/account/profile/avatar" enctype="multipart/form-data">
        @csrf
        <p class="field-hint" id="avatar-requirements">{{ __('profile.avatar_requirements') }}</p>
        <label>{{ __('profile.avatar') }} <input type="file" name="avatar" accept="image/jpeg,image/png,image/webp" aria-describedby="avatar-requirements" required></label>
        <button class="button primary">{{ __('profile.upload') }}</button>
    </form>
    @if($profile['avatarKey'])
        <form method="post" action="/account/profile/avatar">@csrf @method('DELETE')<button class="button">{{ __('profile.remove') }}</button></form>
    @endif
</section>
<section class="panel" id="profile-details">
    <h2>{{ __('profile.details') }}</h2>
    <form class="form-grid" method="post" action="/account/profile/details">
        @csrf
        <label>{{ __('profile.about') }} <textarea name="about" rows="4" maxlength="1200">{{ old('about', $profile['about']) }}</textarea></label>
        <label>{{ __('profile.birth_date') }} <input type="date" name="birth_date" autocomplete="bday" min="1900-01-01" max="{{ now()->toDateString() }}" value="{{ old('birth_date', $profile['birthDate']) }}"></label>
        <input type="hidden" name="show_birth_date" value="0">
        <label class="check"><input type="checkbox" name="show_birth_date" value="1" @checked(old('show_birth_date', $profile['showBirthDate']))> {{ __('profile.show_birth_date') }}</label>
        <label>{{ __('profile.website') }} <input type="url" name="website" autocomplete="url" maxlength="500" placeholder="https://example.com" value="{{ old('website', $profile['website']) }}"></label>
        <button class="button primary">{{ __('profile.save') }}</button>
    </form>
</section>
