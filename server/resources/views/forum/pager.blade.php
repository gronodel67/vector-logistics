@if($rows->previousPageUrl() || $rows->nextPageUrl())
<nav class="forum-actions forum-pagination" aria-label="{{ __('forum.sections') }}">
    @if($rows->previousPageUrl())<a class="button" rel="prev" href="{{ $rows->previousPageUrl() }}">{{ __('forum.previous') }}</a>@endif
    @if($rows->nextPageUrl())<a class="button" rel="next" href="{{ $rows->nextPageUrl() }}">{{ __('forum.next') }}</a>@endif
</nav>
@endif
