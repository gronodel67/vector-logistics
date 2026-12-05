<section class="forum-panel forum-poll" aria-labelledby="poll-title">
    <p class="forum-chip">{{ __("forum.poll_{$poll['poll']->state}") }}</p>
    <h2 id="poll-title">{{ $poll['poll']->question }}</h2>
    <p>{{ __('forum.ends') }} · @include('forum.time', ['value' => $poll['poll']->closes_at])</p>
    @if($canWrite && $poll['poll']->state === 'open')
    <form method="post" action="{{ route('forum.vote', ['id' => $topic->id]) }}">
        @csrf @method('PUT')
    @endif
    <ul class="forum-ballot">
    @foreach($poll['options'] as $option)
        <li @class(['forum-vote-option','forum-vote-chosen' => $poll['choice'] === $option->id])>
            @if($canWrite && $poll['poll']->state === 'open')
                <label><input type="radio" name="option" value="{{ $option->id }}" @checked($poll['choice'] === $option->id) required>{{ $option->label }}</label>
            @else <span>{{ $option->label }}</span> @endif
            @if(isset($option->count))
                <span>{{ $option->count }} · {{ number_format($option->percent, 1, app()->getLocale() === 'ru' ? ',' : '.', '') }}%</span>
                <progress aria-label="{{ $option->label }}" max="100" value="{{ $option->percent }}">{{ $option->percent }}%</progress>
            @endif
        </li>
    @endforeach
    </ul>
    @if($canWrite && $poll['poll']->state === 'open')
        <button class="primary">{{ __('forum.vote') }}</button>
    </form>
    @if($poll['choice'])
        <form method="post" action="{{ route('forum.vote', ['id' => $topic->id]) }}">@csrf @method('DELETE')<button>{{ __('forum.clear_vote') }}</button></form>
    @endif
    @endif
    <p>{{ $poll['total'] === null ? __('forum.vote_to_view') : ($poll['total'] ? __('forum.votes', ['count' => $poll['total']]) : __('forum.no_votes')) }}</p>
</section>
