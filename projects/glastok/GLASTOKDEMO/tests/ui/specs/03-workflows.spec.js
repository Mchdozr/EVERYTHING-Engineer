// 3) Temel iş akışları (admin, benzersiz UI-E2E- verisiyle):
//   a) Ürün oluşturma (boş form doğrulama mesajları) + arama ile bulma
//   b) Stok girişi (In) hareketi + stoğun görünmesi
//   c) Hızlı Satış: müşteri+depo, ürün (arama + barkod/Enter), satış, stok düşüşü; stok üstü satış denemesi
//   d) Satış siparişi → onay → siparişten fatura → fatura kes → detay → PDF indir
//   e) Excel ürün içe aktarma: şablon indir, (UI-E2E değerleriyle) geri yükle, sonucu kaydet
//
// Testler birbirinden bağımsız çalışabilsin diye ortak durum (ürün/müşteri) bir JSON dosyasında
// tutulur; (a) başarısız olursa ürün API ile yedek olarak oluşturulur (raporda belirtilir).

import fs from 'node:fs';
import { test, expect } from '../lib/fixtures.js';
import { env, runId, uniqueBarcode } from '../lib/env.js';
import * as api from '../lib/api.js';
import { injectSession, waitForPageReady, pickFromSearchableSelect } from '../lib/blazor.js';
import { readDomEvents } from '../lib/monitor.js';
import {
    formField, formCombobox, waitForToast, confirmDialog, columnIndex, rowWithText,
    disableFileSystemAccessApi, captureDownload, textIfPresent,
} from '../lib/ui.js';
import { snap, mergeResult, artifactPath } from '../lib/artifacts.js';
import { readZipEntries, sharedStrings, patchSharedStrings } from '../lib/xlsx.js';

const RESULT = 'workflows';
const STATE_FILE = artifactPath('results', `workflow-state-${runId}.json`);
const WAREHOUSE_ID = 1; // tohum veri: "İstanbul Tuzla Ana Depo"

function loadState() {
    try { return JSON.parse(fs.readFileSync(STATE_FILE, 'utf8')); } catch { return {}; }
}
function saveState(patch) {
    const s = { ...loadState(), ...patch };
    fs.writeFileSync(STATE_FILE, JSON.stringify(s, null, 2));
    return s;
}

async function stockInWarehouse(productId, warehouseId = WAREHOUSE_ID) {
    const levels = await api.getProductStockLevels(await api.adminToken(), productId);
    const row = (levels || []).find((l) => l.warehouseId === warehouseId);
    return row ? row.quantity : 0;
}

/** (a) testinin ürünü; yoksa API ile yedek ürün oluşturur. */
async function ensureProduct() {
    const st = loadState();
    if (st.product) return st.product;
    const token = await api.adminToken();
    // Kategori Id'si veritabanına göre değişir (demo tohumu yeniden kurulmuş olabilir): ilk kategori.
    const [category] = await api.getCategories(token);
    const p = await api.createProduct(token, {
        code: `UI-E2E-P-${runId}-API`, name: `UI-E2E Ürün ${runId} (API yedek)`,
        barcode: uniqueBarcode(), categoryId: category.id, unitPrice: 150, minStockLevel: 2,
    });
    return saveState({ product: { id: p.id, code: p.code, name: p.name, barcode: p.barcode, unitPrice: p.unitPrice, createdVia: 'api-fallback' } }).product;
}

/** Ürünün depoda en az `min` stoğu olsun (b testi başarısızsa API ile tamamlar). */
async function ensureStock(product, min) {
    const have = await stockInWarehouse(product.id);
    if (have < min) {
        await api.createStockIn(await api.adminToken(), { productId: product.id, warehouseId: WAREHOUSE_ID, quantity: min - have });
        saveState({ stockToppedUpViaApi: true });
    }
    return stockInWarehouse(product.id);
}

async function draftInvoicesForCustomer(customerId) {
    const list = await api.listInvoices(await api.adminToken(), 100);
    return (list.items || []).filter((i) => i.customerId === customerId && i.status === 1);
}

test.beforeAll(async () => {
    const token = await api.adminToken();
    const st = loadState();
    if (!st.customer) {
        const c = await api.createCustomer(token, `UI-E2E Müşteri ${runId}`);
        saveState({ customer: { id: c.id, name: c.displayName || c.name } });
    }
    if (!st.warehouse) {
        const whs = await api.getWarehouses(token);
        const wh = whs.find((w) => w.id === WAREHOUSE_ID) || whs[0];
        saveState({ warehouse: { id: wh.id, name: wh.name } });
    }
});

