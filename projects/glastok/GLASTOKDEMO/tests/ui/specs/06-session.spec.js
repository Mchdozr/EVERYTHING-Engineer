// 6) Oturum dayanıklılığı:
//   - Sekme boşta bekler (E2E_IDLE_SECONDS); bu sürede yeniden bağlanma katmanı / Blazor hatası izlenir,
//     ardından mevcut devrenin hâlâ etkileşimli olduğu (topbar arama) ve sayfa yenilemenin oturumu
//     koruduğu doğrulanır.
//   - Birden çok sekme: oturum HttpOnly çerezde (GÜV-13) olduğundan aynı tarayıcıdaki tüm sekmeler aynı
//     oturumu kullanır; iki sekmede sırayla birkaç sayfa gezilir. Ayrıca yeni sekme ve window.open
//     davranışı ile bir sekmede çıkış yapınca diğer sekmenin girişe düştüğü doğrulanır.

import { test, expect } from '../lib/fixtures.js';
import { env } from '../lib/env.js';
import { loginViaUi, waitForPageReady, gotoAndMeasure, readSessionStorage } from '../lib/blazor.js';
import { attachPageMonitor, readDomEvents, reconnectVisible, blazorErrorVisible } from '../lib/monitor.js';
import { snap, mergeResult } from '../lib/artifacts.js';

const RESULT = 'session';

async function circuitInteractive(page) {
    // Blazor gidiş-dönüşü gerektiren bir etkileşim: topbar arama açılır menüsü
    const btn = page.locator('.gs-topbar__icon-btn[aria-label="Ara"]');
    if (!(await btn.isVisible().catch(() => false))) return { ok: false, reason: 'arama butonu yok' };
    const t0 = Date.now();
    await btn.click();
    const opened = await page.locator('.gs-search-dropdown--visible').waitFor({ state: 'visible', timeout: 8000 })
        .then(() => true).catch(() => false);
    const ms = Date.now() - t0;
    if (opened) await btn.click().catch(() => {});
    return { ok: opened, roundTripMs: ms };
}

test('boşta bekleme: devre canlı kalır, yenileme sonrası oturum korunur', async ({ page, monitor }) => {
    test.setTimeout((env.idleSeconds + 180) * 1000);
    await loginViaUi(page, env.adminUsername, env.adminPassword);
    await waitForPageReady(page);
    const wsOpenedAtStart = monitor.ws.opened;

    const samples = [];
    const t0 = Date.now();
    while (Date.now() - t0 < env.idleSeconds * 1000) {
        await page.waitForTimeout(Math.min(15000, env.idleSeconds * 1000 - (Date.now() - t0) + 10));
        samples.push({
            atSec: Math.round((Date.now() - t0) / 1000),
            reconnectVisible: await reconnectVisible(page),
            blazorError: await blazorErrorVisible(page),
        });
    }
    const domDuringIdle = await readDomEvents(page);
    const interactiveAfterIdle = await circuitInteractive(page);
    const wsDuringIdle = { opened: monitor.ws.opened - wsOpenedAtStart, closed: monitor.ws.closed };

    // Yenileme
    const tReload = Date.now();
    await page.reload({ waitUntil: 'domcontentloaded' });
    const ready = await waitForPageReady(page);
    const afterReload = {
        path: new URL(page.url()).pathname,
        state: ready.state,
        msToReady: Date.now() - tReload,
        sidebarVisible: await page.locator('#sidebar').isVisible().catch(() => false),
        sessionKeys: Object.keys(await readSessionStorage(page)).sort(),
        interactive: await circuitInteractive(page),
        screenshot: await snap(page, 'session-after-idle-reload'),
    };
    const result = {
        idleSeconds: env.idleSeconds, samples, reconnectEvents: domDuringIdle.reconnect, blazorErrors: domDuringIdle.blazorErrors,
        interactiveAfterIdle, wsDuringIdle, afterReload, errors: monitor.since(),
    };
    mergeResult(RESULT, 'idleAndReload', result);

    expect.soft(samples.some((s) => s.reconnectVisible), 'boşta beklerken yeniden bağlanma katmanı görünmemeli').toBe(false);
    expect.soft(domDuringIdle.blazorErrors, 'boşta beklerken Blazor hatası').toEqual([]);
    expect(interactiveAfterIdle.ok, 'boşta bekleme sonrası devre etkileşimli olmalı').toBe(true);
    expect(afterReload.path, 'yenileme sonrası oturum korunmalı (login’e atmamalı)').toBe('/');
    expect(afterReload.state).toBe('ready');
});

