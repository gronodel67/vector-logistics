@extends('layout')
@php
    $ru = $locale === 'ru';
    $title = $ru ? 'Энциклопедия' : 'Encyclopedia';
@endphp
@section('title', $title)
@section('wide', 'shell inner-page book-page')
@section('body')
<div class="book-layout">
    @include('content.book-navigation')
    <div class="book-reading">
        <h1>{{ $title }}</h1>
        @if($text !== '' || request()->filled('category'))
            <h2>{{ $ru ? 'Результаты поиска' : 'Search results' }}</h2>
            <ul class="book-results">
                @forelse($items as $item)
                    <li>
                        <a href="{{ route('content.detail', ['locale' => $locale, 'kind' => 'help', 'key' => $item['key']] + $book['filters']) }}">{{ $item['title'] }}</a>
                        <p>{{ $item['summary'] }}</p>
                    </li>
                @empty
                    <li>{{ $ru ? 'Материалы не найдены.' : 'No materials found.' }}</li>
                @endforelse
            </ul>
            {{ $items->links('content.pagination') }}
        @else
            <p class="lede">{{ $ru ? 'Пошаговое руководство, справочные таблицы и ответы на вопросы о контрактах, производстве, перевозках и поселении.' : 'Walkthroughs, reference tables and answers about contracts, production, transport and settlements.' }}</p>
            @php
                $chapterKeys = $book['groups']->collapse()->keyBy('key');
                $readingPaths = [
                    'field-manual', 'opening-plan', 'building-reference', 'recipe-reference',
                    'freight-troubleshooting', 'town-services', 'cloud-and-conflicts',
                ];
            @endphp
            @if($chapterKeys->has('field-manual'))
                <h2>{{ $ru ? 'С чего начать' : 'Where to start' }}</h2>
                <ul>
                    @foreach($readingPaths as $chapterKey)
                        @if($chapter = $chapterKeys->get($chapterKey))
                            <li><a href="{{ route('content.detail', ['locale' => $locale, 'kind' => 'help', 'key' => $chapter->key] + $book['filters']) }}" lang="{{ $chapter->locale }}">{{ $chapter->title }}</a></li>
                        @endif
                    @endforeach
                </ul>
            @endif
            @include('content.book-turn')
        @endif
    </div>
</div>
@include('content.book-assistant')
@endsection
