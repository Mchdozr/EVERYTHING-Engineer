// 2) Sayfa duman testi (admin): @page direktiflerinden keşfedilen her rota ziyaret edilir.
//    Her sayfa için: yükleme süreleri (commit/DCL/içerik hazır/network idle), konsol hataları,
//    4xx/5xx yanıtlar, ağ hataları, Blazor hata çubuğu, hata/uyarı toast'ları, NotFound durumu.
//    Ayrıca kenar çubuğu bağlantılarının hepsinin çözümlendiği (NotFound olmadığı) doğrulanır.

import { test, expect } from '../lib/fixtures.js';
import { adminToken } from '../lib/api.js';
import { injectSession, gotoAndMeasure, mainHeading, waitForPageReady, sidebarLinks } from '../lib/blazor.js';
import { readDomEvents, errorBarState } from '../lib/monitor.js';
import { discoverRouteTemplates, resolveRouteIds, expandTemplate, SETTINGS_SECTIONS } from '../lib/routes.js';
import { snap, mergeResult, writeResult } from '../lib/artifacts.js';

const RESULT = 'page-smoke';
const PUBLIC_ROUTES = new Set(['/login', '/forgot-password', '/Error', '/not-found']);

const entries = [];
for (const { template, file } of discoverRouteTemplates()) {
    if (template.includes('{Section}')) {
        for (const s of SETTINGS_SECTIONS) entries.push({ template, file, url: template.replace('{Section}', s) });
    } else {
        entries.push({ template, file, url: template.includes('{') ? null : template });
    }
}
writeResult('route-inventory', entries);

let ids = null;
test.beforeAll(async () => {
    ids = await resolveRouteIds(await adminToken());
    mergeResult(RESULT, '_ids', ids);
});

function summarize(errs, dom) {
    return {
        consoleErrors: errs.consoleErrors.map((c) => c.text),
        pageErrors: errs.pageErrors.map((e) => e.message),
        badResponses: errs.badResponses.map((r) => `${r.status} ${r.method} ${r.url}`),
        failedRequests: errs.failedRequests.map((r) => `${r.error} ${r.method} ${r.url}`),
        errorToasts: dom.toasts.filter((t) => t.variant === 'danger' || t.variant === 'warning').map((t) => `[${t.variant}] ${t.text}`),
        otherToasts: dom.toasts.filter((t) => t.variant !== 'danger' && t.variant !== 'warning').map((t) => `[${t.variant}] ${t.text}`),
        blazorErrors: dom.blazorErrors.map((b) => b.text),
        reconnectEvents: dom.reconnect.map((r) => r.className),
        // Yetkili kullanıcıda "yetkiniz yok" metni kısa süre görünüp kaybolduysa (flaş)
        deniedFlash: (() => {
            const shown = (dom.deniedFlashes || []).filter((d) => d.shown);
            const last = (dom.deniedFlashes || []).at(-1);
            if (!shown.length) return null;
            return { firstMs: shown[0].t, text: shown[0].text, stillVisibleAtEnd: !!last?.shown,
                visibleForMs: last && !last.shown ? last.t - shown[0].t : null };
        })(),
    };
}

