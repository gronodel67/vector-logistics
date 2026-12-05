@if($about)<p class="profile-about">{{ $about }}</p>@endif
@if($birthDate)
    <p>{{ __('profile.birth_date') }} · <time datetime="{{ $birthDate }}">{{ \Carbon\CarbonImmutable::parse($birthDate)->locale(app()->getLocale())->isoFormat('LL') }}</time></p>
@endif
@if($website)
    <p>{{ __('profile.website') }} · <a href="{{ $website }}" rel="ugc nofollow noopener noreferrer">{{ parse_url($website, PHP_URL_HOST) }}</a></p>
@endif
