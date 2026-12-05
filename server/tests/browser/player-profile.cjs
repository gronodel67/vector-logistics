const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs/promises');
const path = require('node:path');
const {chromium} = require(process.env.VL_PLAYWRIGHT || 'playwright');
const {nextWebCode, nextGameCode} = require('./mailpit.cjs');

const root = new URL(process.env.VL_PROFILE_URL || 'http://127.0.0.1:18437');
const output = path.resolve(process.env.VL_PROFILE_REPORT || '../out/M6/evidence/portal-profile-browser');
const password = process.env.VL_FORUM_DEMO_PASSWORD;
const email = 'dispatcher_demo@forum.example.test';
const checks = [];

async function open(page, url) {
    const response = await page.goto(new URL(url, root).href);
    assert.equal(response.status(), 200, url);
    return response;
}

async function login(page, address = email, passphrase = password) {
    const readCode = await nextWebCode(address);
    await open(page, '/account/login?lang=en');
    await page.locator('[name=email]').fill(address);
    await page.locator('[name=password]').fill(passphrase);
    await page.locator('form button').first().click();
    await page.waitForURL('**/account/login/code');
    await page.locator('[name=code]').fill(await readCode());
    await page.locator('form[action="/account/login/code"] button').click();
    await page.waitForURL('**/account');
}

