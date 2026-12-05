import { headers, json, phrase, result, ru } from './requests.mjs';

const form = document.querySelector('[data-cloud]');
const button = form.querySelector('[type=submit]');
const cancel = form.querySelector('[data-abort]');
const status = form.querySelector('[role=status]');
const progress = form.querySelector('progress');
const conflict = form.querySelector('[data-conflict]');
let previous;
let request;
let cancelled = false;
let latest;

function transfer(file, uploadHeaders) {
    return new Promise((resolve, reject) => {
        request = new XMLHttpRequest();
        request.open('PUT', form.action);
        for (const [name, value] of Object.entries(uploadHeaders)) request.setRequestHeader(name, value);
        request.upload.addEventListener('progress', event => {
            if (event.lengthComputable) progress.value = 100 * event.loaded / event.total;
            else progress.removeAttribute('value');
        });
        request.addEventListener('load', () => resolve(result(new Response(request.responseText, {
            status: request.status,
            headers: {'Retry-After': request.getResponseHeader('Retry-After') || ''},
        }))));
        request.addEventListener('error', () => reject(new Error(phrase('offline'))));
        request.addEventListener('abort', () => reject(new DOMException('Aborted', 'AbortError')));
        request.send(file);
    });
}

form.addEventListener('submit', async event => {
    event.preventDefault();
    const data = new FormData(form);
    const file = data.get('file');
    status.textContent = phrase('pending');
    button.disabled = true;
    cancel.hidden = false;
    progress.hidden = true;
    conflict.hidden = true;
    cancelled = false;
    let retry = 0;
    try {
        if (file.size > Number(form.dataset.max)) throw new Error(phrase(413));
        const signature = new TextDecoder().decode(await file.slice(0, 8).arrayBuffer());
        if (signature !== 'VLM0SAVE') throw new Error(ru ? 'Выберите сохранение Vector Logistics.' : 'Choose a Vector Logistics save.');
        const metadata = JSON.stringify({
            displayName: data.get('displayName'), ruleset: data.get('ruleset'),
            lastTick: Number(data.get('lastTick')), clientBuild: data.get('clientBuild'),
        });
        const hash = [...new Uint8Array(await crypto.subtle.digest('SHA-256', await file.arrayBuffer()))]
            .map(byte => byte.toString(16).padStart(2, '0')).join('');
        if (cancelled) throw new DOMException('Aborted', 'AbortError');
        const fingerprint = JSON.stringify([hash, metadata, form.dataset.etag]);
        if (previous?.fingerprint !== fingerprint) previous = {fingerprint, key: crypto.randomUUID()};
        progress.hidden = false;
        progress.value = 0;
        const upload = await transfer(file, {
            ...headers(),
            'Content-Type': 'application/octet-stream',
            'X-Content-SHA256': hash,
            'Idempotency-Key': previous.key,
            'X-VL-Slot-Metadata': btoa(String.fromCharCode(...new TextEncoder().encode(metadata))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, ''),
            ...(form.dataset.etag ? {'If-Match': form.dataset.etag} : {'If-None-Match': '*'}),
        });
        status.textContent = phrase('done');
        location.assign('/account/portal/cloud/' + upload.cloudSlotId);
    } catch (error) {
        status.textContent = error.name === 'AbortError' ? (ru ? 'Загрузка отменена.' : 'Upload cancelled.') : error.message;
        retry = error.retry || 0;
        if (error.status === 412) {
            try {
                latest = (await json(form.action + '/versions', 'GET')).items[0];
                conflict.querySelector('[data-revision]').textContent = (ru ? 'Текущая ревизия ' : 'Current revision ') + latest.revision;
                conflict.hidden = false;
            } catch {
                status.textContent += ru ? ' История сейчас недоступна.' : ' Version history is unavailable.';
            }
        }
        status.focus();
    } finally {
        request = null;
        cancel.hidden = true;
        if (retry) setTimeout(() => { button.disabled = false; }, retry * 1000);
        else button.disabled = false;
    }
});
cancel.addEventListener('click', () => {
    cancelled = true;
    request?.abort();
});
conflict.querySelector('button').addEventListener('click', () => {
    form.dataset.etag = latest.etag;
    conflict.hidden = true;
    status.textContent = ru ? 'Версия обновлена. Подтвердите повторную загрузку.' : 'Version updated. Confirm the upload again.';
    button.focus();
});
