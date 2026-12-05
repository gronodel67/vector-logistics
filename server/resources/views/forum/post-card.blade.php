<article class="forum-panel forum-post" id="post-{{ $post->id }}" tabindex="-1">
    <header class="forum-post-head">
        <div>
            <strong>@include('forum.author', ['name' => $post->author_name, 'handle' => $post->author_handle, 'avatarKey' => $post->author_avatar_key])</strong>
            @if($post->{'author_title_'.app()->getLocale()})<span class="forum-chip">{{ $post->{'author_title_'.app()->getLocale()} }}</span>@endif
            @include('forum.time', ['value' => $post->published_at])
            @if($post->edited_at)<small>{{ __('forum.edited') }}</small>@endif
        </div>
        <a href="{{ route('forum.post', ['id' => $post->id]) }}" aria-label="{{ __('forum.post') }} {{ $post->seq }}">#{{ $post->seq }}</a>
    </header>
    @if($post->reply_to_post_id)
        <div class="forum-quote">
            @if($quote = $quotes->get($post->reply_to_post_id))
                <a href="{{ route('forum.post', ['id' => $quote->id]) }}">{{ __('forum.reply_to') }} · {{ $quote->author_name ?? __('forum.deleted') }}</a>
                <p>{{ \Illuminate\Support\Str::limit($quote->plain, 140) }}</p>
            @else {{ __('forum.missing') }} @endif
        </div>
    @endif
    @if($topic->solution_id === $post->id)<p class="forum-chip">{{ __('forum.solved') }}</p>@endif
    <div class="forum-markdown" lang="{{ $topic->language }}">{!! $post->html !!}</div>
    <div class="forum-actions forum-post-actions">
        @if($canWrite)
            <a href="{{ request()->fullUrlWithQuery(['reply' => $post->id]) }}#reply">{{ __('forum.reply') }}</a>
        @endif
        @if($canWrite && $post->user_id === $user && ($post->seq > 1 || $topic->kind !== 'poll') && \Illuminate\Support\Carbon::parse($post->published_at)->gt(now()->subMinutes(30)))
            <a href="{{ route('forum.edit', ['id' => $post->id]) }}">{{ __('forum.edit') }}</a>
        @endif
        @if(($post->user_id === $user || $staff) && $post->revision > 1)
            <a href="{{ route('forum.history', ['id' => $post->id]) }}">{{ __('forum.history') }}</a>
        @endif
        @if($staff)<a href="{{ route('forum.admin.index', ['tab' => 'post', 'item' => $post->id]) }}">{{ __('forum.moderation') }}</a>@endif
        @if($canWrite && $topic->category === 'help' && $post->seq > 1 && $post->user_id !== $topic->user_id && ($topic->user_id === $user || $staff))
            <form method="post" action="{{ route('forum.solution', ['id' => $topic->id]) }}">
                @csrf @method('PUT')
                <input type="hidden" name="post" value="{{ $topic->solution_id === $post->id ? '' : $post->id }}">
                <button>{{ $topic->solution_id === $post->id ? __('forum.remove_solution') : __('forum.solution') }}</button>
            </form>
        @endif
        @if($member && config('online.features.forum_write'))
            <details class="forum-inline-details">
                <summary>{{ __('forum.report') }}</summary>
                <form method="post" action="{{ route('forum.report', ['id' => $post->id]) }}">
                    @csrf
                    <input type="hidden" name="expected_revision" value="{{ $post->revision }}">
                    <label>{{ __('forum.code') }}<select name="code">@foreach(['spam','harassment','privacy','off_topic','other'] as $code)
                        <option value="{{ $code }}">{{ __('forum.'.$code) }}</option>@endforeach</select></label>
                    <label>{{ __('forum.detail') }}<textarea name="explanation" maxlength="500" rows="2"></textarea></label>
                    <button>{{ __('forum.send') }}</button>
                </form>
            </details>
        @endif
    </div>
    @include('forum.reactions')
</article>
