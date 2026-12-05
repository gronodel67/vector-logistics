const assert = require('node:assert/strict');
const {setTimeout: delay} = require('node:timers/promises');

async function json(path) {
    const root = process.env.VL_BROWSER_MAILPIT_URL || 'http://127.0.0.1:8025';
    const response = await fetch(new URL(path, root), {signal: AbortSignal.timeout(3000)});
    assert.ok(response.ok, 'Expected a successful response from the browser-test inbox.');
    return response.json();
}

async function messages(recipient) {
    const result = await json('/api/v1/search?' + new URLSearchParams({query: 'to:' + recipient}));
    return result.messages ?? [];
}

async function nextCode(recipient, subject, pattern) {
    const seen = new Set((await messages(recipient)).map(message => message.ID));
    return async () => {
        const deadline = Date.now() + 25000;
        do {
            const latest = (await messages(recipient)).find(message => !seen.has(message.ID) && message.Subject === subject);
            if (latest) {
                const detail = await json('/api/v1/message/' + encodeURIComponent(latest.ID));
                const code = pattern.exec(detail.Text.replaceAll('\r', ''))?.[1];
                assert.ok(code, 'Expected an email code in the text body.');
                return code;
            }
            await delay(500);
        } while (Date.now() < deadline);
        throw new Error('No new code arrived in the browser-test inbox.');
    };
}

module.exports = {
    nextWebCode: recipient => nextCode(recipient, 'Your sign-in code', /^([0-9]{6})$/m),
    nextGameCode: recipient => nextCode(recipient, 'Your game sign-in code', /^(vl-game-[0-9a-f]{64})$/m),
};
