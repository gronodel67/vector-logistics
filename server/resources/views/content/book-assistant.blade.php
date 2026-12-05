@if($book['assistant'])
    <details class="book-assistant" id="guide-assistant">
        <summary>@include('portal.icon', ['icon' => 'help']) {{ $ru ? 'Помощник' : 'Assistant' }}</summary>
        <div class="book-assistant-panel">
            @if($book['player']?->email_verified_at)
                @include('account.assistant-form', ['context' => $book['key'], 'ruleset' => $book['filters']['ruleset'] ?? 'm4.1'])
            @elseif($book['player'])
                <p>{{ $ru ? 'Подтвердите почту, чтобы задать вопрос.' : 'Verify your email address to ask a question.' }}</p>
                <a class="button" href="/account?lang={{ $locale }}">{{ $ru ? 'Открыть кабинет' : 'Open account' }}</a>
            @else
                <p>{{ $ru ? 'Войдите, чтобы задать вопрос по игре.' : 'Sign in to ask a question about the game.' }}</p>
                <a class="button primary" href="/account/login?{{ http_build_query(['lang' => $locale, 'chapter' => $book['key'] ?? '/']) }}">{{ $ru ? 'Войти' : 'Sign in' }}</a>
            @endif
        </div>
    </details>
@endif
@push('scripts')<script type="module" src="{{ \App\Support\PortalAssets::url('book.js') }}"></script>@endpush
