// 4) Rol tabanlı arayüz: Sales ve Warehouse rolleriyle (UserPermissionsTemplates şablonları)
//    kullanıcı oluşturulur (POST /api/users), UI'dan giriş yapılır; kenar çubuğu, sayfa butonları
//    ve admin'e özel URL'lere doğrudan erişimin nasıl engellendiği kaydedilir.

import { test, expect } from '../lib/fixtures.js';
import { env, runId } from '../lib/env.js';
import { adminToken, createUser, apiLogin, apiRequest, PERMISSION_TEMPLATES } from '../lib/api.js';
import { loginViaUi, waitForPageReady, gotoAndMeasure, sidebarLinks, mainHeading } from '../lib/blazor.js';
import { readDomEvents, errorBarState } from '../lib/monitor.js';
import { snap, mergeResult } from '../lib/artifacts.js';

const RESULT = 'roles';
const USERS = {
    Sales: { username: `ui-e2e-sales-${runId.toLowerCase()}`, password: env.userPassword },
    Warehouse: { username: `ui-e2e-wh-${runId.toLowerCase()}`, password: env.userPassword },
};

const LIST_PAGES = ['/', '/products', '/categories', '/warehouses', '/customers', '/sales-orders', '/invoices',
    '/stock-movements', '/quick-sale', '/reports/stock'];

const RESTRICTED_URLS = ['/admin/users', '/admin/activity-log', '/admin/import', '/admin/product-file-import',
    '/settings/company', '/settings/general', '/settings/menu', '/settings/telegram', '/company-profile',
    '/reports/advanced', '/einvoice', '/products/new', '/categories/new', '/warehouses/new', '/customers/new',
    '/stock-movements/new', '/sales-orders/new', '/invoices/new', '/quick-sale', '/customers', '/invoices'];

const DENIED_RE = /yetkiniz yok|yetkiniz bulunmam|Eri[sş]im Engellendi|yetkisi gerekiyor|notAuthorized|Beklenmeyen bir hata/i;

const ACTION_CLASSES = [
    ['edit', /düzenle|edit/i], ['delete', /\bsil\b|delete/i], ['confirm', /^onayla$/i], ['cancel', /[iİ]ptal/i],
    ['invoice', /faturala/i], ['issue', /kes\b/i], ['pdf', /pdf/i], ['view', /görüntüle|detay|view|stoğ|stok/i],
];

/** Sayfadaki "yeni" butonu, satır aksiyonları, satır sayısı ve yetki mesajı. */
async function probeCapabilities(page) {
    return page.evaluate(([actionClasses, deniedSrc]) => {
        const main = document.getElementById('main-content') || document.body;
        const vis = (el) => !!el && el.getClientRects().length > 0;
        const headerButtons = [...main.querySelectorAll('.gs-page-shell__actions button')].filter(vis);
        const newBtn = [...main.querySelectorAll('button[data-shortcut="new"]')].find(vis)
            || headerButtons.find((b) => /yen[iİı]|ekle|new/i.test(b.innerText || ''));
        const rowButtons = [...main.querySelectorAll('table.gs-table tbody button')].filter(vis);
        const labels = new Set();
        for (const b of rowButtons) {
            const label = `${b.getAttribute('title') || ''} ${b.getAttribute('aria-label') || ''} ${b.innerText || ''}`.trim();
            const cls = actionClasses.find(([, src]) => new RegExp(src, 'i').test(label));
            labels.add(cls ? cls[0] : label.slice(0, 30));
        }
        const text = main.innerText || '';
        const denied = new RegExp(deniedSrc, 'i').exec(text);
        return {
            newButton: newBtn ? newBtn.innerText.trim() : null,
            headerActions: headerButtons.map((b) => (b.innerText || b.getAttribute('aria-label') || '').trim()),
            rowActions: [...labels].sort(),
            rows: main.querySelectorAll('table.gs-table tbody tr').length,
            deniedMessage: denied ? text.slice(Math.max(0, denied.index - 30), denied.index + 60).replace(/\s+/g, ' ').trim() : null,
            formInputs: [...main.querySelectorAll('form input, form select, form textarea')].filter(vis).length,
        };
    }, [ACTION_CLASSES.map(([k, re]) => [k, re.source]), DENIED_RE.source]);
}

test.beforeAll(async () => {
    const token = await adminToken();
    for (const [role, u] of Object.entries(USERS)) {
        await createUser(token, { username: u.username, role, password: u.password, permissions: PERMISSION_TEMPLATES[role] });
    }
});