test.beforeEach(async ({ context }) => {
    await injectSession(context);
});

test('a) ürün oluşturma: zorunlu alan doğrulaması, kayıt, arama ile bulma', async ({ page, monitor }) => {
    await page.goto('/products/new');
    await waitForPageReady(page);
    const submit = page.getByRole('button', { name: 'Ürünü Kaydet' });

    // Boş form → doğrulama mesajları
    await submit.click();
    const msgs = page.locator('.validation-message, .gs-validation-message');
    await expect(msgs.first()).toBeVisible();
    const validation = (await msgs.allInnerTexts()).map((t) => t.trim());
    const validationShot = await snap(page, 'wf-a-product-empty-validation');
    expect.soft(validation).toEqual(expect.arrayContaining([
        'Lütfen ürün kodu (SKU) girin', 'Lütfen ürün adını girin', 'Lütfen bir kategori seçin',
    ]));

    const product = {
        code: `UI-E2E-P-${runId}`,
        name: `UI-E2E Ürün ${runId}`,
        barcode: uniqueBarcode(),
        unitPrice: 150,
    };
    await formField(page, 'Ürün Kodu').fill(product.code);
    await formField(page, 'Ürün Adı').fill(product.name);
    await formField(page, 'Barkod / QR Kod').fill(product.barcode);
    await formField(page, 'Kategori', 'select').selectOption({ label: 'Elektronik' });
    await formField(page, 'Birim Fiyat (TL)').fill(String(product.unitPrice));
    await formField(page, 'Minimum Stok Seviyesi').fill('2');
    await formField(page, 'Açıklama', 'textarea').fill('UI-E2E Playwright ürün testi');
    const t0 = Date.now();
    await submit.click();
    const toast = await waitForToast(page, { variant: 'success' });
    await page.waitForURL((u) => new URL(u).pathname === '/products', { timeout: 15000 });
    const saveMs = Date.now() - t0;
    expect(toast?.text).toContain('Ürün başarıyla oluşturuldu');

    const found = (await api.searchProducts(await api.adminToken(), product.code)).find((p) => p.code === product.code);
    expect(found, 'ürün API’de bulunmalı').toBeTruthy();
    saveState({ product: { ...product, id: found.id, createdVia: 'ui' } });

    // Arama: kod, barkod, ad parçası
    await waitForPageReady(page);
    const search = async (term) => {
        await page.locator('#products-search-input').fill(term);
        await page.locator('.products-filter__submit').click();
        await page.waitForTimeout(300);
        await waitForPageReady(page);
        return rowWithText(page, product.code).waitFor({ state: 'visible', timeout: 8000 })
            .then(() => true).catch(() => false);
    };
    const searchResults = {
        byCode: await search(product.code),
        byBarcode: await search(product.barcode),
        byNameFragment: await search(`Ürün ${runId}`),
    };
    await search(product.code);
    const shot = await snap(page, 'wf-a-product-search');
    mergeResult(RESULT, 'a_productCreate', {
        product, validation, validationShot, toast, saveMs, searchResults, screenshot: shot, errors: monitor.since(),
    });
    expect.soft(searchResults.byCode, 'kod ile arama').toBe(true);
    expect.soft(searchResults.byBarcode, 'barkod ile arama').toBe(true);
    expect.soft(searchResults.byNameFragment, 'ad parçası ile arama').toBe(true);
});

