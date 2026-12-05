<form method="post" action="{{ $url }}" data-operation="{{ $method ?? 'POST' }}" @isset($next) data-next="{{ $next }}" @endisset class="inline-action">
    @csrf
    @foreach($fields ?? [] as $field => $value)<input type="hidden" name="{{ $field }}" value="{{ $value }}">@endforeach
    @isset($confirmation)<label class="check"><input type="checkbox" required> {{ $confirmation }}</label>@endisset
    <button class="button">{{ $label }}</button>
    <span class="operation-status" role="status" tabindex="-1"></span>
</form>
