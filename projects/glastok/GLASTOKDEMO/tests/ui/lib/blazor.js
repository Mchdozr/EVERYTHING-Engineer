// Blazor Server'a özgü yardımcılar: sayfa "hazır" tespiti, ölçümlü gezinme, giriş, oturum enjeksiyonu.
// Not: Uygulama InteractiveServer + prerender:false çalışır; HTML boş gelir, içerik SignalR
// devresi (circuit) kurulduktan sonra çizilir ve veri çağrıları SUNUCU tarafında yapılır.
// Bu yüzden "network idle" tek başına içeriğin hazır olduğunu göstermez; asıl ölçüt
// ana içerikte h1'in görünmesi + iskelet/spinner'ların kaybolmasıdır.

import fs from 'node:fs';
import { env } from './env.js';

/** Sayfa durumunu tarayıcıda sınıflandırır. */
const READY_PROBE = () => {
    const q = (s, root = document) => root.querySelector(s);
    const visible = (el) => !!el && el.getClientRects().length > 0
        && getComputedStyle(el).visibility !== 'hidden' && getComputedStyle(el).display !== 'none';
    // blazor.web.js işlenmemiş hata olduğunda #blazor-error-ui'ye satır içi display:block yazar.
    // (Login/EmptyLayout sayfalarında çubuk CSS eksikliği yüzünden zaten görünür olabildiği için
    // computed style değil, Blazor'un satır içi aktivasyonu esas alınır.)
    const eu = q('#blazor-error-ui');
    if (eu && eu.style && eu.style.display === 'block') return 'blazor-error';
    if (location.pathname.toLowerCase().startsWith('/login')) {
        return visible(q('#login-username')) ? 'login' : false;
    }
    const h2s = [...document.querySelectorAll('h2')];
    if (h2s.some((h) => /Sayfa bulunamad/i.test(h.textContent || ''))) return 'not-found';
    if (visible(q('.notfound-page'))) return 'not-found-page';
    if (q('.gs-auth-boot')) return false;
    const root = q('#main-content') || q('#login-form') || document.body;
    const h1 = q('h1', root);
    if (!visible(h1)) return false;
    const busySel = '.gs-skeleton, .gs-skeleton--row, .gs-skeleton--cell, .gs-responsive-table__skeleton, '
        + '.home-kpi--skeleton, [aria-busy="true"]:not(button), .gs-spinner';
    const busy = [...root.querySelectorAll(busySel)].some(visible);
    if (busy) return false;
    return 'ready';
};

/**
 * Sayfanın kullanılabilir hale gelmesini bekler.
 * Dönüş: { state: 'ready'|'login'|'not-found'|'not-found-page'|'blazor-error'|'timeout', ms }
 */
export async function waitForPageReady(page, { timeout = env.pageReadyTimeoutMs } = {}) {
    const start = Date.now();
    let state;
    try {
        const handle = await page.waitForFunction(READY_PROBE, null, { timeout, polling: 100 });
        state = await handle.jsonValue();
    } catch {
        state = 'timeout';
    }
    return { state, ms: Date.now() - start };
}

/**
 * Ölçümlü gezinme: commit → DOMContentLoaded → içerik hazır → network idle.
 * Tüm süreler goto başlangıcından itibaren ms.
 */
export async function gotoAndMeasure(page, url, { readyTimeout = env.pageReadyTimeoutMs } = {}) {
    const t0 = Date.now();
    let commitError = null;
    try {
        await page.goto(url, { waitUntil: 'commit', timeout: 30000 });
    } catch (err) {
        commitError = err.message.split('\n')[0];
    }
    const tCommit = Date.now() - t0;
    const idleP = page.waitForLoadState('networkidle', { timeout: readyTimeout + 10000 })
        .then(() => Date.now() - t0).catch(() => null);
    const dclP = page.waitForLoadState('domcontentloaded', { timeout: 30000 })
        .then(() => Date.now() - t0).catch(() => null);
    const ready = commitError ? { state: 'goto-error', ms: 0 } : await waitForPageReady(page, { timeout: readyTimeout });
    const tReady = Date.now() - t0;
    const [tDcl, tIdle] = await Promise.all([dclP, idleP]);
    return {
        url,
        finalUrl: page.url(),
        state: ready.state,
        commitError,
        tCommitMs: tCommit,
        tDomContentLoadedMs: tDcl,
        tContentReadyMs: ready.state === 'timeout' ? null : tReady,
        tNetworkIdleMs: tIdle,
    };
}

/**
 * Bir input'a değeri, Playwright adım başlığına/rapora DEĞER yazılmadan girer
 * (şifreler için). Blazor InputText 'change' olayıyla bağlanır.
 */
