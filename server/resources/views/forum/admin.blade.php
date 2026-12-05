@extends('forum.layout')
@section('title', __('forum.moderation'))
@section('forum')
<h1>{{ __('forum.moderation') }}</h1>
<nav class="forum-actions forum-personal" aria-label="{{ __('forum.moderation') }}">
    <a href="#forum-queue">{{ __('forum.queue') }}</a>
    <a href="#forum-sanctions">{{ __('forum.sanctions') }}</a>
    <a href="#forum-audit">{{ __('forum.audit') }}</a>
</nav>
<div class="forum-columns forum-admin-columns">
    <aside class="forum-panel" id="forum-queue">
        <h2>{{ __('forum.queue') }}</h2>
        <h3>{{ __('forum.polls') }}</h3>
        <ul class="forum-flat">
        @forelse($queue as $entry)
            <li><a href="{{ route('forum.admin.index', ['tab' => 'poll', 'item' => $entry->id]) }}" @if(($selection['tab'] ?? '') === 'poll' && ($selection['item'] ?? 0) == $entry->id) aria-current="true" @endif>{{ $entry->title }}</a></li>
        @empty <li>{{ __('forum.empty') }}</li> @endforelse
        </ul>
        <h3>{{ __('forum.reports') }}</h3>
        <ul class="forum-flat">
        @forelse($reports as $group)
            <li><strong>{{ $group->first()->title }}</strong>
                <ul class="forum-flat">@foreach($group as $entry)
                <li><a href="{{ route('forum.admin.index', ['tab' => 'report', 'item' => $entry->id]) }}" @if(($selection['tab'] ?? '') === 'report' && ($selection['item'] ?? 0) == $entry->id) aria-current="true" @endif>{{ __('forum.'.$entry->code) }} · {{ __('forum.revision') }} {{ $entry->revision }}</a></li>
                @endforeach</ul>
            </li>
        @empty <li>{{ __('forum.empty') }}</li> @endforelse
        </ul>
        <form method="get" action="{{ route('forum.admin.index') }}">
            <input type="hidden" name="tab" value="topic">
            <label>{{ __('forum.topic_id') }}<input type="number" name="item" min="1" required></label>
            <button>{{ __('forum.open') }}</button>
        </form>
        <form method="get" action="{{ route('forum.admin.index') }}">
            <input type="hidden" name="tab" value="post">
            <label>{{ __('forum.post_id') }}<input type="number" name="item" min="1" required></label>
            <button>{{ __('forum.open') }}</button>
        </form>
    </aside>
    <div>
    @if($item)
    <section class="forum-panel">
        <h2>{{ $item->title }}</h2>
        <div class="forum-markdown">{!! $item->html !!}</div>
        @if(($selection['tab'] ?? '') === 'poll')
            <h3>{{ $item->question }}</h3>
            <ol>@foreach($item->options as $option)<li>{{ $option }}</li>@endforeach</ol>
            <form method="post" action="{{ route('forum.admin.poll', ['id' => $item->topic_id]) }}">
                @csrf
                <input type="hidden" name="operation" value="{{ (string) \Illuminate\Support\Str::uuid() }}">
                <input type="hidden" name="expected_revision" value="{{ $item->revision }}">
                <label>{{ __('forum.reason') }}<textarea name="reason" maxlength="500" rows="2"></textarea></label>
                <div class="forum-actions"><button class="primary" name="decision" value="approve">{{ __('forum.approve') }}</button>
                <button name="decision" value="changes">{{ __('forum.changes') }}</button></div>
            </form>
        @elseif(($selection['tab'] ?? '') === 'report')
            <p>{{ __('forum.'.$item->code) }} · {{ __('forum.revision') }} {{ $item->revision }} · {{ __('forum.user_id') }} {{ $item->reporter_id }}</p>
            @if($item->explanation)<p>{{ $item->explanation }}</p>@endif
            <form method="post" action="{{ route('forum.admin.report', ['id' => $item->id]) }}">
                @csrf <input type="hidden" name="expected_revision" value="{{ $item->revision }}">
                <label>{{ __('forum.reason') }}<textarea name="reason" maxlength="500" rows="2" required></textarea></label>
                <div class="forum-actions"><button class="primary" name="decision" value="hide">{{ __('forum.hide_resolve') }}</button>
                <button name="decision" value="dismiss">{{ __('forum.dismiss') }}</button></div>
            </form>
        @elseif(($selection['tab'] ?? '') === 'post')
            @include('forum.admin-post')
        @else
            <form method="post" action="{{ route('forum.admin.topic', ['id' => $item->id]) }}">
                @csrf <input type="hidden" name="expected_revision" value="{{ $item->revision }}">
                <label>{{ __('forum.action') }}<select name="action">
                    @foreach(['hide'=>'hide','restore'=>'restore','move'=>'move','lock'=>'close_topic','unlock'=>'unlock','pin'=>'pin','unpin'=>'unpin','poll_close'=>'close_poll'] as $value => $label)
                        <option value="{{ $value }}">{{ __('forum.'.$label) }}</option>
                    @endforeach
                </select></label>
                <label>{{ __('forum.section') }}<select name="category"><option value=""></option>
                    @foreach($categories as $category)<option value="{{ $category->key }}">{{ $category->{app()->getLocale()} }}</option>@endforeach
                </select></label>
                <label>{{ __('forum.reason') }}<textarea name="reason" maxlength="500" rows="2" required></textarea></label>
                <button>{{ __('forum.save') }}</button>
            </form>
        @endif
    </section>
    @endif
    <section class="forum-panel" id="forum-audit">
        <h2>{{ __('forum.audit') }}</h2>
        <ol class="forum-flat">
        @forelse($audit as $entry)
            <li><strong>{{ $entry->action }}</strong> · {{ $entry->target_id }} · @include('forum.time', ['value' => $entry->created_at])
                @if($entry->reason)<p>{{ $entry->reason }}</p>@endif
            </li>
        @empty <li>{{ __('forum.empty') }}</li> @endforelse
        </ol>
        @include('forum.pager', ['rows' => $audit])
    </section>
    </div>
