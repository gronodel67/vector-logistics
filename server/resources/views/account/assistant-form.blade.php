<form class="form-grid assistant-form" method="post" data-assistant data-csrf="{{ csrf_token() }}" action="/account/ops/assistant">
    <input type="hidden" name="articleKey" value="{{ $context }}">
    <input type="hidden" name="ruleset" value="{{ $ruleset }}">
    <label>{{ $ru ? 'Вопрос об игре' : 'Question about the game' }}
        <textarea name="question" minlength="2" maxlength="{{ min(1000, config('online.ai.max_input')) }}" required></textarea>
    </label>
    <label class="check"><input type="checkbox" name="consent" required> {{ $ru ? 'Разрешаю передачу вопроса и раздела справки провайдеру. Согласие версии 1.' : 'I agree to send the question and article context to the provider. Consent version 1.' }}</label>
    <div class="actions">
        <button class="button primary">{{ $ru ? 'Задать вопрос' : 'Ask a question' }}</button>
        <button type="button" class="button" data-cancel hidden>{{ $ru ? 'Отменить запрос' : 'Cancel request' }}</button>
    </div>
    <p role="status" tabindex="-1"></p>
    <p class="plain-text" data-answer></p>
    <ul data-sources></ul>
</form>
@push('scripts')<script type="module" src="{{ \App\Support\PortalAssets::url('assistant.js') }}"></script>@endpush
