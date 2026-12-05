<form method="post" action="{{ route('forum.admin.post', ['id' => $item->id]) }}">
    @csrf
    <input type="hidden" name="expected_revision" value="{{ $item->revision }}">
    <label>{{ __('forum.reason') }}<textarea name="reason" rows="2" maxlength="500" required></textarea></label>
    <div class="forum-actions"><button name="action" value="hide">{{ __('forum.hide') }}</button>
        <button name="action" value="restore">{{ __('forum.restore') }}</button></div>
</form>
<details>
    <summary>{{ __('forum.reputation') }} · {{ __('forum.titles') }}</summary>
    <form method="post" action="{{ route('forum.admin.recognition', ['id' => $item->id]) }}" class="forum-filters">
        @csrf
        <input type="hidden" name="operation" value="{{ (string) \Illuminate\Support\Str::uuid() }}">
        <label>{{ __('forum.points') }}<input name="points" type="number" min="1" max="10"></label>
        <label>{{ __('forum.selected_title') }}<select name="title">
            <option value=""></option>
            @foreach($titles as $title)<option value="{{ $title->key }}">{{ $title->{app()->getLocale()} }}</option>@endforeach
        </select></label>
        <label>{{ __('forum.ends') }} UTC<input name="ends_at" type="datetime-local"></label>
        <label class="forum-check"><input name="public_reason" type="checkbox" value="1">{{ __('forum.public_reason') }}</label>
        <label>{{ __('forum.reason') }}<input name="reason" maxlength="500" required></label>
        <button name="action" value="award">{{ __('forum.award') }}</button>
        <button name="action" value="title">{{ __('forum.give_title') }}</button>
        @if($item->award)<button name="action" value="revoke_award">{{ __('forum.revoke_award') }}</button>@endif
    </form>
    @foreach($item->titles as $award)
    <form method="post" action="{{ route('forum.admin.recognition', ['id' => $item->id]) }}" class="forum-filters">
        @csrf
        <input type="hidden" name="operation" value="{{ (string) \Illuminate\Support\Str::uuid() }}">
        <input type="hidden" name="award_id" value="{{ $award->id }}">
        <label>{{ __('forum.reason') }} · {{ $award->title }}<input name="reason" maxlength="500" required></label>
        <button name="action" value="revoke_title">{{ __('forum.revoke_title') }}</button>
    </form>
    @endforeach
</details>