test('b) stok hareketi: Giriş (In) 10 adet → stok listede ve raporda görünür', async ({ page, monitor }) => {
    const product = await ensureProduct();
    const before = await stockInWarehouse(product.id);
    await page.goto('/stock-movements/new');
    await waitForPageReady(page);

    await pickFromSearchableSelect(page, formCombobox(page, 'ÜRÜN (BARKOD VEYA AD)'), product.code, product.code);
    await formField(page, 'DEPO', 'select').selectOption(String(WAREHOUSE_ID));
    await formField(page, 'HAREKET TİPİ', 'select').selectOption({ label: 'Giriş' });
    await formField(page, 'MİKTAR').fill('10');
    await page.locator('textarea.gs-textarea').fill(`UI-E2E stok girişi ${runId}`);
    await page.getByRole('button', { name: 'Hareketi Kaydet' }).click();
    const dialog = await confirmDialog(page);
    const toast = await waitForToast(page, { variant: 'success' });
    await page.waitForURL((u) => new URL(u).pathname === '/stock-movements', { timeout: 15000 });
    await waitForPageReady(page);
    const listShowsMovement = await page.locator('table.gs-table tbody tr', { hasText: product.name }).first()
        .isVisible().catch(() => false);
    const listShot = await snap(page, 'wf-b-stock-movements-list');

    const after = await stockInWarehouse(product.id);

    // Ürün listesinde stok sütunu
    await page.goto('/products');
    await waitForPageReady(page);
    await page.locator('#products-search-input').fill(product.code);
    await page.locator('.products-filter__submit').click();
    const row = rowWithText(page, product.code);
    await row.waitFor({ state: 'visible', timeout: 10000 });
    const stockCol = await columnIndex(page.locator('table.gs-table').first(), 'Stok');
    const stockCellText = (await row.locator('td').nth(stockCol).innerText()).trim();
    const productsShot = await snap(page, 'wf-b-products-stock');

    // Stok raporu
    await page.goto('/reports/stock');
    await waitForPageReady(page);
    const reportShowsProduct = await page.getByText(product.name).first().isVisible({ timeout: 5000 }).catch(() => false);

    mergeResult(RESULT, 'b_stockIn', {
        product: product.code, stockBefore: before, stockAfterApi: after, dialog, toast, listShowsMovement,
        productsListStockCell: stockCellText, reportShowsProductOnFirstPage: reportShowsProduct,
        screenshots: [listShot, productsShot], errors: monitor.since(),
    });
    expect(toast?.text).toContain('Stok hareketi başarıyla oluşturuldu');
    expect(after).toBe(before + 10);
    expect.soft(listShowsMovement, 'hareket listesinde yeni kayıt').toBe(true);
    expect.soft(stockCellText).toContain(String(after));
});