</div>
<section class="forum-panel" id="forum-sanctions">
    <h2>{{ __('forum.sanctions') }}</h2>
    <details><summary>{{ __('forum.add_sanction') }}</summary>
    <form class="forum-filters" method="post" action="{{ route('forum.admin.sanction') }}">
        @csrf
        <label>{{ __('forum.user_id') }}<input name="user_id" type="number" min="1" required></label>
        <label>{{ __('forum.section') }}<select name="category">
            @if($global)<option value="">{{ __('forum.global') }}</option>@endif
            @foreach($categories as $category)<option value="{{ $category->key }}">{{ $category->{app()->getLocale()} }}</option>@endforeach
        </select></label>
        <label>{{ __('forum.kind') }}<select name="kind"><option value="mute">{{ __('forum.mute') }}</option>@if($global)<option value="ban">{{ __('forum.ban') }}</option>@endif</select></label>
        <label>{{ __('forum.code') }}<select name="code">@foreach(['spam','harassment','privacy','off_topic','other'] as $code)<option value="{{ $code }}">{{ __('forum.'.$code) }}</option>@endforeach</select></label>
        <label>{{ __('forum.duration') }}<input type="number" name="days" min="1" max="{{ $global ? 365 : 7 }}"></label>
        <label>{{ __('forum.reason') }}<input name="reason" maxlength="500" required></label>
        <label>{{ __('forum.private_note') }}<input name="private_note" maxlength="500"></label>
        @if($global)<label class="forum-check"><input name="confirm" type="checkbox" value="1">{{ __('forum.confirm') }}</label>@endif
        <button>{{ __('forum.save') }}</button>
    </form>
    </details>
    @foreach($sanctions as $sanction)
        <details><summary>{{ __('forum.'.$sanction->kind) }} · {{ __('forum.user_id') }} {{ $sanction->user_id }} · {{ $sanction->category ?? __('forum.global') }}</summary>
        <p>{{ $sanction->reason }}</p>
        <form class="forum-actions" method="post" action="{{ route('forum.admin.sanction') }}">
            @csrf
            <input type="hidden" name="user_id" value="{{ $sanction->user_id }}">
            <input type="hidden" name="category" value="{{ $sanction->category }}">
            <input type="hidden" name="revoke" value="{{ $sanction->id }}">
            <label>{{ __('forum.reason') }}<input name="reason" maxlength="500" required></label>
            <label class="forum-check"><input name="confirm" type="checkbox" value="1">{{ __('forum.confirm') }}</label>
            <button>{{ __('forum.revoke') }}</button>
        </form></details>
    @endforeach
</section>
@if($global)
<section class="forum-panel">
    <h2>{{ __('forum.catalog') }}</h2>
    @foreach($catalog as $type => $entries)
        <details><summary>{{ __('forum.catalog_'.$type) }}</summary>
            @foreach($entries as $entry) @include('forum.catalog-form') @endforeach
            @if($type !== 'rules')
                <details><summary>{{ __('forum.add_entry') }}</summary>@include('forum.catalog-form', ['entry' => null])</details>
            @endif
        </details>
    @endforeach
</section>
<section class="forum-panel">
    <h2>{{ __('forum.reputation') }}</h2>
    <form method="post" class="forum-filters" action="{{ route('forum.admin.reverse_form') }}">
        @csrf
        <label>{{ __('forum.event_id') }}<input name="event_id" type="number" min="1" required></label>
        <label>{{ __('forum.reason') }}<input name="reason" minlength="2" maxlength="500" required></label>
        <button>{{ __('forum.reversal') }}</button>
    </form>
</section>
@endif
@endsection
