// 8) Hızlı erişilebilirlik kontrolü: login, ürün listesi, hızlı satış (+ ürün formu).
//    Etiketsiz form kontrolleri, alt'sız görseller, adsız buton/bağlantı/combobox.

import { test, expect } from '../lib/fixtures.js';
import { injectSession, waitForPageReady } from '../lib/blazor.js';
import { a11yAudit } from '../lib/a11y.js';
import { mergeResult } from '../lib/artifacts.js';

const RESULT = 'a11y';
const PAGES = [
    { url: '/login', auth: false },
    { url: '/products', auth: true },
    { url: '/quick-sale', auth: true },
    { url: '/products/new', auth: true },
];

for (const p of PAGES) {
    test(`erişilebilirlik: ${p.url}`, async ({ page, context }) => {
        if (p.auth) await injectSession(context);
        await page.goto(p.url);
        const ready = await waitForPageReady(page);
        expect(['ready', 'login']).toContain(ready.state);
        await page.waitForTimeout(500);
        const res = await a11yAudit(page);
        mergeResult(RESULT, p.url, res);
        expect.soft(res.lang, 'html lang').toBe('tr');
        expect.soft(res.unlabeledControls, 'etiketsiz form kontrolleri').toEqual([]);
        expect.soft(res.placeholderOnlyControls, 'yalnızca placeholder ile etiketlenen kontroller').toEqual([]);
        expect.soft(res.unnamedComboboxes, 'adsız combobox').toEqual([]);
        expect.soft(res.imagesWithoutAlt, 'alt özniteliği olmayan görseller').toEqual([]);
        expect.soft(res.unnamedButtons, 'erişilebilir adı olmayan buton/bağlantı').toEqual([]);
    });
}