test('c) hızlı satış: müşteri+depo, ürün arama + barkod/Enter, satış, stok düşer; stok üstü satış denemesi', async ({ page, monitor }) => {
    const st = loadState();
    const product = await ensureProduct();
    const stock0 = await ensureStock(product, 5);
    const customer = st.customer;
    await page.goto('/quick-sale');
    await waitForPageReady(page);
    const observed = { product: product.code, stockBefore: stock0 };

    // Müşteri + depo
    await pickFromSearchableSelect(page, formCombobox(page, 'Müşteri'), runId, runId);
    await formField(page, 'Depo', 'select').selectOption(String(WAREHOUSE_ID));

    // Ürün arama ile ekle
    await pickFromSearchableSelect(page, page.locator('.qs-product-search [role="combobox"]'), product.code, product.code);
    const qtyInput = page.locator('table.gs-table input.qs-line-input[aria-label="Adet"]').first();
    await expect(qtyInput).toHaveValue('1');

    // Barkod alanına barkod yaz + Enter → aynı ürün, adet 2
    const barcode = page.locator('input.qs-barcode');
    await barcode.fill(product.barcode);
    await barcode.press('Enter');
    observed.barcodeToast = await waitForToast(page, { text: 'Sepete eklendi' });
    await expect(qtyInput).toHaveValue('2');

    // Placeholder "Barkod okutun veya KOD yazıp Enter'a basın" → ürün KODU ile de dene (kayıt amaçlı)
    await page.locator('.gs-toast__close').first().click().catch(() => {});
    await barcode.fill(product.code);
    await barcode.press('Enter');
    observed.codeInBarcodeFieldToast = await waitForToast(page, { text: product.code, timeout: 8000 })
        || await waitForToast(page, { timeout: 5000 });
    observed.qtyAfterCodeEntry = await qtyInput.inputValue();
    if (observed.qtyAfterCodeEntry === '3') {
        await qtyInput.fill('2');
        await qtyInput.press('Tab');
    }

    observed.grandTotalText = (await page.locator('.qs-summary--desktop .qs-summary__row--grand').innerText()).replace(/\s+/g, ' ');
    observed.cartShot = await snap(page, 'wf-c-quicksale-cart');

    // Satışı tamamla
    await page.locator('.qs-summary--desktop button.qs-checkout-btn').click();
    observed.confirm = await confirmDialog(page);
    observed.successToast = await waitForToast(page, { variant: 'success', text: 'kesildi', timeout: 20000 });
    await page.waitForTimeout(700);
    observed.afterSaleShot = await snap(page, 'wf-c-quicksale-success');
    const stock1 = await stockInWarehouse(product.id);
    observed.stockAfterSale = stock1;

    // Stok üstü satış: barkodla ekle, adedi stok+5 yap
    const draftsBefore = (await draftInvoicesForCustomer(customer.id)).map((i) => i.id);
    await barcode.fill(product.barcode);
    await barcode.press('Enter');
    await expect(qtyInput).toHaveValue('1');
    await qtyInput.fill(String(stock1 + 5));
    await qtyInput.press('Tab');
    await page.waitForTimeout(300);
    observed.overStockQty = stock1 + 5;
    const checkoutEnabled = await page.locator('.qs-summary--desktop button.qs-checkout-btn').isEnabled();
    observed.overStockCheckoutEnabled = checkoutEnabled;
    observed.overStockInlineWarning = await page.locator('.qs-layout').getByText(/stok/i).allInnerTexts().catch(() => []);
    if (checkoutEnabled) {
        await page.locator('.qs-summary--desktop button.qs-checkout-btn').click();
        await confirmDialog(page);
        observed.overStockToast = await waitForToast(page, { variant: 'danger', timeout: 20000 })
            || await waitForToast(page, { timeout: 5000 });
    }
    await page.waitForTimeout(700); // toast giriş animasyonu (opacity 0 → 1, ~240 ms + gecikme)
    observed.overStockShot = await snap(page, 'wf-c-quicksale-overstock');
    observed.cartLinesAfterOverStock = await page.locator('table.gs-table input.qs-line-input[aria-label="Adet"]').count();
    observed.stockAfterOverStockAttempt = await stockInWarehouse(product.id);
    const draftsAfter = await draftInvoicesForCustomer(customer.id);
    observed.orphanDraftInvoicesCreatedByFailedSale = draftsAfter
        .filter((i) => !draftsBefore.includes(i.id))
        .map((i) => ({ id: i.id, invoiceNumber: i.invoiceNumber, statusText: i.statusText, grandTotal: i.grandTotal }));
    observed.domEvents = (await readDomEvents(page)).toasts;
    observed.errors = monitor.since();
    mergeResult(RESULT, 'c_quickSale', observed);

    expect(observed.successToast?.text, 'satış başarı mesajı').toMatch(/Fatura .* başarıyla oluşturuldu ve kesildi/);
    expect(stock1, 'stok 2 adet düşmeli').toBe(stock0 - 2);
    expect.soft(observed.stockAfterOverStockAttempt, 'başarısız satış stoğu değiştirmemeli').toBe(stock1);
    expect.soft(observed.orphanDraftInvoicesCreatedByFailedSale, 'başarısız satış taslak fatura bırakmamalı').toEqual([]);
    expect.soft(observed.overStockToast?.text || '', 'stok yetersiz mesajı anlaşılır olmalı').toMatch(/stok/i);
});

