<aside class="book-sidebar">
    <details class="book-contents">
        <summary>{{ $ru ? 'Оглавление' : 'Contents' }}</summary>
        <nav aria-label="{{ $ru ? 'Главы энциклопедии' : 'Encyclopedia chapters' }}">
            <a class="book-home" href="{{ route('content.index', ['locale' => $locale, 'kind' => 'help'] + $book['filters']) }}" @if(!$book['key']) aria-current="page" @endif>{{ $ru ? 'Энциклопедия' : 'Encyclopedia' }}</a>
            <form method="get" action="{{ route('content.index', ['locale' => $locale, 'kind' => 'help']) }}" role="search" class="book-search">
                <label for="book-q">{{ $ru ? 'Поиск по главам' : 'Search chapters' }}</label>
                <div>
                    <input type="search" id="book-q" name="q" value="{{ $text ?? '' }}" minlength="2" maxlength="100">
                    <button class="button" type="submit">{{ $ru ? 'Найти' : 'Find' }}</button>
                </div>
                <details @if($book['filters'] || request()->filled('category')) open @endif>
                    <summary>{{ $ru ? 'Фильтры' : 'Filters' }}</summary>
                    <label>{{ $ru ? 'Раздел' : 'Category' }}
                        <select name="category">
                            <option value="">{{ $ru ? 'Все разделы' : 'All categories' }}</option>
                            @foreach($book['groups']->keys() as $category)
                                <option value="{{ $category }}" @selected(request('category') === $category)>{{ Lang::has("portal.category.$category") ? __("portal.category.$category") : $category }}</option>
                            @endforeach
                        </select>
                    </label>
                    <label>{{ $ru ? 'Правила' : 'Ruleset' }}
                        <select name="ruleset">
                            @foreach(config('online.rulesets') as $rules)<option @selected(($book['filters']['ruleset'] ?? 'm4.1') === $rules)>{{ $rules }}</option>@endforeach
                        </select>
                    </label>
                    <label>Build ID <input name="build" maxlength="90" value="{{ $book['filters']['build'] ?? '' }}"></label>
                </details>
            </form>
            @foreach($book['groups'] as $category => $chapters)
                <section class="book-group">
                    <h2>{{ Lang::has("portal.category.$category") ? __("portal.category.$category") : $category }}</h2>
                    <ul>
                        @foreach($chapters as $chapter)
                            <li><a href="{{ route('content.detail', ['locale' => $locale, 'kind' => 'help', 'key' => $chapter->key] + $book['filters']) }}" @if($chapter->key === $book['key']) aria-current="page" @endif>
                                <span lang="{{ $chapter->locale }}">{{ $chapter->title }}</span>@if($chapter->locale !== $locale) <small>{{ strtoupper($chapter->locale) }}</small>@endif
                            </a></li>
                        @endforeach
                    </ul>
                </section>
            @endforeach
        </nav>
    </details>
</aside>
