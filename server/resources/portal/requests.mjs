export const ru = document.documentElement.lang === 'ru';
const messages = {
    pending: ['Выполняется…', 'Working…'],
    done: ['Готово', 'Done'],
    offline: ['Связь прервана. Повторите действие.', 'Connection interrupted. Try again.'],
    401: ['Сеанс завершён. Войдите снова.', 'Session ended. Sign in again.'],
    403: ['Действие недоступно для аккаунта.', 'This action is unavailable for your account.'],
    404: ['Данные недоступны или уже изменились.', 'Data is unavailable or has changed.'],
    409: ['Конфликт. Проверьте текущее состояние.', 'Conflict. Check the current state.'],
    412: ['Версия изменилась. Проверьте историю.', 'The version changed. Check its history.'],
    413: ['Файл превышает лимит.', 'The file exceeds the limit.'],
    419: ['Сеанс изменился. Обновите страницу.', 'Session changed. Reload the page.'],
    422: ['Проверьте введённые данные.', 'Check the values you entered.'],
    429: ['Лимит запросов. Повторите позже.', 'Request limit reached. Try again later.'],
    503: ['Сервис недоступен. Повторите позже.', 'Service unavailable. Try again later.'],
    cloud_quota: ['Облачная квота исчерпана.', 'Cloud quota reached.'],
    verification_required: ['Подтвердите адрес почты.', 'Verify your email address.'],
    assistant_private_text: ['Уберите личные данные из вопроса.', 'Remove personal data from your question.'],
};

export function phrase(key) {
    return (messages[key] || messages.offline)[ru ? 0 : 1];
}

export function headers() {
    return {
        Accept: 'application/json',
        'X-CSRF-TOKEN': document.querySelector('[data-csrf]').dataset.csrf,
    };
}

export async function result(response) {
    if (response.status === 204) return null;
    const body = await response.json().catch(() => null);
    if (response.ok) return body;
    const code = body?.error?.code;
    const retry = Number(response.headers.get('Retry-After'));
    const fields = body?.error?.details?.fields?.join(', ');
    const hint = retry > 0 ? (ru ? ` Через ${retry} с.` : ` In ${retry} s.`) : '';
    throw Object.assign(new Error(phrase(code in messages ? code : response.status) + (fields ? ` (${fields})` : '') + hint), {status: response.status, retry});
}

export function json(url, method, data, extra = {}) {
    return fetch(url, {
        method,
        headers: {...headers(), 'Content-Type': 'application/json', ...extra},
        body: data === undefined ? undefined : JSON.stringify(data),
    }).then(result);
}
