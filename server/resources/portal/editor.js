import { headers, json, phrase, result, ru } from './requests.mjs';

const form = document.querySelector('[data-editor]');
const source = form.elements.markdown;
const visual = form.querySelector('[data-visual]');
const preview = form.querySelector('[data-preview]');
const status = form.querySelector('[data-editor-status]');
const buttons = [...form.querySelectorAll('[data-mode]')];
const upload = document.querySelector('[data-media-upload]');
const mediaInput = upload.elements.image;
const mediaResult = upload.querySelector('[data-media-result]');
const baseline = new URLSearchParams(new FormData(form)).toString();
const locale = () => form.elements.locale.value;
const media = /\]\(media:([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})(?=[\s)])/gi;
const customLink = /\]\((help|news):([a-z0-9-]+)(#[a-z0-9-]+)?(?=[\s)])/g;
let crepe;
let original;
let normalized;
let mode = 'source';
let busy = false;
let posting = false;
let pendingUpload;
const undo = [];
const redo = [];

function intoVisual(markdown) {
    return markdown.replace(media, '](/admin/media/$1')
        .replace(customLink, (_, kind, key, anchor) => `](/${locale()}/${kind}/${key}${anchor || ''}`);
}

function fromVisual(markdown) {
    return markdown.replace(/\]\(\/admin\/media\/([0-9a-f-]{36})(?=[\s)])/gi, '](media:$1')
        .replace(/\]\(\/(?:ru|en)\/(help|news)\/([a-z0-9-]+)(#[a-z0-9-]+)?\)/g,
            (_, kind, key, anchor) => `](${kind}:${key}${anchor || ''})`);
}

function markdown() {
    if (mode !== 'visual' || !crepe) return source.value;
    const current = fromVisual(crepe.getMarkdown());
    return current === normalized ? original : current;
}

function show(next) {
    mode = next;
    form.querySelector('[data-source]').hidden = next !== 'source';
    visual.hidden = next !== 'visual';
    preview.hidden = next !== 'preview';
    for (const button of buttons) button.setAttribute('aria-pressed', String(button.dataset.mode === mode));
}

function report(message) {
    status.textContent = message;
    status.focus();
}

async function switchMode(next) {
    if (next === mode || busy) return;
    busy = true;
    for (const button of buttons) button.disabled = true;
    status.textContent = phrase('pending');
    let warning = '';
    try {
        source.value = markdown();
        if (crepe) {
            await crepe.destroy();
            crepe = undefined;
        }
        show('source');
        if (next === 'visual') {
            const { Crepe } = await import(form.dataset.visualModule);
            original = source.value;
            visual.hidden = false;
            crepe = new Crepe({
                root: visual,
                defaultValue: intoVisual(original),
                features: {
                    [Crepe.Feature.Latex]: false,
                    [Crepe.Feature.CodeMirror]: false,
                    [Crepe.Feature.BlockEdit]: false,
                    [Crepe.Feature.ImageBlock]: false,
                },
            });
            await crepe.create();
            source.required = false;
            normalized = fromVisual(crepe.getMarkdown());
            if (original.trim() && normalized !== original) {
                const check = await json(form.dataset.render, 'POST', {markdown: original, candidate: normalized, locale: locale()});
                if (!check.equivalent) throw new Error(ru ? 'Разметка сохраняется в режиме Markdown.' : 'This formatting is preserved in Markdown mode.');
            }
        } else if (next === 'preview') {
            const rendered = source.value.trim() ? await json(form.dataset.render, 'POST', {markdown: source.value, locale: locale()}) : {html: ''};
            preview.innerHTML = rendered.html;
            if (rendered.unsupportedLink) warning = ru ? 'Проверьте адреса ссылок. Допустимы HTTPS и ссылки на материалы.'
                : 'Check the link destinations. Use HTTPS or content references.';
        }
        show(next);
        status.textContent = warning;
    } catch (error) {
        if (crepe) await crepe.destroy();
        crepe = undefined;
        show('source');
        report(error.message || phrase('offline'));
    } finally {
        source.required = mode === 'source';
        busy = false;
        for (const button of buttons) button.disabled = false;
    }
}

for (const element of form.querySelectorAll('[data-modes], .editor-toolbar, [data-reference-search]')) element.hidden = false;
for (const button of buttons) button.addEventListener('click', () => switchMode(button.dataset.mode));
form.addEventListener('submit', event => {
    if (busy) {
        event.preventDefault();
        return;
    }
    source.value = markdown();
    if (!source.value.trim()) {
        event.preventDefault();
        switchMode('source').then(() => source.reportValidity());
        return;
    }
    posting = true;
});
source.addEventListener('input', () => {
    undo.length = 0;
    redo.length = 0;
});
const confirmLeave = event => {
    if (posting) return;
    const state = new FormData(form);
    state.set('markdown', markdown());
    if (new URLSearchParams(state).toString() !== baseline) event.preventDefault();
};
window.addEventListener('beforeunload', confirmLeave);

function insert(value, from = source.selectionStart, to = source.selectionEnd) {
    undo.push(source.value);
    redo.length = 0;
    source.setRangeText(value, from, to, 'end');
    source.focus();
}

function escapeLabel(value) {
    return value.replace(/[\\\[\]]/g, '\\$&');
}

form.querySelector('.editor-toolbar').addEventListener('click', event => {
    const button = event.target.closest('[data-insert]');
    if (!button) return;
    const action = button.dataset.insert;
    const selected = source.value.slice(source.selectionStart, source.selectionEnd);
    const text = selected || (ru ? 'Текст' : 'Text');
    if (action === 'undo' || action === 'redo') {
        const from = action === 'undo' ? undo : redo;
        const to = action === 'undo' ? redo : undo;
        if (from.length) {
            to.push(source.value);
            source.value = from.pop();
        }
        source.focus();
        return;
    }
    if (action === 'image') {
        mediaInput.focus();
        return;
    }
    if (action === 'link') {
        const destination = prompt(ru ? 'Введите HTTPS, help:ключ или news:ключ.' : 'Enter an HTTPS, help:key or news:key link.');
        if (destination && /^(https:\/\/[^\s()]+|(help|news):[a-z0-9-]+(#[a-z0-9-]+)?)$/.test(destination)) {
            insert(`[${escapeLabel(text)}](${destination})`);
        } else if (destination) {
            report(ru ? 'Адрес ссылки не поддерживается.' : 'This link format is unsupported.');
        }
        return;
    }
    const snippets = {
        p: '\n\n' + text + '\n\n', h2: '\n\n## ' + text + '\n\n', h3: '\n\n### ' + text + '\n\n', h4: '\n\n#### ' + text + '\n\n',
        bold: '**' + text + '**', italic: '*' + text + '*', list: '\n\n- ' + text + '\n', number: '\n\n1. ' + text + '\n',
        quote: '\n\n> ' + text + '\n', code: String.fromCharCode(96) + text + String.fromCharCode(96),
        table: '\n\n| A | B |\n| --- | --- |\n| ' + text + ' | |\n\n',
    };
    insert(snippets[action]);
});

const referenceQuery = form.querySelector('[data-reference-query]');
const referenceList = form.querySelector('[data-reference-list]');
form.querySelector('[data-reference-button]').addEventListener('click', async () => {
    if (!referenceQuery.reportValidity() || referenceQuery.value.trim().length < 2) return;
    try {
        const url = new URL(form.dataset.references);
        url.search = new URLSearchParams({locale: locale(), q: referenceQuery.value.trim()});
        const {items} = await json(url, 'GET');
        referenceList.replaceChildren(...items.map(item => {
            const button = document.createElement('button');
            button.type = 'button';
            button.textContent = item.title;
            button.addEventListener('click', async () => {
                await switchMode('source');
                insert(`[${escapeLabel(item.title)}](${item.kind}:${item.key})`);
            });
            const entry = document.createElement('li');
            entry.append(button);
            return entry;
        }));
        if (!items.length) report(ru ? 'Материалы не найдены.' : 'No content found.');
    } catch (error) {
        report(error.message);
    }
});

const drop = upload.querySelector('.drop-area');
drop.addEventListener('dragover', event => event.preventDefault());
drop.addEventListener('drop', event => {
    event.preventDefault();
    if (event.dataTransfer.files.length) mediaInput.files = event.dataTransfer.files;
});
const uploadProgress = upload.querySelector('progress');
const uploadCancel = upload.querySelector('[data-media-cancel]');
uploadCancel.addEventListener('click', () => pendingUpload?.abort());
upload.addEventListener('submit', event => {
    event.preventDefault();
    if (pendingUpload) return;
    const data = new FormData(upload);
    if (data.get('image').size > 4096 * 1024) {
        mediaResult.textContent = phrase(413);
        return;
    }
    const xhr = new XMLHttpRequest();
    pendingUpload = xhr;
    xhr.open('POST', upload.action);
    for (const [name, value] of Object.entries(headers())) xhr.setRequestHeader(name, value);
    uploadCancel.hidden = false;
    uploadProgress.value = 0;
    uploadProgress.hidden = false;
    mediaResult.textContent = phrase('pending');
    xhr.upload.addEventListener('progress', event => {
        if (event.lengthComputable) uploadProgress.value = 100 * event.loaded / event.total;
    });
    xhr.addEventListener('loadend', () => {
        pendingUpload = undefined;
        uploadCancel.hidden = true;
    });
    xhr.addEventListener('error', () => { mediaResult.textContent = phrase('offline'); });
    xhr.addEventListener('abort', () => { mediaResult.textContent = ru ? 'Загрузка отменена.' : 'Upload cancelled.'; });
    xhr.addEventListener('load', async () => {
        try {
            const item = await result(new Response(xhr.responseText, {status: xhr.status}));
            const image = document.createElement('img');
            image.src = '/admin/media/' + item.reference.slice(6);
            image.alt = data.get('alt');
            const button = document.createElement('button');
            button.type = 'button';
            button.textContent = ru ? 'Вставить изображение' : 'Insert image';
            button.addEventListener('click', async () => {
                await switchMode('source');
                insert(`\n\n![${escapeLabel(image.alt)}](${item.reference})\n\n`);
            });
            mediaResult.replaceChildren(image, button);
        } catch (error) {
            mediaResult.textContent = error.message || phrase('offline');
        }
    });
    xhr.send(data);
});
