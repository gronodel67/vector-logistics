import { json } from './requests.mjs';

const language = document.documentElement.lang;
for (const time of document.querySelectorAll('[data-forum-time]')) {
    const date = new Date(time.dateTime);
    time.textContent = new Intl.DateTimeFormat(language, {dateStyle: 'medium', timeStyle: 'short'}).format(date);
    time.title = new Intl.DateTimeFormat(language, {dateStyle: 'full', timeStyle: 'long'}).format(date);
}

for (const badge of document.querySelectorAll('[data-forum-unread]')) {
    let timer;
    async function refresh() {
        clearTimeout(timer);
        if (document.hidden) return;
        try {
            const response = await fetch(badge.dataset.forumUnread, {headers: {Accept: 'application/json'}, cache: 'no-store'});
            if (response.ok) {
                const {count} = await response.json();
                badge.textContent = String(count);
            }
        } catch {
            // The existing count stays visible until the next refresh.
        }
        if (!document.hidden) timer = setTimeout(refresh, 30000);
    }
    document.addEventListener('visibilitychange', refresh);
    void refresh();
}
for (const link of document.querySelectorAll('[data-forum-latest]')) {
    let timer;
    async function check() {
        clearTimeout(timer);
        if (document.hidden || !link.hidden) return;
        try {
            const response = await fetch(link.dataset.forumLatest, {headers: {Accept: 'application/json'}, cache: 'no-store'});
            if (response.ok) {
                const {id, at} = await response.json();
                const comparison = new Date(at).getTime() - new Date(link.dataset.frontAt).getTime();
                link.hidden = !(at && (comparison > 0 || (comparison === 0 && id > Number(link.dataset.frontId))));
            }
        } catch {
            // Navigation can refresh the tracker regardless of polling.
        }
        if (!document.hidden && link.hidden) timer = setTimeout(check, 30000);
    }
    document.addEventListener('visibilitychange', check);
    timer = setTimeout(check, 30000);
}

const formatting = {
    bold: ['**', '**'], italic: ['*', '*'], heading2: ['## ', ''], heading3: ['### ', ''],
    list: ['- ', ''], ordered: ['1. ', ''], quote: ['> ', ''], link: ['[', '](https://)'],
    inline_code: ['`', '`'], block_code: ['```\n', '\n```'],
};

