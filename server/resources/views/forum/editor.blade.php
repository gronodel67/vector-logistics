<div class="forum-editor" data-forum-editor data-preview="{{ route('forum.preview') }}" data-drafts="{{ route('forum.save_draft') }}"
     data-crepe="{{ \App\Support\PortalAssets::url('crepe.js') }}" data-saved="{{ __('forum.saved') }}" data-saving="{{ __('forum.saving') }}"
     data-error="{{ __('forum.save_error') }}" data-conflict="{{ __('forum.conflict') }}" data-unsupported="{{ __('forum.visual_unsupported') }}">
    <div class="editor-toolbar" data-forum-toolbar hidden aria-label="{{ __('forum.editing') }}">
        <button type="button" data-forum-mode="source" aria-pressed="true">{{ __('forum.source') }}</button>
        <button type="button" data-forum-mode="visual" aria-pressed="false">{{ __('forum.visual') }}</button>
        @foreach(['bold','italic','heading2','heading3','list','ordered','quote','link','inline_code','block_code'] as $format)
            <button type="button" data-format="{{ $format }}">{{ __('forum.'.$format) }}</button>
        @endforeach
    </div>
    <div data-forum-source>
        <label>{{ __('forum.body') }}<textarea name="body" rows="{{ $lines ?? 10 }}" maxlength="20000" required>{{ old('body', $body ?? '') }}</textarea></label>
    </div>
    <div class="editor-visual" data-forum-visual hidden></div>
    <p class="forum-editor-status" role="status" aria-live="polite" data-forum-editor-status></p>
    <div class="forum-preview forum-markdown" data-forum-preview @unless(session()->has('forum_preview')) hidden @endunless>
        @if(session()->has('forum_preview')){!! session('forum_preview') !!}@endif
    </div>
</div>
