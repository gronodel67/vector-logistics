const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs/promises');
const path = require('node:path');
const {chromium, firefox} = require(process.env.VL_PLAYWRIGHT || 'playwright');
const {nextWebCode} = require('./mailpit.cjs');

const root = new URL(process.env.VL_FORUM_URL || 'http://127.0.0.1:18426');
const output = path.resolve(process.env.VL_FORUM_REPORT || '../out/M6/evidence/forum-browser');
const password = process.env.VL_FORUM_DEMO_PASSWORD;
const secret = process.env.VL_FORUM_DEMO_TOTP;
const marker = crypto.randomBytes(4).toString('hex');
const widths = [320, 390, 768, 1280, 1920];
const results = {checks: [], matrix: [], errors: []};
const engine = process.env.VL_FORUM_BROWSER === 'firefox' ? firefox : chromium;
const markdown = '## Freight route\n\n**Steel** and *coal* with `cargo`.\n\n- first\n- second\n\n1. ordered\n\n> Quoted context\n\n```text\nframe 42\n```\n\n[Help](/en/help)';

function otp() {
    const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
    const bits = [...secret].map(character => alphabet.indexOf(character).toString(2).padStart(5, '0')).join('');
    const decoded = Buffer.from((bits.match(/.{8}/g) || []).map(byte => Number.parseInt(byte, 2)));
    const interval = Buffer.alloc(8);
    interval.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
    const hash = crypto.createHmac('sha1', decoded).update(interval).digest();
    return String((hash.readUInt32BE(hash.at(-1) & 15) & 0x7fffffff) % 1000000).padStart(6, '0');
}

async function goto(page, relative, status = 200) {
    const response = await page.goto(new URL(relative, root).href, {waitUntil: 'domcontentloaded'});
    assert.equal(response.status(), status, relative);
    if (process.env.VL_FORUM_REQUIRE_CSP) {
        assert.match(response.headers()['content-security-policy'] || '', /default-src 'self'; style-src 'self'/);
        results.csp = true;
    }
}

async function login(page, handle, staff = false) {
    const address = handle + '@forum.example.test';
    const readCode = await nextWebCode(address);
    await goto(page, staff ? '/admin/login?lang=en' : '/account/login?lang=en');
    await page.locator('[name=email]').fill(address);
    await page.locator('[name=password]').fill(password);
    if (staff) await page.locator('[name=otp]').fill(otp());
    await page.locator('form button[type=submit], form button').first().click();
    await page.waitForURL('**/account/login/code');
    await page.locator('[name=code]').fill(await readCode());
    await page.locator('form[action="/account/login/code"] button').click();
    await page.waitForURL(staff ? '**/admin/reports' : '**/account');
}

async function screenshot(page, name) {
    await page.screenshot({path: path.join(output, name + '.png'), animations: 'disabled', fullPage: true});
}

async function responsive(page, label, relative, locale) {
    for (const width of widths) {
        await page.setViewportSize({width, height: width < 768 ? 844 : 960});
        await goto(page, relative);
        const dimensions = await page.evaluate(() => ({
            scroll: document.documentElement.scrollWidth,
            viewport: document.documentElement.clientWidth,
            language: document.documentElement.lang,
        }));
        assert.equal(dimensions.scroll, dimensions.viewport, label + ' at ' + width);
        assert.equal(dimensions.language, locale);
        results.matrix.push({page: label, locale, width, ...dimensions});
        if ([390, 1280].includes(width)) await screenshot(page, label + '-' + locale + '-' + width);
    }
}

async function json(page, method, uri, data) {
    const token = await page.locator('[data-csrf]').getAttribute('data-csrf');
    const response = await page.context().request.fetch(new URL(uri, root).href, {
        method, data, headers: {Accept: 'application/json', 'X-CSRF-TOKEN': token},
    });
    return {status: response.status(), data: await response.json()};
}

