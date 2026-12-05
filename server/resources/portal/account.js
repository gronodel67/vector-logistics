import { json, phrase } from './requests.mjs';

const strength = document.querySelector('[data-password-strength]');
if (strength) {
    const password = strength.closest('form').elements.password;
    const meter = strength.querySelector('meter');
    const output = strength.querySelector('output');
    function updateStrength() {
        const value = password.value;
        const length = Array.from(value).length;
        const groups = [/\p{Lu}/u, /\p{Ll}/u, /\d/u, /[^\p{L}\p{N}\s]/u].filter(rule => rule.test(value)).length;
        const distinctive = new Set(value.toLowerCase()).size;
        let score = length ? 1 : 0;
        if (length >= 12 && distinctive >= 6) score = length >= 20 || (length >= 15 && groups >= 3) ? 3 : 2;
        const label = score ? strength.dataset[['low', 'medium', 'strong'][score - 1]] : '';
        meter.value = score;
        meter.setAttribute('aria-valuetext', label);
        if (output.value !== label) output.value = label;
    }
    strength.hidden = false;
    password.addEventListener('input', updateStrength);
    updateStrength();
}

for (const time of document.querySelectorAll('[data-device-time]')) {
    time.textContent = new Intl.DateTimeFormat(document.documentElement.lang, {
        dateStyle: 'medium', timeStyle: 'short',
    }).format(new Date(time.dateTime));
}

for (const form of document.querySelectorAll('form[data-operation]')) {
    form.addEventListener('submit', async event => {
        event.preventDefault();
        const status = form.querySelector('.operation-status');
        const button = event.submitter || form.querySelector('button');
        const data = Object.fromEntries(new FormData(form));
        delete data._token;
        const precondition = data.etag ? {'If-Match': data.etag} : {};
        delete data.etag;
        const searchable = form.querySelector('[name=searchable]');
        if (searchable) data.searchable = searchable.checked;
        status.textContent = phrase('pending');
        button.disabled = true;
        let retry = 0;
        try {
            await json(form.action, form.dataset.operation, data, precondition);
            status.textContent = phrase('done');
            const next = form.dataset.next;
            if (next === 'reload') location.reload();
            else if (next) location.assign(next);
            else status.focus();
        } catch (error) {
            retry = error.retry || 0;
            status.textContent = error.status ? error.message : phrase('offline');
            status.focus();
        } finally {
            if (retry) setTimeout(() => { button.disabled = false; }, retry * 1000);
            else button.disabled = false;
        }
    });
}
