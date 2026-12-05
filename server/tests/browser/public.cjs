const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const path = require('node:path');
const { chromium, firefox } = require(process.env.VL_PLAYWRIGHT || 'playwright');

const root = new URL(process.env.VL_BROWSER_URL || 'http://127.0.0.1:18767');
const output = path.resolve(process.env.VL_BROWSER_REPORT || 'out/portal-browser');
const stagePin = process.env.VL_BROWSER_TLS_SPKI;
const args = stagePin ? ['--ignore-certificate-errors-spki-list=' + stagePin] : [];
const profile = {width: 390, height: 844, latency: 150, down: 200000, up: 94000, cpu: 4};

async function goto(page, slug) {
    const response = await page.goto(new URL(slug, root).href, {waitUntil: 'networkidle'});
    assert.equal(response.status(), 200, slug);
}

async function picture(page, file) {
    await page.screenshot({path: path.join(output, file + '.png')});
}

async function responsive(browser) {
    const checks = [];
    for (const locale of ['ru', 'en']) {
        const context = await browser.newContext({locale});
        const page = await context.newPage();
        for (const width of [320, 390, 768, 1280, 1920]) {
            await page.setViewportSize({width, height: width < 768 ? 844 : 960});
            await goto(page, '/' + locale);
            assert.equal(await page.locator('html').getAttribute('lang'), locale);
            const metrics = await page.evaluate(() => ({
                width: document.documentElement.scrollWidth,
                view: document.documentElement.clientWidth,
                cta: document.querySelector('.hero .primary').getBoundingClientRect().bottom,
                height: innerHeight,
            }));
            assert.equal(metrics.width, metrics.view, locale + ' overflow at ' + width);
            assert.ok(metrics.cta < metrics.height, 'CTA above the fold at ' + width);
            checks.push({locale, width, ...metrics});
            if ([390, 1280].includes(width)) await picture(page, `home-${locale}-${width}`);
        }
        await page.setViewportSize({width: 1280, height: 900});
        await page.evaluate(() => { document.documentElement.style.zoom = '200%'; });
        const zoom = await page.evaluate(() => ({
            scroll: document.documentElement.scrollWidth,
            view: document.documentElement.clientWidth,
            zoom: getComputedStyle(document.documentElement).zoom,
        }));
        assert.equal(zoom.scroll, zoom.view, 'Page overflow at 200% CSS zoom');
        await picture(page, `home-${locale}-zoom-200`);
        checks.push({locale, ...zoom});
        await goto(page, `/${locale}/download?platform=linux`);
        assert.match(await page.locator('a[aria-current=true]').innerText(), /Linux/);
        await picture(page, `download-${locale}`);
        await goto(page, `/${locale}/help/first-contract`);
        await page.locator('details summary').click();
        await page.locator('details a[href^="#"]').first().click();
        assert.ok(new URL(page.url()).hash.length > 1);
        await picture(page, `help-${locale}`);
        const href = await page.locator('.lang-link').getAttribute('href');
        assert.equal(href, `/${locale === 'ru' ? 'en' : 'ru'}/help/first-contract`);
        await goto(page, `/${locale}/news`);
        await picture(page, `news-${locale}`);
        await context.close();
    }
    return checks;
}

