@if($book['previous'] || $book['next'])
    <nav class="book-turn" aria-label="{{ $ru ? 'Листание глав' : 'Chapter navigation' }}">
        @foreach(['prev' => $book['previous'], 'next' => $book['next']] as $direction => $chapter)
            @if($chapter)
                <a rel="{{ $direction }}" href="{{ route('content.detail', ['locale' => $locale, 'kind' => 'help', 'key' => $chapter->key] + $book['filters']) }}">
                    <small>{{ $direction === 'prev' ? ($ru ? '← Предыдущая глава' : '← Previous chapter') : ($ru ? 'Следующая глава →' : 'Next chapter →') }}</small>
                    <strong lang="{{ $chapter->locale }}">{{ $chapter->title }}</strong>
                </a>
            @endif
        @endforeach
    </nav>
@endif