for (const entry of entries) {
    const title = entry.url ?? entry.template;
    test(`sayfa yüklenir: ${title}`, async ({ page, context, monitor }) => {
        const isPublic = PUBLIC_ROUTES.has(entry.template);
        if (!isPublic) await injectSession(context);
        const url = entry.url ?? expandTemplate(entry.template, ids)[0];
        test.skip(!url, `Gerçek kayıt bulunamadı: ${entry.template}`);

        // Soğuk yükleme (yeni context: tarayıcı önbelleği boş)
        const mark = monitor.mark();
        const cold = await gotoAndMeasure(page, url);
        await page.waitForTimeout(1200); // geç gelen toast/hata için
        const coldDom = await readDomEvents(page);
        const bar = await errorBarState(page);
        const heading = await mainHeading(page);
        const coldErrs = summarize(monitor.since(mark), coldDom);
        const screenshot = await snap(page, `smoke-${url}`);

        // Sıcak yükleme (aynı context, önbellek dolu — uygulama içi gezinmeye yakın; enhanced nav kapalı)
        const mark2 = monitor.mark();
        const warm = await gotoAndMeasure(page, url);
        await page.waitForTimeout(600);
        const warmErrs = summarize(monitor.since(mark2), await readDomEvents(page));

        const row = {
            template: entry.template,
            source: entry.file,
            url,
            asAdmin: !isPublic,
            heading,
            cold,
            warm: { state: warm.state, tContentReadyMs: warm.tContentReadyMs, tNetworkIdleMs: warm.tNetworkIdleMs, finalUrl: warm.finalUrl },
            errorBar: bar,
            ...coldErrs,
            warmErrors: warmErrs,
            screenshot,
        };
        mergeResult(RESULT, url, row);

        const finalPath = new URL(cold.finalUrl).pathname;
        if (entry.template === '/not-found') {
            // GÜV-13 öncesi oturumsuz ziyaretçi bu sayfa yerine girişe atılıyordu (JS önyükleme yönlendirmesi).
            expect.soft(cold.state, '/not-found herkese açık NotFound sayfasını göstermeli').toBe('not-found-page');
        } else {
            expect.soft(['ready', 'login'].includes(cold.state), `içerik hazır olmalı (durum: ${cold.state})`).toBe(true);
            expect.soft(cold.state, 'NotFound görünmemeli').not.toMatch(/not-found/);
        }
        if (!isPublic) expect.soft(finalPath, 'admin login sayfasına atılmamalı').not.toBe('/login');
        expect.soft(coldErrs.blazorErrors, 'Blazor işlenmemiş hata').toEqual([]);
        expect.soft(coldErrs.pageErrors, 'JS sayfa hatası').toEqual([]);
        expect.soft(coldErrs.consoleErrors, 'konsol hatası').toEqual([]);
        expect.soft(coldErrs.badResponses, '4xx/5xx yanıt').toEqual([]);
        expect.soft(coldErrs.failedRequests, 'başarısız ağ isteği').toEqual([]);
        expect.soft(coldErrs.errorToasts, 'hata/uyarı toast').toEqual([]);
        expect.soft(warmErrs.consoleErrors.concat(warmErrs.errorToasts, warmErrs.blazorErrors), 'ikinci yüklemede hata').toEqual([]);
        if (!isPublic) {
            expect.soft(coldErrs.deniedFlash, 'admin için "yetkiniz yok" metni (geçici bile olsa) görünmemeli').toBeNull();
        }
    });
}

test('kenar çubuğundaki tüm bağlantılar çözümlenir (NotFound yok)', async ({ page, context, monitor }) => {
    await injectSession(context);
    await page.goto('/', { waitUntil: 'domcontentloaded' });
    await waitForPageReady(page);
    await page.locator('#sidebar a[href="/products"]').waitFor({ state: 'visible' });
    const links = await sidebarLinks(page);
    const unique = [...new Map(links.map((l) => [l.href, l])).values()];
    const rows = [];
    for (const link of unique) {
        const mark = monitor.mark();
        const m = await gotoAndMeasure(page, link.href);
        const heading = await mainHeading(page);
        const errs = monitor.since(mark);
        rows.push({
            href: link.href, text: link.text, state: m.state, finalUrl: m.finalUrl, heading,
            tContentReadyMs: m.tContentReadyMs,
            consoleErrors: errs.consoleErrors.length, badResponses: errs.badResponses.map((r) => `${r.status} ${r.url}`),
        });
        expect.soft(m.state, `${link.href} (${link.text}) NotFound olmamalı`).not.toMatch(/not-found/);
        expect.soft(m.state, `${link.href} (${link.text}) içerik hazır olmalı`).toBe('ready');
    }
    mergeResult(RESULT, '_sidebar', rows);
    expect(unique.length).toBeGreaterThan(5);
});

test('bilinmeyen rota kullanıcı dostu NotFound gösterir', async ({ page, context }) => {
    await injectSession(context);
    const rows = [];
    for (const url of ['/ui-e2e-bu-sayfa-yok', '/products/edit/abc', '/invoices/999999999']) {
        const resp = await page.goto(url, { waitUntil: 'domcontentloaded' });
        const status = resp ? resp.status() : null;
        const ready = await waitForPageReady(page, { timeout: 8000 });
        const bodyText = (await page.locator('body').innerText().catch(() => '')).trim();
        rows.push({
            url, httpStatus: status, state: ready.state, bodyTextLength: bodyText.length,
            bodyTextSample: bodyText.slice(0, 160), screenshot: await snap(page, `smoke-unknown-${url}`),
        });
    }
    mergeResult(RESULT, '_unknownRoutes', rows);
    for (const r of rows) {
        expect.soft(r.bodyTextLength, `${r.url}: boş beyaz sayfa yerine NotFound içeriği gösterilmeli (HTTP ${r.httpStatus})`).toBeGreaterThan(0);
    }
});
