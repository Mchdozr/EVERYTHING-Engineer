// Sayfa izleyici: konsol hataları, sayfa (JS) hataları, başarısız ağ istekleri,
// Blazor hata çubuğu (#blazor-error-ui), yeniden bağlanma (reconnect) katmanı ve toast mesajları.

/**
 * Tarayıcı içinde çalışan init script: DOM'u izleyip window.__e2e altına olay kaydeder.
 * - reconnect: #components-reconnect-modal sınıf/görünürlük değişiklikleri
 * - blazorErrors: #blazor-error-ui görünür olduğunda
 * - toasts: .gs-toast (variant + metin)
 */
export const MONITOR_INIT_SCRIPT = (opts) => {
    if (window.__e2e) return;
    const trackDenied = !opts || opts.trackDenied !== false;
    const S = (window.__e2e = { reconnect: [], blazorErrors: [], toasts: [], deniedFlashes: [], lastReconnectKey: '' });
    const now = () => Math.round(performance.now());
    const seenToasts = new WeakSet();
    let errorShown = false;
    // "Yetkiniz yok" türü metinler (yetkili kullanıcıda kısa süreli görünmesi = flaş/glitch)
    const DENIED_RE = /yetkiniz yok|yetkiniz bulunmam|Eri[sş]im Engellendi|yetkisi gerekiyor|Beklenmeyen bir hata/i;
    let lastDenied = '';
    const scan = () => {
        try {
            const main = trackDenied ? document.getElementById('main-content') : null;
            if (main) {
                const txt = main.innerText || '';
                const hit = DENIED_RE.exec(txt);
                const snippet = hit ? txt.slice(Math.max(0, hit.index - 40), hit.index + 60).replace(/\s+/g, ' ') : '';
                if (snippet !== lastDenied) {
                    lastDenied = snippet;
                    S.deniedFlashes.push({ t: now(), shown: !!hit, text: snippet, path: location.pathname });
                }
            }
            const rm = document.getElementById('components-reconnect-modal');
            if (rm) {
                const display = getComputedStyle(rm).display;
                const key = `${rm.className}|${display}`;
                if (key !== S.lastReconnectKey) {
                    S.lastReconnectKey = key;
                    S.reconnect.push({ t: now(), className: String(rm.className), display, text: (rm.innerText || '').trim().slice(0, 200) });
                }
            }
            const eu = document.getElementById('blazor-error-ui');
            if (eu) {
                // Blazor, işlenmemiş hata durumunda satır içi style.display='block' yazar.
                const shown = !!eu.style && eu.style.display === 'block';
                if (shown && !errorShown) {
                    S.blazorErrors.push({ t: now(), text: (eu.innerText || '').trim().slice(0, 200), path: location.pathname });
                }
                errorShown = shown;
            }
            document.querySelectorAll('.gs-toast').forEach((el) => {
                if (seenToasts.has(el)) return;
                seenToasts.add(el);
                const m = /gs-toast--(\w+)/.exec(el.className || '');
                const msg = el.querySelector('.gs-toast__message');
                S.toasts.push({ t: now(), variant: m ? m[1] : 'unknown', text: ((msg || el).innerText || '').trim().slice(0, 300), path: location.pathname });
            });
        } catch {
            /* izleme testi bozmamalı */
        }
    };
    const start = () => {
        scan();
        new MutationObserver(scan).observe(document.documentElement, {
            subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['class', 'style'],
        });
    };
    if (document.documentElement) start();
    else document.addEventListener('DOMContentLoaded', start);
};

const NOISE_CONSOLE = [
    /Autofocus processing was blocked/i,
    /Download the React DevTools/i,
];

/**
 * Node tarafı dinleyiciler. Dönen nesne üzerinde .mark() ile anlık indeks alınır,
 * .since(mark) ile o andan sonraki olaylar alınır (sayfa/adım bazlı raporlama için).
 */
