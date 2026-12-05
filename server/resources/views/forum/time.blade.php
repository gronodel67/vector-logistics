@if($value)
@php($date = \Illuminate\Support\Carbon::parse($value)->utc())
<time datetime="{{ $date->toISOString() }}" title="{{ $date->format('Y-m-d H:i:s') }} UTC" data-forum-time>{{ $date->format('Y-m-d H:i') }} UTC</time>
@endif
