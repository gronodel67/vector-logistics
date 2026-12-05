@php
    $counts = $reactionCounts->get($post->id, collect())->pluck('count', 'reaction');
    $choice = $reactionChoices[$post->id] ?? null;
    $eligible = $canWrite && $post->user_id !== $user;
@endphp
@if($counts->isNotEmpty())
<div class="forum-actions" aria-label="{{ __('forum.reactions') }}">
    @foreach($reactions->whereIn('key', $counts->keys()) as $reaction)
        <span class="forum-chip"><span aria-hidden="true">{{ $reaction->icon }}</span> {{ $reaction->{app()->getLocale()} }} {{ $counts[$reaction->key] }}
            @if(!$reaction->active || !$reaction->category) · {{ __('forum.inactive') }} @endif
            @if($choice === $reaction->key) · {{ __('forum.choice') }} @endif
        </span>
    @endforeach
</div>
@endif
@if($eligible)
<details class="forum-inline-details">
    <summary>{{ __('forum.reactions') }}</summary>
    <form class="forum-actions" method="post" action="{{ route('forum.reaction', ['id' => $post->id]) }}">
        @csrf @method('PUT')
        <input type="hidden" name="operation" value="{{ (string) \Illuminate\Support\Str::uuid() }}">
        <label>{{ __('forum.reactions') }}<select name="reaction" required>
            @foreach($reactions->where('active', true)->whereNotNull('category') as $reaction)
                <option value="{{ $reaction->key }}" @selected($choice === $reaction->key)>{{ $reaction->icon }} {{ $reaction->{app()->getLocale()} }}</option>
            @endforeach
        </select></label>
        <button>{{ __('forum.save') }}</button>
    </form>
    @if($choice)
        <form method="post" action="{{ route('forum.reaction', ['id' => $post->id]) }}">
            @csrf @method('DELETE')
            <button>{{ __('forum.remove') }}</button>
        </form>
    @endif
</details>
@endif