test('d) satış siparişi → onay → siparişten fatura → fatura kes → detay → PDF', async ({ page, monitor }) => {
    const st = loadState();
    const product = await ensureProduct();
    await ensureStock(product, 3);
    const customer = st.customer;
    const observed = { product: product.code, customer: customer.name };

    await page.goto('/sales-orders/new');
    await waitForPageReady(page);
    await pickFromSearchableSelect(page, formCombobox(page, 'Müşteri'), runId, runId);
    await pickFromSearchableSelect(page, formCombobox(page, 'Depo'), 'Tuzla', 'Tuzla');
    await pickFromSearchableSelect(page, page.locator('table.gs-table [role="combobox"]').first(), product.code, product.code);
    observed.stockMeta = await textIfPresent(page.locator('.salesorderedit__stock-meta'));
    observed.formShot = await snap(page, 'wf-d-order-form');
    await page.getByRole('button', { name: 'Sipariş Oluştur' }).click();
    observed.createToast = await waitForToast(page, { variant: 'success', timeout: 20000 });
    await page.waitForURL((u) => new URL(u).pathname === '/sales-orders', { timeout: 20000 });
    await waitForPageReady(page);

    // Taslak siparişi bul ve onayla
    await page.locator('.salesorders-filters__select').selectOption('1');
    await waitForPageReady(page);
    const draftRow = rowWithText(page, customer.name);
    await draftRow.waitFor({ state: 'visible', timeout: 15000 });
    observed.orderNumber = (await draftRow.locator('td').first().innerText()).trim();
    await draftRow.locator('button[aria-label="Onayla"]').click();
    observed.confirmDialog = await confirmDialog(page);
    observed.confirmToast = await waitForToast(page, { text: 'onaylandı' });

    // Onaylı siparişten fatura
    await page.locator('.salesorders-filters__select').selectOption('2');
    await waitForPageReady(page);
    const confirmedRow = rowWithText(page, observed.orderNumber);
    await confirmedRow.waitFor({ state: 'visible', timeout: 15000 });
    await confirmedRow.locator('button[aria-label="Faturala"]').click();
    observed.invoiceDialog = await confirmDialog(page);
    observed.invoiceToast = await waitForToast(page, { text: 'faturalandı' });
    await page.waitForURL(/\/invoices\/\d+$/, { timeout: 20000 });
    const invoiceId = Number(new URL(page.url()).pathname.split('/').pop());
    observed.invoiceId = invoiceId;
    await waitForPageReady(page);

    // Fatura kes
    await page.locator('button[aria-label="Fatura Kes"]').click();
    observed.issueDialog = await confirmDialog(page);
    observed.issueToast = await waitForToast(page, { text: 'kesildi', timeout: 20000 });
    const pdfButton = page.locator('button[aria-label="PDF İndir"]');
    await pdfButton.waitFor({ state: 'visible', timeout: 15000 });
    observed.invoiceApiStatus = (await api.getInvoice(await api.adminToken(), invoiceId)).statusText;
    observed.detailShot = await snap(page, 'wf-d-invoice-detail');

    // Detay sayfasını yeniden aç (kalıcılık)
    await page.goto(`/invoices/${invoiceId}`);
    await waitForPageReady(page);
    observed.detailHeading = (await page.locator('#main-content h1').innerText()).trim();
    observed.detailBadges = await page.locator('.invoicedetail__status-badge').allInnerTexts();

    // PDF — (1) Chromium varsayılanı: File System Access API (headless'ta diyalog açılamaz → AbortError)
    const pdfRequests = [];
    page.on('request', (r) => { if (r.url().includes(`/downloads/invoices/${invoiceId}/pdf`)) pdfRequests.push(r.url()); });
    let nativeDownload = null;
    page.once('download', (d) => { nativeDownload = d.suggestedFilename(); });
    await page.locator('button[aria-label="PDF İndir"]').click();
    const pdfToastWithPicker = await waitForToast(page, { timeout: 8000 });
    await page.waitForTimeout(2000);
    observed.pdfWithFilePicker = { toast: pdfToastWithPicker, requestsMade: pdfRequests.length, downloadEvent: nativeDownload };

    // PDF — (2) File System Access API olmayan tarayıcı davranışı (Firefox/Safari): blob indirme
    const stillHasApi = await disableFileSystemAccessApi(page);
    const respP = page.waitForResponse((r) => r.url().includes(`/downloads/invoices/${invoiceId}/pdf`), { timeout: 30000 });
    const dl = await captureDownload(page, () => page.locator('button[aria-label="PDF İndir"]').click(), `invoice-${invoiceId}`);
    const resp = await respP.catch(() => null);
    observed.pdfBlobDownload = {
        apiStillPresent: stillHasApi,
        file: dl.file, suggestedFilename: dl.suggestedFilename, size: dl.size,
        magic: dl.head.toString('latin1', 0, 5),
        responseStatus: resp?.status() ?? null,
        responseContentType: resp ? resp.headers()['content-type'] : null,
    };
    observed.errors = monitor.since();
    mergeResult(RESULT, 'd_salesOrderToInvoice', observed);

    expect(observed.createToast, 'sipariş oluşturma başarı mesajı').toBeTruthy();
    expect(observed.confirmToast?.text).toContain('Sipariş onaylandı');
    expect(observed.invoiceToast?.text).toContain('Sipariş faturalandı');
    expect(observed.issueToast?.text).toContain('Fatura başarıyla kesildi');
    expect(observed.pdfBlobDownload.magic).toBe('%PDF-');
    expect.soft(observed.pdfBlobDownload.responseContentType).toContain('application/pdf');
    expect.soft(observed.pdfWithFilePicker.toast?.text ?? '',
        'dosya kaydedilmediyse (diyalog iptal/AbortError) "PDF hazır." başarı mesajı gösterilmemeli')
        .not.toContain('PDF hazır');
});