function setupEditor(editor) {
    const form = editor.closest('form');
    const source = form.elements.body;
    const sourcePanel = editor.querySelector('[data-forum-source]');
    const visual = editor.querySelector('[data-forum-visual]');
    const toolbar = editor.querySelector('[data-forum-toolbar]');
    const status = editor.querySelector('[data-forum-editor-status]');
    const draftId = form.elements.draft_id;
    const draftRevision = form.elements.draft_revision;
    const preview = editor.querySelector('[data-forum-preview]');
    const modes = [...editor.querySelectorAll('[data-forum-mode]')];
    let visualEditor;
    let initial;
    let normalized;
    let timer;
    let saving;
    let generation = 0;
    let busy = false;
    let conflict = false;
    let posting = false;
    if (source.matches(':disabled')) return;
    toolbar.hidden = false;

    function sync() {
        if (visualEditor) {
            const current = visualEditor.getMarkdown();
            source.value = current === normalized ? initial : current;
        }
    }

    async function saveDraft() {
        if (saving || conflict || posting) return;
        sync();
        const change = generation;
        const data = Object.fromEntries(new FormData(form));
        data.tags = [...form.querySelectorAll('[name="tags[]"]:checked')].map(input => input.value);
        data.options = [...form.querySelectorAll('[name="options[]"]')].map(input => input.value);
        status.textContent = editor.dataset.saving;
        saving = json(editor.dataset.drafts, 'POST', data);
        try {
            const response = await saving;
            draftRevision.value = response.revision;
            status.textContent = editor.dataset.saved;
        } catch (error) {
            conflict = error.status === 409;
            status.textContent = conflict ? editor.dataset.conflict : editor.dataset.error;
        } finally {
            saving = undefined;
            if (change !== generation && !posting) queueSave();
        }
    }

    function queueSave() {
        if (!draftId || conflict || posting || busy) return;
        generation += 1;
        clearTimeout(timer);
        timer = setTimeout(saveDraft, 2000);
    }

    function showMode(isVisual) {
        visual.hidden = !isVisual;
        sourcePanel.hidden = isVisual;
        source.required = !isVisual;
        for (const button of modes) {
            button.setAttribute('aria-pressed', String((button.dataset.forumMode === 'visual') === isVisual));
        }
        for (const button of toolbar.querySelectorAll('[data-format]')) button.hidden = isVisual;
    }

    async function switchMode(next) {
        if (busy || (next === 'visual') === Boolean(visualEditor)) return;
        busy = true;
        for (const button of modes) button.disabled = true;
        try {
            if (next === 'source') {
                sync();
                await visualEditor.destroy();
                visualEditor = undefined;
                showMode(false);
                source.focus();
            } else {
                initial = source.value;
                if (initial.trim()) {
                    const check = await json(editor.dataset.preview, 'POST', {body: initial});
                    if (!check.visual) throw new Error(editor.dataset.unsupported);
                }
                const {Crepe, editorViewCtx} = await import(editor.dataset.crepe);
                visual.hidden = false;
                const disabled = ['Latex','CodeMirror','BlockEdit','ImageBlock','Table','LinkTooltip'];
                const instance = new Crepe({
                    root: visual, defaultValue: initial,
                    features: Object.fromEntries(disabled.map(name => [Crepe.Feature[name], false])),
                });
                visualEditor = instance;
                await instance.create();
                normalized = instance.getMarkdown();
                if (initial.trim()) {
                    const check = await json(editor.dataset.preview, 'POST', {body: initial, candidate: normalized});
                    if (!check.visual || !check.equivalent) throw new Error(editor.dataset.unsupported);
                }
                instance.on(listener => listener.markdownUpdated(queueSave));
                const area = visual.querySelector('[contenteditable]');
                area.setAttribute('aria-label', source.labels[0].textContent.trim());
                area.addEventListener('paste', event => {
                    if (!event.clipboardData) return;
                    event.preventDefault();
                    event.stopImmediatePropagation();
                    const text = event.clipboardData.getData('text/plain');
                    if (text) instance.editor.action(context => {
                        const view = context.get(editorViewCtx);
                        view.dispatch(view.state.tr.insertText(text));
                    });
                }, {capture: true});
                showMode(true);
                area.focus();
            }
            status.textContent = '';
        } catch {
            await visualEditor?.destroy();
            visualEditor = undefined;
            showMode(false);
            status.textContent = editor.dataset.unsupported;
            source.focus();
        } finally {
            busy = false;
            for (const button of modes) button.disabled = false;
        }
    }

    for (const button of modes) button.addEventListener('click', () => void switchMode(button.dataset.forumMode));
    for (const button of toolbar.querySelectorAll('[data-format]')) {
        button.addEventListener('click', () => {
            const [before, after] = formatting[button.dataset.format];
            const start = source.selectionStart;
            const selected = source.value.slice(start, source.selectionEnd);
            source.setRangeText(before + selected + after, start, source.selectionEnd, 'end');
            source.focus();
            source.setSelectionRange(start + before.length, start + before.length + selected.length);
            queueSave();
        });
    }
    form.addEventListener('input', queueSave);
    form.elements.kind?.addEventListener('change', () => {
        if (form.elements.kind.value === 'poll') form.querySelector('[data-forum-poll-fields]').open = true;
    });
    form.addEventListener('submit', async event => {
        const submitter = event.submitter;
        sync();
        if (submitter?.value === 'preview') {
            event.preventDefault();
            try {
                const response = await json(editor.dataset.preview, 'POST', {body: source.value});
                preview.innerHTML = response.html;
                preview.hidden = false;
                status.textContent = submitter.textContent.trim();
            } catch {
                status.textContent = editor.dataset.error;
            }
            return;
        }
        posting = true;
        clearTimeout(timer);
        if (saving) {
            event.preventDefault();
            try { await saving; } catch { /* The server form retains the text and revision. */ }
            form.requestSubmit(submitter);
        }
    });
}

for (const editor of document.querySelectorAll('[data-forum-editor]')) setupEditor(editor);
const languageLink = document.querySelector('.lang-link');
function keepAnchor() {
    if (!languageLink) return;
    const target = new URL(languageLink.href);
    target.hash = /^(#post-\d+|#reply)$/.test(location.hash) ? location.hash : '';
    languageLink.href = target.href;
}
window.addEventListener('hashchange', keepAnchor);
keepAnchor();
if (/^#post-\d+$/.test(location.hash)) document.querySelector(location.hash)?.focus({preventScroll: true});