async function main() {
    assert.ok(password);
    await fs.mkdir(output, {recursive: true});
    const browser = await chromium.launch({channel: 'chrome'});
    const mobile = await browser.newContext({viewport: {width: 390, height: 844}, isMobile: true, hasTouch: true});
    const desktop = await browser.newContext({userAgent: 'Mozilla Firefox Linux'});
    const other = await browser.newContext({userAgent: 'Mozilla Chrome Windows'});
    const errors = [];
    for (const context of [mobile, desktop, other]) {
        context.on('page', page => {
            page.on('pageerror', () => errors.push('pageerror'));
            page.on('console', message => {
                if (message.type() === 'error' && message.text().includes('Content Security Policy')) errors.push('CSP');
            });
        });
    }

    try {
        const registration = await mobile.newPage();
        const response = await open(registration, '/account/register?lang=en');
        if (process.env.VL_PROFILE_REQUIRE_CSP) assert.match(response.headers()['content-security-policy'], /default-src 'self'/);
        assert.doesNotMatch(await registration.locator('.site-header').innerText(), /@include/);
        assert.equal(await registration.locator('[name=invite]').count(), 0);
        const input = registration.locator('[name=password]');
        const meter = registration.locator('[data-password-strength]');
        for (const [value, label] of [['aaa', 'Low'], ['freightline12', 'Medium'], ['longer freight route 19!', 'Strong']]) {
            await input.fill(value);
            assert.equal(await meter.locator('output').textContent(), label);
        }
        await registration.screenshot({path: path.join(output, 'registration-en-390.png'), fullPage: true});
        const tag = 'profile_' + crypto.randomBytes(5).toString('hex');
        const address = tag + '@example.test';
        await registration.locator('[name=email]').fill(address);
        await registration.locator('[name=displayName]').fill('Profile Browser Check');
        await registration.locator('[name=handle]').fill(tag);
        await registration.getByRole('button', {name: 'Create account'}).click();
        await registration.waitForURL('**/account/login');
        await login(registration, address, 'longer freight route 19!');
        await registration.getByText('Verify your email address to access online services.').waitFor();
        checks.push('Open registration, three password meter levels and email verification requirement');

        const account = await desktop.newPage();
        const remote = await other.newPage();
        await login(account);
        await login(remote);
        const profile = account.locator('#profile-details');
        await profile.locator('[name=about]').fill('Steelworks, railways and freight planning.');
        assert.equal(await profile.locator('[name=birth_date]').getAttribute('type'), 'date');
        await profile.locator('[name=birth_date]').fill('1990-05-04');
        await profile.locator('[name=website]').fill('https://example.test/rail');
        await profile.getByRole('button', {name: 'Save', exact: true}).click();
        await account.waitForURL('**/account#profile-details');
        await account.locator('#avatar [name=avatar]').setInputFiles(path.join(output, 'avatar-fixture.png'));
        await account.locator('#avatar').getByRole('button', {name: 'Upload avatar'}).click();
        await account.waitForURL('**/account#avatar');
        const avatar = await account.locator('#avatar img').getAttribute('src');
        assert.match(avatar, /^\/avatars\/[a-f0-9-]+$/);
        const media = await desktop.request.get(new URL(avatar, root).href);
        assert.equal(media.status(), 200);
        assert.equal(media.headers()['content-type'], 'image/webp');
        assert.equal((await media.body()).subarray(8, 12).toString(), 'WEBP');
        await open(account, '/account/portal/profile/dispatcher_demo?lang=en');
        assert.equal(await account.locator('main img.player-avatar').first().getAttribute('src'), avatar);
        await account.getByRole('link', {name: 'example.test'}).waitFor();
        assert.equal(await account.locator('[datetime="1990-05-04"]').count(), 1);
        const publicPage = await mobile.newPage();
        await open(publicPage, '/ru/forum/u/dispatcher_demo');
        assert.equal(await publicPage.locator('main img.player-avatar').first().getAttribute('src'), avatar);
        await publicPage.waitForFunction(() => document.querySelector('main img.player-avatar').naturalWidth === 256);
        assert.equal(await publicPage.locator('[datetime="1990-05-04"]').count(), 0);
        assert.equal(await publicPage.locator('[data-activity-date]').count(), 365);
        assert.ok(await publicPage.locator('[data-activity-count]:not([data-activity-count="0"])').count());
        assert.equal(await publicPage.evaluate(() => document.documentElement.scrollWidth), 390);
        const latestVisible = await publicPage.locator('[data-activity-count]:not([data-activity-count="0"])').last().evaluate(cell => {
            const bounds = cell.closest('.activity-scroll').getBoundingClientRect();
            const day = cell.getBoundingClientRect();
            return day.left >= bounds.left - 1 && day.right <= bounds.right + 1;
        });
        assert.equal(latestVisible, true, 'Recent activity must be visible when the mobile heatmap opens');
        await publicPage.screenshot({path: path.join(output, 'forum-activity-ru-390.png'), fullPage: true});
        const topicPath = await publicPage.locator('.forum-list-row h2 a').first().getAttribute('href');
        await open(publicPage, topicPath);
        assert.ok(await publicPage.locator('.forum-post img[src="' + avatar + '"]').count());
        checks.push('Avatar upload and WebP delivery across profile and posts, date privacy, website and responsive heatmap');

        await open(account, '/account?lang=en');
        const devices = account.locator('#sessions');
        await devices.getByText('Current session').waitFor();
        const remoteSession = devices.locator('.device-row').filter({hasText: 'Chrome · Windows'});
        await remoteSession.getByRole('button', {name: 'End session'}).click();
        await account.waitForURL('**/account#sessions');
        await remote.goto(new URL('/account', root).href);
        assert.match(remote.url(), /\/account\/login/);
        await login(remote);
        const readCode = await nextGameCode(email);
        const gameLogin = new URL('/api/v1/auth/login', root).href;
        const device = 'Profile browser game fixture';
        const challenge = await other.request.post(gameLogin, {
            headers: {'Accept-Language': 'en'}, data: {email, password, device},
        });
        assert.equal(challenge.status(), 401);
        assert.equal((await challenge.json()).error.code, 'game_code_required');
        const token = await other.request.post(gameLogin, {
            headers: {'Accept-Language': 'en'}, data: {email, password: await readCode(), device},
        });
        assert.equal(token.status(), 200);
        const game = await token.json();
        await open(account, '/account?lang=en');
        await account.screenshot({path: path.join(output, 'account-en.png'), fullPage: true});
        await devices.getByRole('checkbox', {name: 'End all sessions, including this one'}).check();
        await devices.getByRole('button', {name: 'Sign out on all devices'}).click();
        await account.waitForURL('**/account/login?lang=en');
        await remote.goto(new URL('/account', root).href);
        assert.match(remote.url(), /\/account\/login/);
        const denied = await other.request.get(new URL('/api/v1/me', root).href, {
            headers: {Authorization: 'Bearer ' + game.token},
        });
        assert.equal(denied.status(), 401);
        checks.push('Current session display, remote browser sign-out and all-device browser and game revocation');
        assert.deepEqual(errors, []);
        await fs.writeFile(path.join(output, 'browser.json'), JSON.stringify({browser: browser.version(), checks, errors}, null, 2) + '\n');
    } finally {
        await browser.close();
    }
}

main().catch(error => {
    process.stderr.write((error.stack ?? error.message).replaceAll(root.origin, '[local portal]') + '\n');
    process.exitCode = 1;
});
