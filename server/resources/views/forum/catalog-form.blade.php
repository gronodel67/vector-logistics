<form class="forum-filters forum-catalog-form" method="post" action="{{ route('forum.admin.catalog', ['type' => $type]) }}">
    @csrf
    @unless($type === 'rules')
    <label>{{ __('forum.key') }}<input name="key" maxlength="32" value="{{ $entry?->key }}" @readonly($entry) required></label>
    @endunless
    @foreach(['ru','en'] as $locale)
        <label>{{ strtoupper($locale) }}<textarea name="{{ $locale }}" maxlength="{{ $type === 'rules' ? 10000 : 100 }}" rows="2" required>{{ $entry?->$locale }}</textarea></label>
    @endforeach
    @if(in_array($type, ['category','title'], true))
        @foreach(['ru','en'] as $locale)
            <label>{{ __('forum.description') }} {{ strtoupper($locale) }}<textarea name="description_{{ $locale }}" maxlength="500" rows="2" required>{{ $entry?->{'description_'.$locale} }}</textarea></label>
        @endforeach
    @endif
    @if(in_array($type, ['category','reaction'], true))
        <label>{{ __('forum.position') }}<input name="position" type="number" min="0" max="1000" value="{{ $entry?->position ?? 0 }}" required></label>
    @endif
    @php($switches = match($type) {'category'=>['archived'=>'archive','writable'=>'writable','staff_topics'=>'staff_topics','polls'=>'polls'], 'tag','title'=>['archived'=>'archive'], 'reaction'=>['active'=>'active'], default=>[]})
    @foreach($switches as $field => $label)
        <input type="hidden" name="{{ $field }}" value="0">
        <label class="forum-check"><input name="{{ $field }}" type="checkbox" value="1" @checked($entry?->$field)>{{ __('forum.'.$label) }}</label>
    @endforeach
    @if($type === 'reaction')
        <label>{{ __('forum.icon') }}<select name="icon">@foreach(['💡','✅','🙌','👍','⭐','🗺','👀','😮','😄','🤔','❔','🔍','👎','📋','🔁','📎','🛠','📖'] as $icon)
            <option @selected($entry?->icon === $icon)>{{ $icon }}</option>@endforeach
        </select></label>
        <label>{{ __('forum.weight') }}<input name="weight" type="number" min="0" max="3" value="{{ $entry?->weight ?? 0 }}" required></label>
        <fieldset><legend>{{ __('forum.sections') }}</legend>
            @foreach($categories as $category)
                <label class="forum-check"><input name="categories[]" type="checkbox" value="{{ $category->key }}" @checked(in_array($category->key, $reactionScopes->get($entry?->key, collect())->pluck('category')->all()))>{{ $category->{app()->getLocale()} }}</label>
            @endforeach
        </fieldset>
    @endif
    <label>{{ __('forum.reason') }}<input name="reason" maxlength="500" required></label>
    <button>{{ __('forum.save') }}</button>
</form>