test('sekme çoğaltma: iki sekme birlikte gezinir; yeni sekme / window.open / tek sekmede çıkış davranışı', async ({ page, context, monitor }) => {
    test.setTimeout(240_000);
    await loginViaUi(page, env.adminUsername, env.adminPassword);
    await waitForPageReady(page);
    await page.goto('/products');
    await waitForPageReady(page);

    // B: ikinci sekme, aynı URL (oturum çerezi tarayıcı genelinde)
    const pageB = await context.newPage();
    const monB = attachPageMonitor(pageB);
    await pageB.goto(page.url(), { waitUntil: 'domcontentloaded' });
    const bReady = await waitForPageReady(pageB);

    // A ve B'de sırayla gezin
    const route = ['/reports/stock', '/customers', '/sales-orders', '/invoices', '/'];
    const steps = [];
    for (const url of route) {
        for (const [name, p] of [['A', page], ['B', pageB]]) {
            const m = await gotoAndMeasure(p, url);
            steps.push({ tab: name, url, finalPath: new URL(m.finalUrl).pathname, state: m.state, ms: m.tContentReadyMs });
        }
    }
    const bothStillLoggedIn = steps.every((s) => s.finalPath !== '/login');

    // C: yeni sekme (adres çubuğuna URL yazmak / bağlantıyı noopener ile açmak gibi). GÜV-13 öncesi
    // token sessionStorage'da olduğu için /login'e düşüyordu; artık oturumlu açılır.
    const pageC = await context.newPage();
    await pageC.goto('/products', { waitUntil: 'domcontentloaded' });
    await pageC.waitForURL(/\/login/, { timeout: 10000 }).catch(() => {});
    const newTabPath = new URL(pageC.url()).pathname;
    await pageC.close();

    // D: window.open (opener ile, aynı köken)
    const [pageD] = await Promise.all([
        context.waitForEvent('page'),
        page.evaluate(() => { window.open('/stock-movements', '_blank'); }),
    ]);
    await pageD.waitForLoadState('domcontentloaded');
    const dReady = await waitForPageReady(pageD);
    const windowOpenPath = new URL(pageD.url()).pathname;
    await pageD.close();

    // A'da çıkış → B ne durumda?
    await page.locator('.nav-logout-btn').click();
    await page.waitForURL(/\/login/, { timeout: 15000 });
    const bAfterLogoutA = await gotoAndMeasure(pageB, '/customers');
    const result = {
        duplicateTabInitialState: bReady.state,
        steps,
        bothStillLoggedIn,
        errorsTabA: monitor.since(),
        errorsTabB: monB.since(),
        domEventsB: await readDomEvents(pageB),
        newTabWithoutStoragePath: newTabPath,
        windowOpenPath, windowOpenState: dReady.state,
        tabBAfterLogoutInTabA: { finalPath: new URL(bAfterLogoutA.finalUrl).pathname, state: bAfterLogoutA.state },
        screenshotB: await snap(pageB, 'session-tab-b-after-logout-in-a'),
    };
    mergeResult(RESULT, 'duplicateTabs', result);
    await pageB.close();

    expect(bothStillLoggedIn, 'iki sekme de oturumlu kalmalı').toBe(true);
    expect.soft(result.newTabWithoutStoragePath, 'yeni sekme oturumlu açılmalı').toBe('/products');
    expect.soft(result.tabBAfterLogoutInTabA.finalPath, 'bir sekmede çıkış diğerini de kapatmalı').toBe('/login');
    expect.soft(steps.every((s) => s.state === 'ready'), 'tüm gezinmeler hazır duruma gelmeli').toBe(true);
    expect.soft(result.errorsTabA.consoleErrors.concat(result.errorsTabB.consoleErrors), 'konsol hataları').toEqual([]);
});
