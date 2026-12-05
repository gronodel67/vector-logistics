import { json, phrase, ru } from './requests.mjs';

const form = document.querySelector('[data-assistant]');
const status = form.querySelector('[role=status]');
const answer = form.querySelector('[data-answer]');
const sources = form.querySelector('[data-sources]');
const submit = form.querySelector('button');
const cancel = form.querySelector('[data-cancel]');
const states = {
    queued: ru ? 'В очереди' : 'Queued',
    running: ru ? 'Готовим ответ' : 'Preparing an answer',
    answered: ru ? 'Ответ готов' : 'Answer ready',
    search_only: ru ? 'Доступные статьи' : 'Available articles',
    cancelled: ru ? 'Запрос отменён' : 'Request cancelled',
};
let timer;
let pending;
let previous;

function finish(message, retry = 0) {
    status.textContent = message;
    cancel.hidden = true;
    if (retry) timer = setTimeout(() => { submit.disabled = false; }, retry * 1000);
    else submit.disabled = false;
}

function failure(error) {
    const message = error.status === 404
        ? (ru ? 'Срок запроса истёк.' : 'The request expired.')
        : error.status ? error.message : phrase('offline');
    finish(message, error.retry);
}

async function poll(id) {
    try {
        const report = await json(form.action + '/' + id, 'GET');
        if (pending !== id) return;
        status.textContent = states[report.state] || states.search_only;
        if (report.state === 'queued' || report.state === 'running') {
            timer = setTimeout(() => poll(id), 1600);
            return;
        }
        answer.textContent = report.answer || '';
        sources.replaceChildren(...report.sources.map(source => {
            const link = document.createElement('a');
            link.href = '/' + (ru ? 'ru' : 'en') + '/help/' + encodeURIComponent(source.key)
                + (source.anchor ? '#' + encodeURIComponent(source.anchor) : '');
            link.textContent = source.title;
            const item = document.createElement('li');
            item.append(link);
            return item;
        }));
        pending = null;
        finish(status.textContent);
    } catch (error) {
        if (pending === id) failure(error);
    }
}

form.addEventListener('submit', async event => {
    event.preventDefault();
    const data = new FormData(form);
    const question = data.get('question').trim();
    if (previous?.question !== question) previous = {question, id: crypto.randomUUID()};
    submit.disabled = true;
    answer.textContent = '';
    sources.replaceChildren();
    status.textContent = phrase('pending');
    try {
        const report = await json(form.action, 'POST', {
            clientRequestId: previous.id, consentVersion: 1, question,
            ruleset: data.get('ruleset'), articleKey: data.get('articleKey') || null,
        });
        pending = report.id;
        cancel.hidden = false;
        await poll(pending);
    } catch (error) {
        failure(error);
    }
});
cancel.addEventListener('click', async () => {
    const id = pending;
    if (!id) return;
    pending = null;
    clearTimeout(timer);
    try {
        await json(form.action + '/' + id, 'DELETE');
        previous = null;
        pending = id;
        await poll(id);
    } catch (error) {
        failure(error);
    }
});
window.addEventListener('pagehide', () => clearTimeout(timer));