test('e) Excel ürün içe aktarma: şablonu indir, geri yükle, sonucu göster', async ({ page, monitor }) => {
    const observed = {};
    await page.goto('/admin/product-file-import');
    await waitForPageReady(page);
    const templateBtn = page.getByRole('button', { name: 'Örnek Excel' });

    // (1) Chromium varsayılanı (File System Access API) — headless'ta diyalog açılamaz
    let nativeDownload = null;
    page.once('download', (d) => { nativeDownload = d.suggestedFilename(); });
    await templateBtn.click();
    await page.waitForTimeout(2500);
    observed.templateWithFilePicker = {
        downloadEvent: nativeDownload,
        errorAlert: await textIfPresent(page.locator('.productfile__alert')),
    };

    // (2) Blob indirme yolu
    await disableFileSystemAccessApi(page);
    const dl = await captureDownload(page, () => templateBtn.click(), 'product-import-template');
    const templateBuf = fs.readFileSync(dl.file);
    const strings = sharedStrings(readZipEntries(templateBuf));
    observed.template = { file: dl.file, suggestedFilename: dl.suggestedFilename, size: dl.size, magic: dl.head.toString('latin1', 0, 2), strings };
    expect(observed.template.magic).toBe('PK');
    expect(strings.slice(0, 3)).toEqual(['Kod', 'Ad', 'Fiyat']);

    // Yüklenecek dosya: şablonun kendisi; örnek satır UI-E2E değerleriyle değiştirilir
    // (E2E_IMPORT_UNMODIFIED_TEMPLATE=1 ise değiştirilmeden yüklenir → ORN-001 ürünü oluşur).
    const code = `UI-E2E-X-${runId}`;
    const name = `UI-E2E Excel Ürün ${runId}`;
    const barcode = uniqueBarcode();
    let uploadBuf = templateBuf;
    if (!env.importUnmodifiedTemplate) {
        uploadBuf = patchSharedStrings(templateBuf, { 'ORN-001': code, 'Ornek urun': name, '8690000000001': barcode });
    }
    const uploadPath = artifactPath('downloads', `upload-${runId}.xlsx`);
    fs.writeFileSync(uploadPath, uploadBuf);
    observed.uploadFile = { path: uploadPath, modifiedSampleRow: !env.importUnmodifiedTemplate, code, name };

    const upload = async () => {
        await formField(page, 'Varsayılan kategori', 'select').selectOption({ label: 'Elektronik' });
        await page.locator('input[type="file"]').setInputFiles(uploadPath);
        await expect(page.locator('.productfile__file-name')).toContainText('.xlsx');
        await page.getByRole('button', { name: 'Yükle ve ekle' }).click();
        const resultCard = page.locator('.gs-page-shell__body').getByText(/ürün eklendi/).first();
        const errorAlert = page.locator('.productfile__alert');
        await Promise.race([
            resultCard.waitFor({ state: 'visible', timeout: 30000 }),
            errorAlert.waitFor({ state: 'visible', timeout: 30000 }),
        ]).catch(() => {});
        return {
            resultText: await textIfPresent(resultCard),
            failures: await page.locator('.productfile__failures li').allInnerTexts().catch(() => []),
            errorAlert: await textIfPresent(errorAlert),
            toasts: (await readDomEvents(page)).toasts.map((t) => `[${t.variant}] ${t.text}`),
        };
    };
    observed.firstUpload = await upload();
    observed.firstUploadShot = await snap(page, 'wf-e-import-first');
    const imported = (await api.searchProducts(await api.adminToken(), env.importUnmodifiedTemplate ? 'ORN-001' : code));
    observed.productCreated = imported.map((p) => ({ id: p.id, code: p.code, name: p.name, barcode: p.barcode }));

    // Aynı dosyayı tekrar yükle → yinelenen kod hatası satır bazında gösterilmeli
    await page.goto('/admin/product-file-import');
    await waitForPageReady(page);
    observed.secondUpload = await upload();
    observed.secondUploadShot = await snap(page, 'wf-e-import-second');
    observed.errors = monitor.since();
    mergeResult(RESULT, 'e_excelImport', observed);

    expect(observed.firstUpload.resultText).toContain('1 ürün eklendi');
    expect(observed.productCreated.length).toBe(1);
    expect.soft(observed.secondUpload.resultText).toContain('0 ürün eklendi');
    expect.soft(observed.secondUpload.failures.join(' ')).toMatch(/kod|mevcut|zaten/i);
});