export function attachPageMonitor(page, { label = '' } = {}) {
    const m = {
        label,
        console: [], // {type,text,url}
        pageErrors: [], // {message,url}
        badResponses: [], // {status,url,method,page}
        failedRequests: [], // {error,url,method,page}
        aborted: [], // net::ERR_ABORTED (gezinme sırasında iptal) — hata sayılmaz
        ws: { opened: 0, closed: 0, errors: 0 },
    };
    page.on('console', (msg) => {
        const type = msg.type();
        if (type !== 'error' && type !== 'warning') return;
        const text = msg.text();
        if (NOISE_CONSOLE.some((re) => re.test(text))) return;
        m.console.push({ type, text: text.slice(0, 500), url: page.url() });
    });
    page.on('pageerror', (err) => m.pageErrors.push({ message: String(err.message).slice(0, 500), url: page.url() }));
    page.on('response', (res) => {
        if (res.status() >= 400) {
            m.badResponses.push({ status: res.status(), url: res.url(), method: res.request().method(), page: page.url() });
        }
    });
    page.on('requestfailed', (req) => {
        const error = req.failure()?.errorText || 'unknown';
        const rec = { error, url: req.url(), method: req.method(), page: page.url() };
        if (/ERR_ABORTED/i.test(error)) m.aborted.push(rec);
        else m.failedRequests.push(rec);
    });
    page.on('websocket', (ws) => {
        m.ws.opened += 1;
        ws.on('close', () => { m.ws.closed += 1; });
        ws.on('socketerror', () => { m.ws.errors += 1; });
    });
    m.mark = () => ({
        console: m.console.length,
        pageErrors: m.pageErrors.length,
        badResponses: m.badResponses.length,
        failedRequests: m.failedRequests.length,
        aborted: m.aborted.length,
    });
    m.since = (mark = { console: 0, pageErrors: 0, badResponses: 0, failedRequests: 0, aborted: 0 }) => ({
        consoleErrors: m.console.slice(mark.console).filter((c) => c.type === 'error'),
        consoleWarnings: m.console.slice(mark.console).filter((c) => c.type === 'warning'),
        pageErrors: m.pageErrors.slice(mark.pageErrors),
        badResponses: m.badResponses.slice(mark.badResponses),
        failedRequests: m.failedRequests.slice(mark.failedRequests),
        aborted: m.aborted.slice(mark.aborted),
    });
    return m;
}

/** window.__e2e durumunu okur (init script yoksa boş döner). */
export async function readDomEvents(page) {
    try {
        return await page.evaluate(() => {
            const s = window.__e2e || { reconnect: [], blazorErrors: [], toasts: [], deniedFlashes: [] };
            return { reconnect: s.reconnect, blazorErrors: s.blazorErrors, toasts: s.toasts, deniedFlashes: s.deniedFlashes };
        });
    } catch {
        return { reconnect: [], blazorErrors: [], toasts: [], deniedFlashes: [] };
    }
}

/**
 * #blazor-error-ui durumu:
 *  - activated: Blazor işlenmemiş hata nedeniyle çubuğu açtı (satır içi display:block)
 *  - rendered:  çubuk hata olmadan da layout'ta görünür halde (CSS eksikliği)
 */
export async function errorBarState(page) {
    return page.evaluate(() => {
        const eu = document.getElementById('blazor-error-ui');
        if (!eu) return { present: false, activated: false, rendered: false };
        const cs = getComputedStyle(eu);
        const r = eu.getBoundingClientRect();
        return {
            present: true,
            activated: eu.style.display === 'block',
            rendered: cs.display !== 'none' && r.height > 0,
            position: cs.position,
            top: Math.round(r.top + window.scrollY),
            text: (eu.innerText || '').trim().slice(0, 120),
        };
    }).catch(() => ({ present: false, activated: false, rendered: false }));
}

/** #blazor-error-ui Blazor tarafından açıldı mı (işlenmemiş devre hatası)? */
export async function blazorErrorVisible(page) {
    return (await errorBarState(page)).activated;
}

/** Yeniden bağlanma katmanı (reconnect) şu an görünür mü? */
export async function reconnectVisible(page) {
    return page.evaluate(() => {
        const rm = document.getElementById('components-reconnect-modal');
        return !!rm && getComputedStyle(rm).display !== 'none'
            && /components-reconnect-(show|failed|rejected)/.test(rm.className || '');
    }).catch(() => false);
}

/** Şu an DOM'da görünen toast'lar. */
export async function visibleToasts(page) {
    return page.evaluate(() => [...document.querySelectorAll('.gs-toast')].map((el) => ({
        variant: (/gs-toast--(\w+)/.exec(el.className || '') || [])[1] || 'unknown',
        text: ((el.querySelector('.gs-toast__message') || el).innerText || '').trim(),
    }))).catch(() => []);
}
