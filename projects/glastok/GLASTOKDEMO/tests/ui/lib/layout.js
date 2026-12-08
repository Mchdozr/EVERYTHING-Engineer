// Mobil yerleşim denetimi: yatay kaydırma, görünüm alanından taşan elemanlar, kesilen metin,
// sabit (fixed) çubukların altında kalan etkileşimli elemanlar, küçük dokunma hedefleri, tablolar.

export async function auditLayout(page, { mode = 'top' } = {}) {
    // Mobil öykünmede (isMobile) içerik cihaz genişliğinden geniş olursa tarayıcı sayfayı
    // uzaklaştırır ve window.innerWidth büyür; bu yüzden karşılaştırma yapılandırılmış
    // viewport genişliğiyle yapılır.
    const configured = page.viewportSize() || { width: 375, height: 812 };
    return page.evaluate(({ expectedWidth, expectedHeight, mode }) => {
        const vw = expectedWidth;
        const vh = Math.min(window.innerHeight, expectedHeight);
        const doc = document.documentElement;
        const visible = (el) => {
            const r = el.getBoundingClientRect();
            if (r.width === 0 || r.height === 0) return false;
            const cs = getComputedStyle(el);
            return cs.visibility !== 'hidden' && cs.display !== 'none' && Number(cs.opacity) > 0;
        };
        const describe = (el) => {
            const id = el.id ? `#${el.id}` : '';
            const cls = (typeof el.className === 'string' && el.className.trim())
                ? `.${el.className.trim().split(/\s+/).slice(0, 2).join('.')}` : '';
            const text = (el.innerText || el.value || el.getAttribute('aria-label') || '').trim().replace(/\s+/g, ' ').slice(0, 40);
            return `${el.tagName.toLowerCase()}${id}${cls}${text ? ` "${text}"` : ''}`;
        };
        const clippedByAncestor = (el) => {
            for (let p = el.parentElement; p && p !== document.body; p = p.parentElement) {
                const pcs = getComputedStyle(p);
                if (/(hidden|auto|scroll|clip)/.test(pcs.overflowX)) {
                    const pr = p.getBoundingClientRect();
                    if (pr.right <= vw + 1 && pr.left >= -1) return true;
                }
            }
            return false;
        };

        // 1) Görünüm alanından taşan (yatay kaydırmaya yol açan) elemanlar
        const overflowing = [];
        for (const el of document.querySelectorAll('body *')) {
            if (!visible(el)) continue;
            const r = el.getBoundingClientRect();
            if (r.right <= 0 || r.left >= vw) continue; // tamamen ekran dışı (kapalı çekmece vb.)
            if ((r.right > vw + 1 || r.left < -1) && !clippedByAncestor(el)) {
                overflowing.push({ el: describe(el), left: Math.round(r.left), right: Math.round(r.right), width: Math.round(r.width) });
            }
        }
        // En dıştaki taşanları raporla (çocuklarını değil)
        const outer = overflowing.filter((o, i) => !overflowing.slice(0, i).some((p) => p.width >= o.width && p.right >= o.right));

        // 2) Kesilen metin (overflow hidden + scrollWidth > clientWidth, ellipsis değil)
        const cutOff = [];
        for (const el of document.querySelectorAll('#main-content *, .gs-topbar *, .login-shell *')) {
            if (!visible(el) || (el.children.length > 0 && el.tagName !== 'INPUT')) continue;
            if (el.clientWidth <= 2) continue; // görsel olarak gizli (visually-hidden) öğeler
            const cs = getComputedStyle(el);
            const isInput = el.tagName === 'INPUT' && /^(text|number|search|email|tel)?$/.test(el.type || '');
            const overflowCut = /(hidden|clip)/.test(cs.overflowX) && cs.textOverflow !== 'ellipsis';
            if ((isInput || overflowCut) && el.scrollWidth > el.clientWidth + 2) {
                cutOff.push({ el: describe(el), scrollWidth: el.scrollWidth, clientWidth: el.clientWidth });
            }
        }

        // 3) Sabit/yapışkan çubukların kalıcı olarak örttüğü etkileşimli elemanlar:
        //    mode=top    → sayfa başında, üste sabitlenmiş çubuklar (yukarı kaydırarak açılamaz)
        //    mode=bottom → sayfa sonunda, alta sabitlenmiş çubuklar (aşağı kaydırarak açılamaz)
        const innerH = window.innerHeight;
        const fixed = [...document.querySelectorAll('body *')].filter((el) => {
            if (!visible(el)) return false;
            const p = getComputedStyle(el).position;
            if (p !== 'fixed' && p !== 'sticky') return false;
            const r = el.getBoundingClientRect();
            if (mode === 'top') return r.top <= 2 && r.bottom < innerH * 0.5;
            return r.bottom >= innerH - 2 && r.top > innerH * 0.5;
        });
        const interactive = [...document.querySelectorAll('#main-content button, #main-content a[href], #main-content input, #main-content select, #main-content textarea, #main-content [role="combobox"]')]
            .filter(visible);
        const covered = [];
        for (const f of fixed) {
            const fr = f.getBoundingClientRect();
            if (fr.width * fr.height < 200) continue;
            for (const e of interactive) {
                if (f.contains(e) || e.contains(f)) continue;
                const er = e.getBoundingClientRect();
                const ix = Math.max(0, Math.min(fr.right, er.right) - Math.max(fr.left, er.left));
                const iy = Math.max(0, Math.min(fr.bottom, er.bottom) - Math.max(fr.top, er.top));
                if (ix * iy > 0.5 * er.width * er.height && er.top >= 0 && er.bottom <= innerH) {
                    covered.push({ element: describe(e), coveredBy: describe(f) });
                }
            }
        }

        // 4) Küçük dokunma hedefleri (< 24x24 CSS px, WCAG 2.5.8 alt sınırı)
        const smallTargets = interactive.filter((e) => {
            const r = e.getBoundingClientRect();
            return (r.width < 24 || r.height < 24) && e.tagName !== 'INPUT';
        }).map((e) => {
            const r = e.getBoundingClientRect();
            return `${describe(e)} (${Math.round(r.width)}x${Math.round(r.height)})`;
        });

        // 5) Tablolar: kapsayıcısından geniş tablo (yatay kaydırma gerektiren)
        const tables = [...document.querySelectorAll('#main-content table')].filter(visible).map((t) => {
            const r = t.getBoundingClientRect();
            const container = t.parentElement;
            return {
                table: describe(t).slice(0, 60),
                tableWidth: Math.round(r.width),
                containerWidth: container ? container.clientWidth : null,
                needsHorizontalScroll: r.width > vw + 1 || (container && container.scrollWidth > container.clientWidth + 1),
                columns: t.querySelectorAll('thead th').length,
            };
        });

        return {
            viewport: { width: vw, height: vh },
            layoutViewportWidth: window.innerWidth,
            zoomedOutBecauseOfOverflow: window.innerWidth > vw + 1,
            documentScrollWidth: doc.scrollWidth,
            horizontalScroll: doc.scrollWidth > vw + 1,
            overflowingElements: outer.slice(0, 12),
            overflowingCount: overflowing.length,
            cutOffText: cutOff.slice(0, 12),
            coveredByFixed: covered.slice(0, 12),
            smallTouchTargets: smallTargets.slice(0, 15),
            smallTouchTargetCount: smallTargets.length,
            tables,
        };
    }, { expectedWidth: configured.width, expectedHeight: configured.height, mode });
}

/** Sayfayı sona kaydırıp denetler (sabit alt çubukların içeriği örtüp örtmediğini görmek için). */
export async function auditLayoutAtBottom(page, { restore = true } = {}) {
    // html { scroll-behavior: smooth } olduğu için 'instant' kullanılır.
    await page.evaluate(() => {
        document.scrollingElement.scrollTo({ top: 1e7, behavior: 'instant' });
        const main = document.getElementById('main-content');
        if (main) main.scrollTo({ top: 1e7, behavior: 'instant' });
    });
    await page.waitForTimeout(300);
    const res = await auditLayout(page, { mode: 'bottom' });
    if (!restore) return res;
    await page.evaluate(() => {
        document.scrollingElement.scrollTo({ top: 0, behavior: 'instant' });
        const main = document.getElementById('main-content');
        if (main) main.scrollTo({ top: 0, behavior: 'instant' });
    });
    await page.waitForTimeout(200);
    return res;
}
