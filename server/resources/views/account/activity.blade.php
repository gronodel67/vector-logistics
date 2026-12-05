<section class="panel activity-panel">
    <h2>{{ __('profile.activity') }}</h2>
    <p>{{ __('profile.activity_total', ['count' => $heatmap['total']]) }}</p>
    <p class="activity-period">{{ __('profile.activity_period', ['first' => $heatmap['first'], 'last' => $heatmap['last']]) }}</p>
    <div class="activity-scroll" tabindex="0" role="region" aria-label="{{ __('profile.activity') }}">
        <div class="activity-grid" aria-hidden="true">
            @foreach($heatmap['weeks'] as $week)
                <div class="activity-week">
                    @foreach($week as $day)
                        @if($day)
                            @php($level = match (true) { $day['count'] === 0 => 0, $day['count'] === 1 => 1, $day['count'] <= 3 => 2, $day['count'] <= 7 => 3, default => 4 })
                            <span class="activity-day activity-level-{{ $level }}" data-activity-date="{{ $day['date'] }}" data-activity-count="{{ $day['count'] }}" title="{{ __('profile.activity_day', ['date' => $day['label'], 'count' => trans_choice('profile.activity_posts', $day['count'])]) }}"></span>
                        @else
                            <span class="activity-day"></span>
                        @endif
                    @endforeach
                </div>
            @endforeach
        </div>
    </div>
    <div class="activity-legend" aria-hidden="true">
        {{ __('profile.activity_low') }}
        @for($level = 0; $level < 5; $level++)<span class="activity-day activity-level-{{ $level }}"></span>@endfor
        {{ __('profile.activity_high') }}
    </div>
    @if($heatmap['total'])
        <details>
            <summary>{{ __('profile.activity_list') }}</summary>
            <ul>
                @foreach(array_reverse(array_merge(...array_values($heatmap['weeks']))) as $day)
                    @if($day && $day['count'])
                        <li><time datetime="{{ $day['date'] }}">{{ $day['label'] }}</time> · {{ trans_choice('profile.activity_posts', $day['count']) }}</li>
                    @endif
                @endforeach
            </ul>
        </details>
    @else
        <p>{{ __('profile.activity_empty') }}</p>
    @endif
</section>
