@if($paginator->hasPages())
<nav aria-label="{{ app()->getLocale() === 'ru' ? 'Страницы' : 'Pages' }}">
    @if($paginator->previousPageUrl())<a href="{{ $paginator->previousPageUrl() }}" rel="prev">{{ app()->getLocale() === 'ru' ? 'Назад' : 'Previous' }}</a>@endif
    <span>{{ $paginator->currentPage() }}</span>
    @if($paginator->nextPageUrl())<a href="{{ $paginator->nextPageUrl() }}" rel="next">{{ app()->getLocale() === 'ru' ? 'Далее' : 'Next' }}</a>@endif
</nav>
@endif
