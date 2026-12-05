@extends('layout')
@section('title', __('leaderboard.challenges'))
@section('body')
<a class="button" href="{{ $base }}?difficulty={{ $difficulty }}">{{ __('leaderboard.back') }}</a>
<h1>{{ __('leaderboard.challenges') }} · {{ __('leaderboard.'.$difficulty) }}</h1>
@if($data['participation']['state'] === 'banned')
<p>{{ __('leaderboard.banned') }}</p>
@else
<p>{{ __('leaderboard.openGame') }}</p>
<ul>
    @foreach(collect($data['challenges'])->groupBy('product') as $product => $challenges)
        @foreach($challenges as $challenge)
        <li>{{ __('leaderboard.'.$product) }} {{ $loop->iteration }} · {{ $challenge['quantity'] }} ·
            {{ __('leaderboard.days', ['days' => intdiv($challenge['deadlineTicks'], $data['dayTicks'])]) }}
            @if($data['participation']['enabled'] && $challenge['bestTicks'])
                · {{ __('leaderboard.best') }} {{ __('leaderboard.days', ['days' => round($challenge['bestTicks'] / $data['dayTicks'], 1)]) }}
            @endif
        </li>
        @endforeach
    @endforeach
</ul>
@endif
@endsection