async function run() {
    assert.ok(password && secret, 'Set the local demo credentials in the environment.');
    await fs.mkdir(output, {recursive: true});
    const browser = await engine.launch(engine === chromium ? {channel: 'chrome'} : {});
    results.browser = browser.version();
    const guest = await browser.newContext({reducedMotion: 'reduce'});
    const member = await browser.newContext({reducedMotion: 'reduce'});
    const second = await browser.newContext({javaScriptEnabled: false});
    const admin = await browser.newContext();
    for (const context of [guest, member, second, admin]) {
        context.on('page', page => {
            page.on('pageerror', () => results.errors.push('pageerror'));
            page.on('console', event => {
                if (event.type() !== 'error') return;
                const message = event.text();
                const status = message.match(/status of (\d{3})/)?.[1];
                if (['400','403','404','409','422'].includes(status)) return;
                const policy = message.match(/Content Security Policy directive: "([a-z-]+)/)?.[1];
                results.errors.push(status ? 'http_' + status : (policy ? 'csp_' + policy : 'console_error'));
            });
        });
    }
    const publicPage = await guest.newPage();
    const page = await member.newPage();
    const noJs = await second.newPage();
    const staff = await admin.newPage();
    try {
        for (const locale of ['ru', 'en']) {
            await responsive(publicPage, 'index', '/' + locale + '/forum', locale);
            await responsive(publicPage, 'tracker', '/' + locale + '/forum/tracker', locale);
        }
        await publicPage.setViewportSize({width: 1280, height: 900});
        await publicPage.evaluate(() => { document.documentElement.style.zoom = '200%'; });
        assert.equal(await publicPage.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), 0);
        assert.ok(await publicPage.evaluate(() => matchMedia('(prefers-reduced-motion: reduce)').matches));
        await publicPage.keyboard.press('Tab');
        assert.equal(await publicPage.locator('.skip').evaluate(element => document.activeElement === element), true);
        await screenshot(publicPage, 'tracker-en-zoom-200');
        results.checks.push('F-11 responsive index and tracker, 200% CSS zoom, Tab, reduced motion');

        await login(page, 'dispatcher_demo');
        await login(noJs, 'engineer_demo');
        await login(staff, 'moderator_demo', true);
        await goto(page, '/en/forum/new?section=help');
        const form = page.locator('.forum-compose');
        await form.locator('[name=title]').fill('Freight inspection ' + marker);
        await form.locator('[name=body]').fill(markdown);
        const visual = form.getByRole('button', {name: 'Visual', exact: true});
        await visual.click();
        await form.locator('[data-forum-visual] [contenteditable=true]').waitFor({state: 'visible'});
        await form.getByRole('button', {name: 'Markdown', exact: true}).click();
        assert.equal(await form.locator('[name=body]').inputValue(), markdown);
        assert.equal(await form.locator('[name=body]').evaluate(element => element === document.activeElement), true);
        const imagePath = '/forum-image-probe-' + marker + '.png';
        let imageRequested = false;
        const trackImage = request => {
            if (new URL(request.url()).pathname === imagePath) imageRequested = true;
        };
        page.on('request', trackImage);
        await form.locator('[name=body]').fill(markdown + '\n\n![External image](https://example.test/x)\n\n![Local image](' + imagePath + ')');
        await visual.click();
        await form.locator('[data-forum-editor-status]').filter({hasText: 'This formatting is preserved in Markdown mode.'}).waitFor();
        assert.match(await form.locator('[name=body]').inputValue(), /External image/);
        assert.equal(imageRequested, false, 'Unsupported Markdown must not load a local image in the visual editor');
        page.off('request', trackImage);
        await form.locator('[name=body]').fill(markdown);
        await form.getByRole('button', {name: 'Preview'}).click();
        const preview = form.locator('[data-forum-preview]');
        await preview.waitFor();
        const rendered = (await preview.innerHTML()).trim();
        assert.match(rendered, /<strong>Steel<\/strong>/);
        await screenshot(page, 'compose-en');
        const draft = await form.locator('[name=draft_id]').inputValue();
        await form.getByRole('button', {name: 'Save draft'}).click();
        await page.waitForURL('**/forum/new?draft=*');
        const tab = await member.newPage();
        await goto(tab, '/en/forum/new?draft=' + draft);
        const revision = Number(await tab.locator('[name=draft_revision]').inputValue());
        const save = await json(page, 'POST', '/en/forum/drafts', {draft_id: draft, draft_revision: revision, body: markdown, title: 'Freight inspection ' + marker, category: 'help', kind: 'topic', language: 'en'});
        assert.equal(save.status, 200);
        const stale = await json(tab, 'POST', '/en/forum/drafts', {draft_id: draft, draft_revision: revision, body: 'Stale second tab text'});
        assert.equal(stale.status, 409);
        await tab.close();
        await goto(page, '/en/forum/new?draft=' + draft);
        await page.getByRole('button', {name: 'Publish', exact: true}).click();
        await page.waitForURL(/\/forum\/t\/\d+\//);
        const topic = new URL(page.url()).pathname;
        const firstPost = await page.locator('.forum-post').first().getAttribute('id');
        assert.equal((await page.locator('.forum-post .forum-markdown').first().innerHTML()).trim(), rendered);
        await goto(noJs, topic);
        await noJs.locator('.forum-post-actions').getByRole('link', {name: 'Reply', exact: true}).first().click();
        await noJs.locator('#reply textarea').fill('Addressed answer from a browser without JavaScript.');
        await noJs.locator('#reply').getByRole('button', {name: 'Preview', exact: true}).click();
        await noJs.locator('[data-forum-preview]').getByText('Addressed answer from a browser without JavaScript.', {exact: true}).waitFor();
        const unreadBefore = Number(await page.locator('[data-forum-unread]').textContent());
        const replyStarted = Date.now();
        await noJs.locator('#reply').getByRole('button', {name: 'Reply', exact: true}).click();
        await noJs.waitForURL(/#post-\d+$/);
        const direct = (await noJs.locator('.forum-post').last().locator('.forum-post-head > a').getAttribute('href'));
        const directPath = new URL(direct).pathname;
        if (process.env.VL_FORUM_LIVE_INBOX) {
            await page.bringToFront();
            await page.waitForFunction(count =>
                Number(document.querySelector('[data-forum-unread]').textContent) > count, unreadBefore,
                {timeout: Math.max(1, 45000 - (Date.now() - replyStarted))});
            results.notification_wait_ms = Date.now() - replyStarted;
        }
        await goto(page, directPath);
        assert.match(await page.locator('.forum-quote').last().innerText(), /Диспетчер/);
        await page.locator('.lang-link').click();
        assert.match(new URL(page.url()).pathname, /^\/ru\/forum\/t\//);
        await goto(page, '/en/forum/post/' + firstPost.replace('post-', '') + '/edit');
        const editPath = new URL(page.url()).pathname;
        const editTab = await member.newPage();
        await goto(editTab, editPath);
        await page.locator('[name=body]').fill('Latest public revision with steel and coal.');
        await page.getByRole('button', {name: 'Save', exact: true}).click();
        await page.waitForURL(/#post-\d+$/);
        await editTab.locator('[name=body]').fill('Text to recover from the stale tab.');
        const conflict = editTab.waitForResponse(response => response.status() === 409);
        await editTab.getByRole('button', {name: 'Save', exact: true}).click();
        const conflictPage = await conflict;
        const conflictHtml = await conflictPage.text();
        assert.ok(conflictHtml.includes('Latest public revision with steel and coal.'),
            'The conflict page should include the current post revision');
        await editTab.locator('pre').waitFor();
        assert.equal(await editTab.locator('[name=body]').inputValue(), 'Text to recover from the stale tab.');
        await editTab.close();
        results.checks.push('F-02/F-03 draft conflict, post conflict, permalink, locale, Crepe round trip, preview and publication without JavaScript');
        if (process.env.VL_FORUM_LIVE_INBOX) {
            await goto(page, '/en/forum/me/notifications');
            const notice = page.locator('.forum-list-row').filter({hasText: 'Freight inspection ' + marker});
            assert.equal(await notice.count(), 1);
            assert.match(await notice.innerText(), /You received a reply/);
            await notice.getByRole('button', {name: 'Open', exact: true}).click();
            await page.waitForURL(/#post-\d+$/);
            results.checks.push('F-08 unread count updated in an open tab, notification merged with subscription, opened and marked read');
        }

        await goto(publicPage, '/en/forum/polls');
        const poll = new URL(await publicPage.locator('.forum-list-row h2 a').first().getAttribute('href')).pathname;
        await goto(publicPage, poll);
        assert.equal(await publicPage.locator('.forum-poll progress').count(), 0);
        await goto(page, poll);
        await page.locator('.forum-poll input[type=radio]').first().check();
        await page.locator('.forum-poll').getByRole('button', {name: 'Vote', exact: true}).click();
        await page.locator('.forum-poll progress').first().waitFor();
        await responsive(page, 'poll', poll, 'en');
        await responsive(page, 'poll', poll.replace('/en/', '/ru/'), 'ru');
        await goto(page, poll);
        await page.getByRole('button', {name: 'Remove vote', exact: true}).click();
        await page.getByText('Results appear after you vote or the poll closes.').waitFor();
        results.checks.push('F-04 guest aggregate hidden, voting and clearing with the member browser');

        await goto(noJs, topic);
        const reaction = noJs.locator('.forum-post').first().locator('details').last();
        await reaction.locator('summary').click();
        await reaction.locator('select').selectOption('helpful');
        await reaction.getByRole('button', {name: 'Save', exact: true}).click();
        await noJs.locator('.forum-post').first().getByText(/Helpful 1/).waitFor();
        await goto(staff, '/admin/forum?lang=en');
        await staff.locator('.forum-admin-columns aside li a').first().click();
        await staff.getByRole('button', {name: 'Approve', exact: true}).waitFor();
        const selected = new URL(staff.url());
        await responsive(staff, 'moderation', selected.pathname + selected.search, 'en');
        selected.searchParams.set('lang', 'ru');
        await responsive(staff, 'moderation', selected.pathname + selected.search, 'ru');
        await responsive(page, 'notifications', '/en/forum/me/notifications', 'en');
        await responsive(page, 'notifications', '/ru/forum/me/notifications', 'ru');
        await responsive(page, 'compose', '/en/forum/new?section=help', 'en');
        await responsive(page, 'compose', '/ru/forum/new?section=help', 'ru');
        results.checks.push('F-05 reaction present after server form, F-07 TOTP queue, F-11 polls, queue, notifications and editor matrix');
        assert.deepEqual(results.errors, []);
    } finally {
        await fs.writeFile(path.join(output, 'browser-summary.json'), JSON.stringify(results, null, 2) + '\n');
        await browser.close();
    }
}

run().catch(error => {
    process.stderr.write(error.message.replaceAll(root.origin, '[local portal]') + '\n');
    process.exitCode = 1;
});
