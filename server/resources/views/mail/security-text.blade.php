{!! __('account-mail.brand', [], $locale)."\n\n".$copy['title']."\n\n".$copy['intro']."\n" !!}
@foreach($details as $key => $value)
{!! ($key === 'code' ? $value : __('security-mail.fields.'.$key, [], $locale).' · '.$value)."\n" !!}
@endforeach
@if($url)
{!! "\n".$url."\n" !!}
@endif
@if($purpose === 'new_login')
{!! "\nIP Geolocation by DB-IP: https://db-ip.com/\n" !!}
@endif