async function routes(browser) {
    const context = await browser.newContext({viewport: {width: 390, height: 844}, hasTouch: true});
    const page = await context.newPage();
    await goto(page, '/en');
    const section = page.locator('#cargo-route');
    await section.scrollIntoViewIfNeeded();
    const tabs = section.getByRole('tab');
    await tabs.first().focus();
    await page.keyboard.press('ArrowRight');
    assert.equal(await tabs.nth(1).getAttribute('aria-selected'), 'true');
    assert.ok(await tabs.nth(1).evaluate(element => document.activeElement === element));
    await page.waitForTimeout(500);
    await picture(page, 'route-full-station');
    const rapid = await section.evaluate(element => {
        const tabs = [...element.querySelectorAll('[data-step]')];
        [2, 0, 2].forEach(i => tabs[i].click());
        return {state: tabs[2].getAttribute('aria-selected'), detail: !element.querySelector('[data-panel="2"]').hidden};
    });
    assert.deepEqual(rapid, {state: 'true', detail: true});
    await page.waitForTimeout(530);
    assert.equal(Number(await section.locator('[data-cargo]').getAttribute('cx')), 113);
    await picture(page, 'route-full-delivery');
    await tabs.first().tap();
    await page.evaluate(() => {
        Object.defineProperty(document, 'hidden', {configurable: true, value: true});
        document.dispatchEvent(new Event('visibilitychange'));
    });
    assert.equal(Number(await section.locator('[data-cargo]').getAttribute('cx')), 616);
    await page.evaluate(() => { delete document.hidden; });
    await tabs.nth(2).tap();
    await page.locator('footer').scrollIntoViewIfNeeded();
    await page.waitForFunction(() => Number(document.querySelector('[data-cargo]').getAttribute('cx')) === 113);
    await section.scrollIntoViewIfNeeded();
    await page.emulateMedia({reducedMotion: 'reduce'});
    await tabs.first().tap();
    assert.equal(Number(await section.locator('[data-cargo]').getAttribute('cx')), 616);
    await picture(page, 'route-reduced-production');
    await tabs.nth(1).tap();
    await picture(page, 'route-reduced-station');
    await tabs.nth(2).tap();
    assert.equal(Number(await section.locator('[data-cargo]').getAttribute('cx')), 113);
    await picture(page, 'route-reduced-delivery');
    const gallery = page.locator('[data-gallery]').first();
    await gallery.click();
    await page.locator('dialog[open]').waitFor();
    await page.keyboard.press('Escape');
    assert.ok(await gallery.evaluate(element => document.activeElement === element));
    await context.close();
    const offlineMedia = await browser.newContext({javaScriptEnabled: false});
    await offlineMedia.route('**/*.webp', route => route.abort());
    const fallback = await offlineMedia.newPage();
    await goto(fallback, '/ru');
    await fallback.locator('a[href="#step-station"]').click();
    assert.ok(await fallback.locator('#step-station a').isVisible());
    await fallback.locator('.hero .primary').click();
    assert.equal(await fallback.locator('h1').innerText(), 'Скачать игру');
    await offlineMedia.close();
    const failedMedia = await browser.newContext();
    await failedMedia.route('**/*.webp', route => route.abort());
    const failedPage = await failedMedia.newPage();
    await goto(failedPage, '/en');
    await failedPage.getByRole('tab', {name: 'Delivery'}).click();
    assert.equal(await failedPage.getByRole('tab', {name: 'Delivery'}).getAttribute('aria-selected'), 'true');
    assert.ok(await failedPage.locator('#step-delivery a[href="/en/download"]').isVisible());
    await failedMedia.close();
}

async function trace(cdp, action, file) {
    const complete = new Promise(resolve => cdp.once('Tracing.tracingComplete', resolve));
    await cdp.send('Tracing.start', {
        categories: 'devtools.timeline,disabled-by-default-devtools.timeline,blink.user_timing,loading',
        transferMode: 'ReturnAsStream',
    });
    await action();
    await cdp.send('Tracing.end');
    const {stream} = await complete;
    const chunks = [];
    let response;
    do {
        response = await cdp.send('IO.read', {handle: stream});
        chunks.push(Buffer.from(response.data, response.base64Encoded ? 'base64' : 'utf8'));
    } while (!response.eof);
    await cdp.send('IO.close', {handle: stream});
    const content = Buffer.concat(chunks);
    await fs.writeFile(path.join(output, file), content);
    return JSON.parse(content);
}