for (const role of Object.keys(USERS)) {
    test(`${role} rolü: kenar çubuğu, sayfa butonları ve admin URL'lerine doğrudan erişim`, async ({ page, monitor }) => {
        test.setTimeout(300_000);
        const u = USERS[role];
        const perms = PERMISSION_TEMPLATES[role];
        await loginViaUi(page, u.username, u.password);
        await waitForPageReady(page);
        await page.locator('#sidebar-nav a[href="/"]').waitFor({ state: 'visible' });
        await page.waitForTimeout(500);

        const identity = {
            roleLabel: (await page.locator('.nav-user-role').first().innerText().catch(() => '')).trim(),
            topbarTitle: (await page.locator('.gs-topbar__title').innerText().catch(() => '')).trim(),
            sidebar: (await sidebarLinks(page)).filter((l) => l.href !== '/' || l.text !== 'GLASTOK'),
            dashboardShot: await snap(page, `roles-${role}-dashboard`),
        };

        // Liste sayfaları: buton/aksiyon matrisi
        const pages = {};
        for (const url of LIST_PAGES) {
            const mark = monitor.mark();
            const m = await gotoAndMeasure(page, url);
            await page.waitForTimeout(400);
            const caps = await probeCapabilities(page);
            const dom = await readDomEvents(page);
            const errs = monitor.since(mark);
            pages[url] = {
                state: m.state, finalPath: new URL(m.finalUrl).pathname, heading: await mainHeading(page), ...caps,
                errorToasts: dom.toasts.filter((t) => t.variant === 'danger' || t.variant === 'warning').map((t) => t.text),
                blazorErrors: dom.blazorErrors.length, consoleErrors: errs.consoleErrors.map((c) => c.text),
            };
            if (['/products', '/sales-orders', '/quick-sale'].includes(url)) await snap(page, `roles-${role}-${url}`);
        }

        // Admin'e özel / yetkisiz URL'ler
        const restricted = {};
        for (const url of RESTRICTED_URLS) {
            const mark = monitor.mark();
            const m = await gotoAndMeasure(page, url, { readyTimeout: 12000 });
            await page.waitForTimeout(500);
            const caps = await probeCapabilities(page);
            const dom = await readDomEvents(page);
            const bar = await errorBarState(page);
            const errs = monitor.since(mark);
            const bodyText = (await page.locator('body').innerText().catch(() => '')).trim();
            restricted[url] = {
                state: m.state, finalPath: new URL(m.finalUrl).pathname, heading: await mainHeading(page),
                deniedMessage: caps.deniedMessage, dataRows: caps.rows, visibleFormInputs: caps.formInputs,
                errorToasts: dom.toasts.filter((t) => t.variant === 'danger' || t.variant === 'warning').map((t) => t.text),
                blazorError: bar.activated, blank: bodyText.length === 0,
                consoleErrors: errs.consoleErrors.map((c) => c.text),
                screenshot: await snap(page, `roles-${role}-restricted-${url}`),
            };
        }

        // Sunucu tarafı yetki (UI gizlemesinin arkasında API de engelliyor mu?)
        const session = await apiLogin(u.username, u.password);
        const apiChecks = {};
        for (const p of ['/api/users', '/api/users/activity-log', '/api/companyprofile', '/api/telegram/settings',
            '/api/customers?pageNumber=1&pageSize=1', '/api/invoices?pageNumber=1&pageSize=1']) {
            apiChecks[p] = (await apiRequest('GET', p, { token: session.token })).status;
        }

        mergeResult(RESULT, role, { username: u.username, identity, pages, restricted, apiChecks, errors: monitor.since() });

        // ---- Beklentiler (şablon izinlerine göre) ----
        const hrefs = identity.sidebar.map((l) => l.href);
        for (const adminHref of ['/admin/users', '/admin/activity-log', '/admin/import', '/admin/product-file-import']) {
            expect.soft(hrefs, `${role} kenar çubuğunda ${adminHref} olmamalı`).not.toContain(adminHref);
        }
        expect.soft(hrefs.includes('/quick-sale'), 'Hızlı Satış linki (CanUseQuickSale)').toBe(!!perms.canUseQuickSale);
        expect.soft(hrefs.includes('/customers'), 'Müşteriler linki (CanViewCustomers)').toBe(!!perms.canViewCustomers);
        expect.soft(hrefs.includes('/invoices'), 'Faturalar linki (CanViewInvoices)').toBe(!!perms.canViewInvoices);
        expect.soft(hrefs.includes('/reports/advanced'), 'Gelişmiş rapor linki').toBe(!!perms.canViewAdvancedReports);
        expect.soft(!!pages['/products'].newButton, 'YENİ ÜRÜN butonu (CanEditProducts)').toBe(!!perms.canEditProducts);
        expect.soft(pages['/products'].rowActions.includes('delete'), 'ürün sil butonu').toBe(!!perms.canDeleteProducts);
        expect.soft(!!pages['/stock-movements'].newButton, 'yeni stok hareketi (CanCreateStockMovements)').toBe(!!perms.canCreateStockMovements);
        if (perms.canViewSalesOrders) {
            expect.soft(pages['/sales-orders'].rowActions.includes('confirm'), 'sipariş onay butonu (CanConfirmSalesOrders)').toBe(!!perms.canConfirmSalesOrders);
        }
        for (const [url, r] of Object.entries(restricted)) {
            expect.soft(r.blazorError, `${url}: Blazor hatası olmadan engellenmeli`).toBe(false);
            expect.soft(r.blank, `${url}: boş sayfa olmamalı`).toBe(false);
            expect.soft(r.state, `${url}: sayfa yüklenmeli (ya da yönlendirmeli)`).not.toBe('timeout');
        }
        for (const url of ['/admin/users', '/admin/activity-log']) {
            expect.soft(restricted[url].dataRows, `${url}: veri satırı gösterilmemeli`).toBe(0);
            expect.soft(!!restricted[url].deniedMessage || restricted[url].finalPath !== url, `${url}: yetki mesajı veya yönlendirme`).toBe(true);
        }
        expect.soft(restricted['/settings/company'].finalPath, '/settings/company yetkisiz kullanıcıda başka sekmeye yönlenmeli')
            .not.toBe('/settings/company');
        expect.soft(apiChecks['/api/users'], 'API /api/users yetkisiz → 403').toBe(403);
    });
}
