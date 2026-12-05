@php($support = config('forum.support'))
@if(is_string($support) && (preg_match('~^/(?!/)[a-zA-Z0-9/_-]+$~D', $support) || preg_match('~^https://[a-zA-Z0-9.-]+(?::[0-9]{1,5})?(?:/[a-zA-Z0-9/_-]*)?$~D', $support)))
    <a href="{{ preg_replace('~^/(ru|en)/help$~', '/'.app()->getLocale().'/help', $support) }}">{{ __('forum.support') }}</a>
@endif
