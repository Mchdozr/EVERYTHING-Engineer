// 7) Eşzamanlı UI oturumları / Blazor Server kapasitesi.
//    N (E2E_CAPACITY_LEVELS, varsayılan 5,15,30) paralel, oturum açmış browser context'i aynı anda
//    dashboard → ürünler → stok raporu gezer. Her adımın süresi, hatalar/kopmalar (reconnect katmanı,
//    Blazor hatası, konsol hatası, 4xx/5xx) ve Blazor konteyner belleği (docker stats) kaydedilir.
//    Turlar arasında context'ler kapatılır; hata oranı %20'yi (E2E_CAPACITY_MAX_ERROR_RATE) aşarsa durulur.
//
//    NOT: Bu test diğer testlerden farklı olarak çok sayıda context açar; yalnızca izole stack'te çalıştırın.
//    Oturum, UI login adımının yükünü ölçüme katmamak için süreç başına tek arayüz girişiyle alınan
//    oturum çerezinin her context'e eklenmesiyle açılır (GÜV-13).

import { test, expect } from '../lib/fixtures.js';
import { env } from '../lib/env.js';
import { injectSession, gotoAndMeasure } from '../lib/blazor.js';
import { attachPageMonitor, readDomEvents, MONITOR_INIT_SCRIPT } from '../lib/monitor.js';
import { dockerStats, startStatsSampler, blazorCircuitLogCounts } from '../lib/docker.js';
import { mergeResult, writeResult, snap } from '../lib/artifacts.js';

const RESULT = 'capacity';
const STEPS = [
    { name: 'dashboard', url: '/' },
    { name: 'products', url: '/products' },
    { name: 'stockReport', url: '/reports/stock' },
];

function pct(values, p) {
    const v = values.filter((x) => typeof x === 'number').sort((a, b) => a - b);
    if (!v.length) return null;
    const idx = Math.min(v.length - 1, Math.ceil((p / 100) * v.length) - 1);
    return v[Math.max(0, idx)];
}

async function runUser(browser, index, roundN) {
    const ctx = await browser.newContext({ baseURL: env.uiBaseUrl, viewport: { width: 1366, height: 900 }, locale: 'tr-TR' });
    await ctx.addInitScript(MONITOR_INIT_SCRIPT, { trackDenied: false });
    await injectSession(ctx);
    const page = await ctx.newPage();
    const mon = attachPageMonitor(page);
    const steps = [];
    const reconnect = [];
    const blazorErrors = [];
    const errorToasts = [];
    for (const step of STEPS) {
        const m = await gotoAndMeasure(page, step.url, { readyTimeout: 45000 });
        const dom = await readDomEvents(page);
        reconnect.push(...dom.reconnect.map((r) => `${step.name}:${r.className}`));
        blazorErrors.push(...dom.blazorErrors.map((b) => `${step.name}:${b.text}`));
        errorToasts.push(...dom.toasts.filter((t) => t.variant === 'danger' || t.variant === 'warning').map((t) => `${step.name}:${t.text}`));
        steps.push({
            step: step.name, state: m.state, ms: m.tContentReadyMs, dclMs: m.tDomContentLoadedMs,
            finalPath: new URL(m.finalUrl).pathname,
        });
    }
    const errs = mon.since();
    const firstFailure = steps.find((s) => s.state !== 'ready' || s.finalPath === '/login');
    let failShot = null;
    if (firstFailure || blazorErrors.length || reconnect.length) {
        failShot = await snap(page, `capacity-n${roundN}-user${index}`);
    }
    return {
        ctx,
        result: {
            user: index,
            steps,
            reconnect,
            blazorErrors,
            errorToasts,
            consoleErrors: errs.consoleErrors.map((c) => c.text),
            pageErrors: errs.pageErrors.map((p) => p.message),
            badResponses: errs.badResponses.map((r) => `${r.status} ${r.url}`),
            failedRequests: errs.failedRequests.map((r) => `${r.error} ${r.url}`),
            wsOpened: mon.ws.opened,
            failShot,
        },
    };
}

