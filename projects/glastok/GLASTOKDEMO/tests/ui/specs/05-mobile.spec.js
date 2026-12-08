// 5) Mobil görünüm (375x812, iPhone benzeri): login, dashboard, ürün listesi, hızlı satış.
//    Yatay kaydırma, taşan/kesilen elemanlar, sabit çubukların örttüğü kontroller, tablolar kaydedilir.

import { test, expect } from '../lib/fixtures.js';
import { env } from '../lib/env.js';
import { injectSession, loginViaUi, waitForPageReady, pickFromSearchableSelect } from '../lib/blazor.js';
import { errorBarState } from '../lib/monitor.js';
import { auditLayout, auditLayoutAtBottom } from '../lib/layout.js';
import { snap, mergeResult } from '../lib/artifacts.js';

const RESULT = 'mobile';

test.use({
    viewport: { width: 375, height: 812 },
    deviceScaleFactor: 3,
    isMobile: true,
    hasTouch: true,
    userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1',
});

async function record(page, name) {
    const viewportShot = await snap(page, `mobile-${name}`); // kaydırmadan önce
    const top = await auditLayout(page, { mode: 'top' });
    const bottom = await auditLayoutAtBottom(page, { restore: false });
    const bottomShot = await snap(page, `mobile-${name}-bottom`); // sayfa sonuna kaydırılmış halde
    await page.evaluate(() => document.scrollingElement.scrollTo({ top: 0, behavior: 'instant' }));
    const shots = {
        viewport: viewportShot,
        bottom: bottomShot,
        fullPage: await snap(page, `mobile-${name}-full`, { fullPage: true }),
    };
    const bar = await errorBarState(page);
    const row = { ...top, coveredByFixedAtTop: top.coveredByFixed, coveredByFixedAtBottom: bottom.coveredByFixed, errorBar: bar, shots };
    mergeResult(RESULT, name, row);
    return row;
}

function softLayoutExpectations(row, name) {
    expect.soft(row.horizontalScroll, `${name}: yatay kaydırma olmamalı (scrollWidth=${row.documentScrollWidth})`).toBe(false);
    expect.soft(row.overflowingElements, `${name}: görünüm alanından taşan eleman`).toEqual([]);
    expect.soft(row.coveredByFixedAtTop, `${name}: üst sabit çubuk altında kalan kontrol`).toEqual([]);
    expect.soft(row.coveredByFixedAtBottom, `${name}: alt sabit çubuk altında kalan kontrol`).toEqual([]);
}

test('mobil: login ve dashboard', async ({ page }) => {
    await page.goto('/login');
    await waitForPageReady(page);
    const login = await record(page, 'login');
    softLayoutExpectations(login, 'login');
    expect.soft(login.errorBar.rendered, 'login: hata çubuğu ("Beklenmeyen bir hata oluştu") görünmemeli').toBe(false);

    await loginViaUi(page, env.adminUsername, env.adminPassword);
    await waitForPageReady(page);
    const dash = await record(page, 'dashboard');
    softLayoutExpectations(dash, 'dashboard');
});

test('mobil: ürün listesi', async ({ page, context }) => {
    await injectSession(context);
    await page.goto('/products');
    const ready = await waitForPageReady(page);
    expect(ready.state).toBe('ready');
    const usesCards = await page.locator('.gs-responsive-table__mobile').isVisible().catch(() => false);
    const row = await record(page, 'products');
    mergeResult(RESULT, 'products_mode', { usesMobileCards: usesCards });
    softLayoutExpectations(row, 'products');
    expect.soft(usesCards, 'ürünler mobilde kart görünümüne geçmeli').toBe(true);
});

test('mobil: hızlı satış (sepete ürün ekleme + alt çubuk)', async ({ page, context }) => {
    await injectSession(context);
    await page.goto('/quick-sale');
    await waitForPageReady(page);
    const empty = await record(page, 'quick-sale-empty');
    softLayoutExpectations(empty, 'quick-sale-empty');

    // Sepete bir ürün ekle (arama ile; tohum veriden herhangi bir LDR- ürünü)
    await pickFromSearchableSelect(page, page.locator('.qs-product-search [role="combobox"]'), 'LDR', 'LDR');
    await page.waitForTimeout(500);
    const filled = await record(page, 'quick-sale-cart');
    const mobileBar = page.locator('.qs-mobile-bar');
    const barInfo = {
        mobileBarVisible: await mobileBar.isVisible().catch(() => false),
        ctaEnabled: await page.locator('.qs-mobile-bar__cta').isEnabled().catch(() => null),
        desktopSummaryVisible: await page.locator('.qs-summary--desktop').isVisible().catch(() => false),
    };
    mergeResult(RESULT, 'quick-sale-bar', barInfo);
    softLayoutExpectations(filled, 'quick-sale-cart');
    expect.soft(barInfo.mobileBarVisible, 'mobil alt çubuk (toplam + Satışı Tamamla) görünmeli').toBe(true);
});

test('mobil: hamburger menü açılır, bağlantı ile gezinilir', async ({ page, context }) => {
    await injectSession(context);
    await page.goto('/');
    await waitForPageReady(page);
    const toggle = page.locator('#menu-toggle');
    await expect(toggle).toBeVisible();
    await toggle.click();
    const link = page.locator('#sidebar a[href="/products"]');
    await expect(link).toBeVisible();
    await page.waitForTimeout(600); // açılma animasyonu (0.3 sn)
    const drawerShot = await snap(page, 'mobile-drawer-open');
    // Bağlantının merkezine gerçekten hangi eleman denk geliyor? (dokunmayı kim alır)
    const hit = await link.evaluate((a) => {
        const r = a.getBoundingClientRect();
        const x = r.left + r.width / 2;
        const y = r.top + r.height / 2;
        const top = document.elementFromPoint(x, y);
        const d = (el) => (el ? `${el.tagName.toLowerCase()}${el.id ? `#${el.id}` : ''}.${String(el.className).trim().split(/\s+/).join('.')}` : null);
        const z = (el) => (el ? getComputedStyle(el).zIndex : null);
        return {
            x, y, elementAtPoint: d(top), linkReceivesTap: a.contains(top),
            sidebarZ: z(document.getElementById('sidebar')), backdropZ: z(document.getElementById('sidebar-backdrop')),
        };
    });
    // Gerçek kullanıcı gibi koordinata dokun
    await page.touchscreen.tap(hit.x, hit.y);
    await page.waitForTimeout(2500);
    const pathAfterTap = new URL(page.url()).pathname;
    const drawerOpenAfterTap = await page.locator('#sidebar.gs-sidebar--open').count() > 0;
    mergeResult(RESULT, 'drawer', { drawerShot, ...hit, pathAfterTap, drawerOpenAfterTap });
    expect.soft(hit.linkReceivesTap, `çekmecedeki bağlantıya dokunma ${hit.elementAtPoint} tarafından yutuluyor (sidebar z=${hit.sidebarZ}, backdrop z=${hit.backdropZ})`).toBe(true);
    expect(pathAfterTap, 'çekmecede ÜRÜNLER bağlantısına dokunmak /products sayfasına götürmeli').toBe('/products');
});
