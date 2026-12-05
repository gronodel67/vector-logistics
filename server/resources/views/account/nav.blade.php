<nav class="tabs" aria-label="{{ $ru ? 'Кабинет' : 'Account' }}" data-csrf="{{ csrf_token() }}">
    <a class="button" href="/account">{{ $ru ? 'Профиль' : 'Profile' }}</a>
    @if(config('online.features.social'))
        <a class="button" href="/account/portal/friends">{{ $ru ? 'Друзья' : 'Friends' }}</a>
        <a class="button" href="/account/portal/players">{{ $ru ? 'Поиск игроков' : 'Find players' }}</a>
    @endif
    @if(config('online.features.statistics'))<a class="button" href="/account/portal/statistics">{{ $ru ? 'Статистика' : 'Statistics' }}</a>@endif
    @if(config('online.features.cloud'))<a class="button" href="/account/portal/cloud">{{ $ru ? 'Облако' : 'Cloud saves' }}</a>@endif
    @if(config('online.features.help') && config('online.features.assistant'))<a class="button" href="/account/portal/assistant">{{ $ru ? 'Помощник' : 'Assistant' }}</a>@endif
</nav>