function isErrorUser(r) {
    return r.steps.some((s) => s.state !== 'ready' || s.finalPath === '/login')
        || r.reconnect.length > 0 || r.blazorErrors.length > 0 || r.errorToasts.length > 0
        || r.consoleErrors.length > 0 || r.pageErrors.length > 0 || r.badResponses.length > 0 || r.failedRequests.length > 0;
}

test('Blazor Server kapasitesi: N paralel oturum (dashboard → ürünler → stok raporu)', async ({ browser }) => {
    test.setTimeout(30 * 60 * 1000);
    const rounds = [];
    writeResult(RESULT, { levels: env.capacityLevels, maxErrorRate: env.capacityMaxErrorRate, rounds });

    for (const n of env.capacityLevels) {
        const before = { blazor: dockerStats(env.blazorContainer), api: dockerStats(env.apiContainer) };
        const roundStartIso = new Date().toISOString();
        const sampler = startStatsSampler(env.blazorContainer, 1500);
        const t0 = Date.now();
        const settled = await Promise.allSettled(Array.from({ length: n }, (_, i) => runUser(browser, i + 1, n)));
        const wallMs = Date.now() - t0;
        const duringRun = await sampler.stop();
        const users = settled.map((s, i) => (s.status === 'fulfilled'
            ? s.value
            : { ctx: null, result: { user: i + 1, steps: [], reconnect: [], blazorErrors: [], errorToasts: [], consoleErrors: [], pageErrors: [String(s.reason)], badResponses: [], failedRequests: [] } }));
        // Tüm devreler açıkken (context'ler kapanmadan) bellek
        const peak = { blazor: dockerStats(env.blazorContainer), api: dockerStats(env.apiContainer) };
        await Promise.all(users.map((u) => u.ctx?.close().catch(() => {})));
        await new Promise((r) => setTimeout(r, 15000));
        const afterClose = { blazor: dockerStats(env.blazorContainer), api: dockerStats(env.apiContainer) };
        const circuits = blazorCircuitLogCounts(env.blazorContainer, roundStartIso);

        const results = users.map((u) => u.result);
        const perStep = {};
        for (const step of STEPS) {
            const vals = results.map((r) => r.steps.find((s) => s.step === step.name)).filter(Boolean);
            const ms = vals.filter((v) => v.state === 'ready').map((v) => v.ms);
            perStep[step.name] = {
                ok: ms.length, failed: vals.length - ms.length + (n - vals.length),
                p50: pct(ms, 50), p95: pct(ms, 95), max: ms.length ? Math.max(...ms) : null,
                states: vals.reduce((acc, v) => { acc[v.state] = (acc[v.state] || 0) + 1; return acc; }, {}),
            };
        }
        const errorUsers = results.filter(isErrorUser);
        const round = {
            n,
            wallMs,
            perStep,
            errorUsers: errorUsers.length,
            errorRate: Math.round((errorUsers.length / n) * 1000) / 1000,
            reconnectUsers: results.filter((r) => r.reconnect.length).length,
            blazorErrorUsers: results.filter((r) => r.blazorErrors.length).length,
            consoleErrorSamples: [...new Set(results.flatMap((r) => r.consoleErrors))].slice(0, 5),
            badResponseSamples: [...new Set(results.flatMap((r) => r.badResponses))].slice(0, 5),
            memory: { before, duringRun, peak, afterClose },
            // Sunucu logları (tur başlangıcından itibaren): açılan / bağlantısı düşen / kapanan devreler
            circuits,
            users: results,
        };
        rounds.push(round);
        mergeResult(RESULT, 'rounds', rounds);
        if (round.errorRate > env.capacityMaxErrorRate) {
            mergeResult(RESULT, 'stoppedAt', { n, reason: `hata oranı ${round.errorRate} > ${env.capacityMaxErrorRate}` });
            break;
        }
        // Turlar arası soğuma: bağlantısı kopan devrelerin bırakılması için kısa bekleme
        await new Promise((r) => setTimeout(r, 10000));
    }

    for (const r of rounds) {
        expect.soft(r.errorRate, `N=${r.n}: hata oranı`).toBeLessThanOrEqual(env.capacityMaxErrorRate);
    }
    expect(rounds.length).toBeGreaterThan(0);
});