async function performanceSeries(browser) {
    const loads = [];
    let effectTrace;
    for (let iteration = 0; iteration < 3; iteration++) {
        const context = await browser.newContext({viewport: {width: profile.width, height: profile.height}, isMobile: true, hasTouch: true});
        const page = await context.newPage();
        await page.addInitScript(() => {
            const observations = {lcp: 0, cls: 0, long: []};
            window.portalMetrics = observations;
            new PerformanceObserver(list => { observations.lcp = list.getEntries().at(-1)?.startTime || observations.lcp; })
                .observe({type: 'largest-contentful-paint', buffered: true});
            new PerformanceObserver(list => {
                for (const item of list.getEntries()) if (!item.hadRecentInput) observations.cls += item.value;
            }).observe({type: 'layout-shift', buffered: true});
            new PerformanceObserver(list => observations.long.push(...list.getEntries().map(entry => entry.duration)))
                .observe({type: 'longtask', buffered: true});
        });
        const cdp = await context.newCDPSession(page);
        await cdp.send('Network.enable');
        await cdp.send('Network.setCacheDisabled', {cacheDisabled: true});
        await cdp.send('Network.emulateNetworkConditions', {
            offline: false, latency: profile.latency, downloadThroughput: profile.down, uploadThroughput: profile.up,
        });
        await cdp.send('Emulation.setCPUThrottlingRate', {rate: profile.cpu});
        if (iteration === 0) await trace(cdp, () => goto(page, '/ru'), 'trace-cold.json');
        else await goto(page, '/ru');
        await page.waitForTimeout(400);
        const cold = await page.evaluate(() => {
            const all = [...performance.getEntriesByType('navigation'), ...performance.getEntriesByType('resource')];
            return {...window.portalMetrics, bytes: all.reduce((sum, item) => sum + item.transferSize, 0),
                scripts: all.filter(item => /\.js$/.test(item.name)).reduce((sum, item) => sum + item.encodedBodySize, 0),
                media3d: all.filter(item => /\.(?:mp4|webm|gltf|glb)$/.test(item.name)).length};
        });
        loads.push(cold);
        if (iteration === 0) {
            const section = page.locator('#cargo-route');
            await section.scrollIntoViewIfNeeded();
            await page.waitForTimeout(250);
            await page.evaluate(() => { performance.mark('route-start'); window.portalMetrics.long.length = 0; });
            const before = await section.boundingBox();
            const log = await trace(cdp, async () => {
                for (const step of [1, 2, 0, 1, 2]) {
                    await section.getByRole('tab').nth(step).tap();
                    await page.waitForTimeout(510);
                }
            }, 'trace-route.json');
            const after = await section.boundingBox();
            assert.equal(after.height, before.height, 'Route selection changes surrounding layout');
            effectTrace = {
                beforeHeight: before.height, afterHeight: after.height, traceEvents: log.traceEvents.length,
                longTasks: await page.evaluate(() => window.portalMetrics.long),
            };
        }
        await context.close();
    }
    return {profile, loads, effectTrace};
}

async function main() {
    await fs.mkdir(output, {recursive: true});
    const browser = await chromium.launch({channel: 'chrome', args});
    const result = {browser: browser.version(), url: root.origin};
    try {
        result.responsive = await responsive(browser);
        await routes(browser);
        result.routes = true;
        result.performance = await performanceSeries(browser);
    } finally {
        await browser.close();
    }
    if (!stagePin) {
        const fox = await firefox.launch();
        try {
            const page = await fox.newPage({viewport: {width: 390, height: 844}, reducedMotion: 'reduce'});
            for (const slug of ['/en', '/en/download', '/en/help/first-contract', '/en/news']) await goto(page, slug);
            await goto(page, '/en');
            await page.getByRole('tab', {name: 'Delivery'}).click();
            assert.equal(await page.getByRole('tab', {name: 'Delivery'}).getAttribute('aria-selected'), 'true');
            await picture(page, 'firefox-route');
            result.firefox = fox.version();
        } finally {
            await fox.close();
        }
    }
    await fs.writeFile(path.join(output, 'browser.json'), JSON.stringify(result, null, 2) + '\n');
}

main().catch(error => { console.error(error.message); process.exitCode = 1; });
