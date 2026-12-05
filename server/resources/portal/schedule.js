const form = document.querySelector('[data-schedule]');
const input = form.querySelector('input[type=datetime-local]');
const utc = form.querySelector('input[type=hidden][name=publishAt]');
const description = form.querySelector('[data-zone]');
const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
const ru = document.documentElement.lang === 'ru';
input.removeAttribute('name');
utc.disabled = false;
description.textContent = (ru ? 'Местное время, ' : 'Local time, ') + zone;
form.addEventListener('submit', event => {
    utc.value = '';
    if (event.submitter?.value !== 'schedule') return;
    const time = new Date(input.value);
    if (!input.value || Number.isNaN(time.getTime())) {
        event.preventDefault();
        input.reportValidity();
        input.focus();
        return;
    }
    utc.value = time.toISOString().slice(0, 16);
});