export async function fillSecret(locator, value) {
    await locator.evaluate((el, v) => {
        el.focus();
        el.value = v;
        el.dispatchEvent(new Event('input', { bubbles: true }));
        el.dispatchEvent(new Event('change', { bubbles: true }));
    }, value);
}

/** Login formunu doldurur ve gönderir; yönlendirmeyi BEKLEMEZ. */
export async function submitLoginForm(page, username, password) {
    await page.locator('#login-username').waitFor({ state: 'visible', timeout: 30000 });
    await page.locator('#login-username').fill(username);
    await fillSecret(page.locator('#login-password'), password);
    await page.locator('button.login-shell__submit').click();
}

/** UI üzerinden giriş: /login → form → yönlendirme + kenar çubuğu görünür. */
export async function loginViaUi(page, username, password, { returnUrl } = {}) {
    const q = returnUrl ? `?returnUrl=${encodeURIComponent(returnUrl)}` : '';
    await page.goto(`/login${q}`, { waitUntil: 'domcontentloaded' });
    await submitLoginForm(page, username, password);
    await page.waitForURL((u) => !new URL(u).pathname.toLowerCase().startsWith('/login'), { timeout: 30000 });
    await page.locator('#sidebar').waitFor({ state: 'visible', timeout: 30000 });
}

/**
 * GÜV-13 (BFF): oturum tarayıcı depolamasında değil, HttpOnly çerezde; API token'ı tarayıcıya
 * enjekte edilemez. global-setup çalıştırma başına BİR KEZ arayüzden admin girişi yapıp çerezi
 * dosyaya yazar; burada her context'e eklenir (aynı sunucu oturumu, açık sekmeler gibi paylaşılır;
 * giriş hız sınırına takılmaz). Dosya yoksa bu süreçte bir kez giriş yapılır.
 * Not: Çıkış (logout) testlerinde KULLANMAYIN — çıkış paylaşılan oturumu kapatır.
 */
let adminCookiesPromise = null;

export async function injectSession(context) {
    if (!adminCookiesPromise) {
        adminCookiesPromise = (async () => {
            try {
                return JSON.parse(fs.readFileSync(env.adminCookiesPath, 'utf8'));
            } catch {
                /* global-setup çalışmadı: bu süreçte giriş yapılır */
            }
            const loginContext = await context.browser().newContext({ baseURL: env.uiBaseUrl });
            try {
                await loginViaUi(await loginContext.newPage(), env.adminUsername, env.adminPassword);
                return await loginContext.cookies();
            } finally {
                await loginContext.close();
            }
        })();
        adminCookiesPromise.catch(() => { adminCookiesPromise = null; });
    }
    await context.addCookies(await adminCookiesPromise);
}

/**
 * Sayfadaki sessionStorage anahtarlarını okur (değerleri değil, varlığını raporlamak için).
 * GÜV-13 sonrası oturum burada OLMAMALI; testler token anahtarı olmadığını doğrular.
 */
export async function readSessionStorage(page) {
    return page.evaluate(() => {
        const out = {};
        for (let i = 0; i < sessionStorage.length; i += 1) {
            const k = sessionStorage.key(i);
            out[k] = sessionStorage.getItem(k);
        }
        return out;
    });
}

/** Oturum çerezi (HttpOnly; JS göremez). Bayrakları raporlamak için. */
export async function sessionCookie(context) {
    return (await context.cookies()).find((c) => c.name === 'glastok.session') || null;
}

/** Ana içerik başlığı (h1) metni. */
export async function mainHeading(page) {
    return page.locator('#main-content h1, main h1').first().innerText({ timeout: 5000 }).catch(() => null);
}

/** Kenar çubuğundaki bağlantılar: [{ href, text }] */
export async function sidebarLinks(page) {
    return page.evaluate(() => [...document.querySelectorAll('#sidebar a[href]')]
        .map((a) => ({ href: a.getAttribute('href'), text: (a.innerText || a.getAttribute('aria-label') || '').trim() })));
}

/** SearchableSelect (combobox) içinde arayıp ilk eşleşen seçeneği seçer. */
export async function pickFromSearchableSelect(page, comboboxLocator, term, optionText) {
    await comboboxLocator.click();
    const dropdown = page.locator('.gs-searchable-select__dropdown').last();
    await dropdown.waitFor({ state: 'visible' });
    const input = dropdown.locator('input.gs-searchable-select__input');
    await input.fill(term);
    const option = optionText
        ? dropdown.locator('[role="option"]', { hasText: optionText }).first()
        : dropdown.locator('[role="option"]').first();
    await option.waitFor({ state: 'visible', timeout: 15000 });
    await option.click();
    await dropdown.waitFor({ state: 'detached', timeout: 10000 }).catch(() => {});
}
