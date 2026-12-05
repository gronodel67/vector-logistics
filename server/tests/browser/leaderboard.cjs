const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const path = require('node:path');
const {chromium} = require(process.env.VL_PLAYWRIGHT || 'playwright');
const {nextWebCode} = require('./mailpit.cjs');

const root = new URL(process.env.VL_LEADERBOARD_BROWSER_URL || 'http://127.0.0.1:18446');
const output = path.resolve(process.env.VL_LEADERBOARD_BROWSER_REPORT || '../out/M6/leaderboard-acceptance/browser');
const recipient = process.env.VL_LEADERBOARD_BROWSER_EMAIL || 'harborforge@example.test';
const player = process.env.VL_LEADERBOARD_BROWSER_PLAYER || 'Switchyard';

async function open(page, route) {
    const response = await page.goto(new URL(route, root).href);
    assert.equal(response.status(), 200, route);
}

async function run() {
    assert.ok(process.env.VL_LEADERBOARD_BROWSER_PASSWORD);
    await fs.mkdir(output, {recursive: true});
    const browser = await chromium.launch({channel: 'chrome'});
    try {
        const context = await browser.newContext();
        const page = await context.newPage();
        await open(page, '/en/leaderboard?view=global&difficulty=hard');
        assert.equal(await page.locator('.leaderboard-table').count(), 0);
        const code = process.env.VL_LEADERBOARD_BROWSER_CODE_READER
            ? () => require(process.env.VL_LEADERBOARD_BROWSER_CODE_READER)(recipient) : await nextWebCode(recipient);
        await page.locator('main').getByRole('link', {name: 'Sign in'}).click();
        await page.locator('[name=email]').fill(recipient);
        await page.locator('[name=password]').fill(process.env.VL_LEADERBOARD_BROWSER_PASSWORD);
        await page.locator('form button').first().click();
        await page.waitForURL('**/account/login/code');
        await page.locator('[name=code]').fill(await code());
        await page.locator('form[action="/account/login/code"] button').click();
        await page.waitForURL(url => url.pathname === '/en/leaderboard' && url.searchParams.get('view') === 'global' &&
            url.searchParams.get('difficulty') === 'hard');
        const unityReport = process.env.VL_LEADERBOARD_BROWSER_UNITY_REPORT;
        if (unityReport) {
            const unity = JSON.parse(await fs.readFile(unityReport, 'utf8'));
            await open(page, '/en/leaderboard?view=global&difficulty=easy');
            const own = page.locator('.leaderboard-table tr.leaderboard-own');
            assert.equal(Number(await own.locator('td').nth(0).innerText()), unity.rank);
            assert.equal(Number(await own.locator('td').nth(2).innerText()), unity.wins);
            assert.equal(Number(await own.locator('td').nth(3).innerText()), unity.delivered);
            assert.equal(Number(await own.locator('td').nth(4).getAttribute('title')), unity.tick);
            await page.screenshot({path: path.join(output, 'verified-global.png')});
            await fs.writeFile(path.join(output, 'browser-unity.json'), JSON.stringify({passed: true, unity}, null, 2));
            return;
        }
        const rows = [];
        for (const locale of ['en', 'ru']) {
            for (const width of [320, 390, 768, 1280, 1920]) {
                await page.setViewportSize({width, height: 900});
                for (const view of ['top', 'friends', 'global']) {
                    await open(page, '/' + locale + '/leaderboard?view=' + view + '&difficulty=normal');
                    assert.equal(await page.locator('.leaderboard-table').count(), 1);
                    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth), true, locale + '/' + width);
                    const name = locale + '-' + width + '-' + view;
                    if (width === 390 || width === 1280) await page.screenshot({path: path.join(output, name + '.png')});
                    rows.push(name);
                }
            }
        }
        await open(page, '/en/leaderboard?view=friends&difficulty=hard');
        const link = page.locator('.leaderboard-player').filter({hasText: player});
        const id = await link.getAttribute('id');
        await link.focus();
        await page.keyboard.press('Enter');
        await page.waitForURL('**/leaderboard/players/*');
        assert.match(await page.locator('h1').innerText(), new RegExp(player));
        await page.screenshot({path: path.join(output, 'en-profile.png')});
        await page.getByRole('link', {name: 'Back to leaderboard'}).click();
        await page.waitForFunction(expected => document.activeElement.id === expected, id);
        assert.equal(await page.evaluate(() => document.activeElement.id), id);
        assert.match(page.url(), /difficulty=hard&view=friends/);
        const noscript = await browser.newContext({javaScriptEnabled: false, storageState: await context.storageState(), viewport: {width: 390, height: 844}});
        const direct = await noscript.newPage();
        await open(direct, '/ru/leaderboard?view=top&difficulty=easy');
        await direct.locator('.leaderboard-player').filter({hasText: player}).click();
        assert.match(await direct.locator('h1').innerText(), new RegExp(player));
        await fs.writeFile(path.join(output, 'browser.json'), JSON.stringify({passed: true, browser: browser.version(), rows, keyboard: true, noScript: true}, null, 2));
    } finally {
        await browser.close();
    }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
