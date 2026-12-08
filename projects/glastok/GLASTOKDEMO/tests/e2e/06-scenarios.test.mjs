// İş kuralı ve yarış senaryoları: sipariş durum yarışları, paralel transfer, düzeltme+satış,
// pasif ürün tekilliği, eski formla üzerine yazma, yasak durum geçişleri, tutarlılık kontrolleri.
import test from 'node:test';
import assert from 'node:assert/strict';
import {
    admin, uid, ean13, MovementType, OrderStatus, InvoiceStatus, createCategory, createCustomer, createProduct,
    createUserSession, createWarehouse, moveStock, stockLevel, stockedProduct, orderBody, invoiceBody, expectStatus, burst, countBy,
} from './lib/api.mjs';
import { record } from './lib/findings.mjs';

const ok = (r) => r.status >= 200 && r.status < 300;

test('YARIŞ-01: taslak siparişe aynı anda "onayla" ve "iptal" — son durum ile rezervasyon tutarlı olmalı', async () => {
    const s = await admin();
    const rounds = [];
    for (let i = 0; i < 5; i++) {
        const { product, warehouse } = await stockedProduct(s, { quantity: 10 });
        const c = await createCustomer(s);
        const o = expectStatus(await s.post('/api/salesorders', orderBody(c.id, warehouse.id, [{ productId: product.id, quantity: 4 }])), 201).json;
        const [confirm, cancel] = await burst(2, (k) => (k === 0 ? s.put(`/api/salesorders/${o.id}/confirm`, {}) : s.put(`/api/salesorders/${o.id}/cancel`, {})));
        const final = (await s.get(`/api/salesorders/${o.id}`)).json;
        const lvl = await stockLevel(s, product.id, warehouse.id);
        const expectedReserved = final.status === OrderStatus.Confirmed ? 4 : 0;
        rounds.push({ confirm: confirm.status, cancel: cancel.status, finalStatus: final.status, reserved: lvl.reserved, consistent: lvl.reserved === expectedReserved });
    }
    record('YARIS-01', { rounds });
    for (const r of rounds) {
        assert.ok(r.consistent, `durum ${r.finalStatus} iken rezerve ${r.reserved}: ${JSON.stringify(r)}`);
        assert.ok(r.confirm !== 500 && r.cancel !== 500, `yarışta 500 döndü: ${JSON.stringify(r)}`);
    }
});

test('YARIŞ-02: onaylı siparişte aynı anda "sipariş iptal" ve "faturayı kes"', async () => {
    const s = await admin();
    const rounds = [];
    for (let i = 0; i < 5; i++) {
        const { product, warehouse } = await stockedProduct(s, { quantity: 10 });
        const c = await createCustomer(s);
        const o = expectStatus(await s.post('/api/salesorders', orderBody(c.id, warehouse.id, [{ productId: product.id, quantity: 4 }])), 201).json;
        expectStatus(await s.put(`/api/salesorders/${o.id}/confirm`, {}), [200, 204]);
        const inv = expectStatus(await s.post('/api/invoices/from-order', { salesOrderId: o.id, warehouseId: warehouse.id }), 201).json;
        const [cancel, issue] = await burst(2, (k) => (k === 0 ? s.put(`/api/salesorders/${o.id}/cancel`, {}) : s.put(`/api/invoices/${inv.id}/issue`, {})));
        const order = (await s.get(`/api/salesorders/${o.id}`)).json;
        const invoice = (await s.get(`/api/invoices/${inv.id}`)).json;
        const lvl = await stockLevel(s, product.id, warehouse.id);
        const bad = order.status === OrderStatus.Cancelled && invoice.status === InvoiceStatus.Issued;
        rounds.push({ cancel: cancel.status, issue: issue.status, orderStatus: order.status, invoiceStatus: invoice.status, quantity: lvl.quantity, reserved: lvl.reserved, cancelledButInvoiced: bad });
    }
    record('YARIS-02', { rounds });
    for (const r of rounds) {
        assert.ok(!r.cancelledButInvoiced, `sipariş iptal edildi ama faturası kesildi (stok düştü): ${JSON.stringify(r)}`);
        assert.ok(r.reserved >= 0 && r.quantity >= 0);
    }
});

test('YARIŞ-03: kaynak depoda yetersiz stokla 4 paralel transfer (stok 5, her biri 3)', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 5 });
    const dest = await createWarehouse(s);
    const res = await burst(4, () => moveStock(s, { productId: product.id, warehouseId: warehouse.id, destinationWarehouseId: dest.id, type: MovementType.Transfer, quantity: 3 }));
    const okCount = res.filter(ok).length;
    const src = await stockLevel(s, product.id, warehouse.id);
    const dst = await stockLevel(s, product.id, dest.id);
    record('YARIS-03', { statuses: countBy(res, (r) => r.status), messages: countBy(res.filter((r) => !ok(r)), (r) => r.text.slice(0, 80)), source: src.quantity, destination: dst.quantity });
    assert.equal(okCount, 1, 'yalnızca bir transfer başarılı olmalı');
    assert.equal(src.quantity, 2);
    assert.equal(dst.quantity, 3);
    assert.ok(!res.some((r) => r.status === 500), 'yarışta 500 dönmemeli');
});

test('YARIŞ-04: aynı anda stok sayım düzeltmesi (hedef 6) ve 3 adetlik satış (stok 10)', async () => {
    const s = await admin();
    const rounds = [];
    for (let i = 0; i < 5; i++) {
        const { product, warehouse } = await stockedProduct(s, { quantity: 10 });
        const c = await createCustomer(s);
        const inv = expectStatus(await s.post('/api/invoices', invoiceBody(c.id, warehouse.id, [{ productId: product.id, quantity: 3 }])), 201).json;
        const [adj, sale] = await burst(2, (k) => (k === 0
            ? moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Adjustment, quantity: 6 })
            : s.put(`/api/invoices/${inv.id}/issue`, {})));
        const lvl = await stockLevel(s, product.id, warehouse.id);
        // Geçerli sonuçlar: önce satış sonra sayım → 6; önce sayım sonra satış → 3; biri reddedildiyse ona göre.
        const allowed = new Set();
        if (ok(adj) && ok(sale)) { allowed.add(6); allowed.add(3); }
        else if (ok(adj)) allowed.add(6);
        else if (ok(sale)) allowed.add(7);
        else allowed.add(10);
        rounds.push({ adjustment: adj.status, sale: sale.status, final: lvl.quantity, allowed: [...allowed], valid: allowed.has(lvl.quantity) });
        if (!ok(sale)) await s.del(`/api/invoices/${inv.id}`);
    }
    record('YARIS-04', { rounds });
    for (const r of rounds) assert.ok(r.valid, `geçersiz son stok: ${JSON.stringify(r)}`);
});

test('KURAL-01: fiziksel sayım rezerve miktarın altında çıkarsa düzeltme kaydedilebilmeli', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 10 });
    const c = await createCustomer(s);
    const o = expectStatus(await s.post('/api/salesorders', orderBody(c.id, warehouse.id, [{ productId: product.id, quantity: 8 }])), 201).json;
    expectStatus(await s.put(`/api/salesorders/${o.id}/confirm`, {}), [200, 204]);
    const adj = await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Adjustment, quantity: 5 });
    const lvl = await stockLevel(s, product.id, warehouse.id);
    record('KURAL-01', { adjustmentStatus: adj.status, body: adj.text.slice(0, 160), after: lvl,
        note: 'Sayımda 5 adet bulundu ama 8 adet rezerve: gerçek stok kaydedilemiyorsa sistem fiziksel durumdan kopar.' });
    assert.ok(ok(adj), `sayım sonucu kaydedilemedi (${adj.status}): ${adj.text.slice(0, 120)}`);
});

test('KURAL-02: pasif ürünün kodu / barkodu ve yeniden aktifleştirme', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const p = await createProduct(s, { categoryId: cat.id, barcode: ean13() });
    expectStatus(await s.del(`/api/products/${p.id}?reason=e2e`), [200, 204]);
    const sameCode = await s.post('/api/products', { code: p.code, name: 'yeni', categoryId: cat.id, unitPrice: 1, minStockLevel: 0 });
    const sameBarcode = await s.post('/api/products', { code: uid('PRD'), name: 'yeni', barcode: p.barcode, categoryId: cat.id, unitPrice: 1, minStockLevel: 0 });
    const updatePassive = await s.put(`/api/products/${p.id}`, { code: p.code, name: p.name, description: null, barcode: p.barcode, categoryId: cat.id, unitPrice: 5, minStockLevel: 0 });
    const reactivate = await s.put(`/api/products/${p.id}`, { code: p.code, name: p.name, description: null, barcode: p.barcode, categoryId: cat.id, unitPrice: 5, minStockLevel: 0, isActive: true });
    const after = (await s.get(`/api/products/${p.id}`)).json;
    record('KURAL-02', {
        reuseCode: { status: sameCode.status, body: sameCode.text.slice(0, 120) },
        reuseBarcode: { status: sameBarcode.status, body: sameBarcode.text.slice(0, 120) },
        updatePassive: updatePassive.status, reactivate: reactivate.status, isActiveAfter: after?.isActive,
    });
    assert.ok(sameCode.status >= 400 && sameCode.status < 500, 'pasif ürünün kodu net bir mesajla reddedilmeli');
    assert.ok(sameBarcode.status === 400 || ok(sameBarcode), `barkod çakışması anlaşılır bir 400 olmalı (${sameBarcode.status}: ${sameBarcode.text.slice(0, 80)})`);
});

test('KURAL-03: iki sekme / iki kullanıcı — eski formla kaydetme diğerinin değişikliğini ezmemeli', async () => {
    const s = await admin();
    const p = await createProduct(s, { price: 100 });
    const staleForm = (await s.get(`/api/products/${p.id}`)).json;               // B sekmesi formu açtı
    // FON-15: arayüz formu açıldığı andaki CatalogVersion'ı gönderir; sürüm göndermeyen eski istemciler etkilenmez.
    const body = (o) => ({ code: o.code, name: o.name, description: o.description, barcode: o.barcode, categoryId: o.categoryId, unitPrice: o.unitPrice, minStockLevel: o.minStockLevel, catalogVersion: o.catalogVersion });
    expectStatus(await s.put(`/api/products/${p.id}`, { ...body(staleForm), unitPrice: 250 }), [200, 204], 'A fiyatı 250 yaptı');
    const bSave = await s.put(`/api/products/${p.id}`, { ...body(staleForm), name: `${staleForm.name} (B)` }); // B sadece adı değiştirdi
    const final = (await s.get(`/api/products/${p.id}`)).json;
    record('KURAL-03', { bSaveStatus: bSave.status, finalPrice: final.unitPrice, finalName: final.name,
        note: 'B eski formla kaydedince A’nın fiyat değişikliği kayboldu mu?' });
    assert.ok(bSave.status === 409 || final.unitPrice === 250, `kayıp güncelleme: A 250 yaptı, B eski formla kaydetti → fiyat ${final.unitPrice}`);
});

test('KURAL-04: yasak sipariş durum geçişleri reddedilir', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 50 });
    const c = await createCustomer(s);
    const mk = async () => expectStatus(await s.post('/api/salesorders', orderBody(c.id, warehouse.id, [{ productId: product.id, quantity: 1 }])), 201).json;
    const out = {};
    const draft = await mk();
    out['Taslak→Fatura'] = (await s.post('/api/invoices/from-order', { salesOrderId: draft.id, warehouseId: warehouse.id })).status;
    const cancelled = await mk();
    await s.put(`/api/salesorders/${cancelled.id}/cancel`, {});
    out['İptal→Onay'] = (await s.put(`/api/salesorders/${cancelled.id}/confirm`, {})).status;
    out['İptal→Fatura'] = (await s.post('/api/invoices/from-order', { salesOrderId: cancelled.id, warehouseId: warehouse.id })).status;
    out['İptal→İptal (tekrar)'] = (await s.put(`/api/salesorders/${cancelled.id}/cancel`, {})).status;
    out['İptal→Sevkiyat'] = (await s.put(`/api/salesorders/${cancelled.id}/fulfillment-status`, { status: 1 })).status;
    const invoiced = await mk();
    await s.put(`/api/salesorders/${invoiced.id}/confirm`, {});
    const inv = expectStatus(await s.post('/api/invoices/from-order', { salesOrderId: invoiced.id, warehouseId: warehouse.id }), 201).json;
    await s.put(`/api/invoices/${inv.id}/issue`, {});
    out['Faturalandı→Onay'] = (await s.put(`/api/salesorders/${invoiced.id}/confirm`, {})).status;
    out['Faturalandı→İptal'] = (await s.put(`/api/salesorders/${invoiced.id}/cancel`, {})).status;
    out['Faturalandı→2. fatura'] = (await s.post('/api/invoices/from-order', { salesOrderId: invoiced.id, warehouseId: warehouse.id })).status;
    const draftInv = expectStatus(await s.post('/api/invoices', invoiceBody(c.id, warehouse.id, [{ productId: product.id, quantity: 1 }])), 201).json;
    out['Taslak fatura→İptal'] = (await s.put(`/api/invoices/${draftInv.id}/cancel`, {})).status;
    record('KURAL-04', { transitions: out });
    for (const [k, v] of Object.entries(out)) {
        if (k === 'İptal→İptal (tekrar)') continue; // idempotent kabul edilebilir
        assert.ok(v >= 400 && v < 500, `${k} reddedilmeli, ${v} geldi`);
    }
});

test('KURAL-05: pasif ürün siparişe/faturaya eklenemez, aramada görünmez', async () => {
    const s = await admin();
    const wh = await createWarehouse(s);
    const p = await createProduct(s);
    const c = await createCustomer(s);
    expectStatus(await s.del(`/api/products/${p.id}?reason=e2e`), [200, 204]);
    const order = await s.post('/api/salesorders', orderBody(c.id, wh.id, [{ productId: p.id, quantity: 1 }]));
    const invoice = await s.post('/api/invoices', invoiceBody(c.id, wh.id, [{ productId: p.id, quantity: 1 }]));
    const search = await s.get(`/api/products/search?searchTerm=${encodeURIComponent(p.code)}&pageSize=10`);
    const inSearch = (search.json || []).some((x) => x.id === p.id);
    record('KURAL-05', { order: order.status, invoice: invoice.status, searchStatus: search.status, inactiveInSearch: inSearch });
    assert.ok(order.status >= 400 && invoice.status >= 400, `pasif ürünle sipariş/fatura oluşmamalı (${order.status}/${invoice.status})`);
    assert.ok(!inSearch, 'pasif ürün aramada çıkmamalı');
});

test('TUTARLILIK-01: Product.StockQuantity = depolardaki StockLevel toplamı', async () => {
    const s = await admin();
    const mismatches = [];
    let checked = 0;
    for (let page = 1; page <= 5; page++) {
        const res = await s.get(`/api/products?pageSize=50&pageNumber=${page}`);
        for (const p of res.json?.items || []) {
            const levels = (await s.get(`/api/products/${p.id}/stock-levels`)).json || [];
            const sum = levels.reduce((a, l) => a + l.quantity, 0);
            checked++;
            if (sum !== p.stockQuantity) mismatches.push({ id: p.id, code: p.code, stockQuantity: p.stockQuantity, levelsSum: sum });
        }
        if (!res.json?.hasNextPage) break;
    }
    record('TUTARLILIK-01', { checked, mismatches: mismatches.slice(0, 20), mismatchCount: mismatches.length });
    assert.equal(mismatches.length, 0, `${mismatches.length}/${checked} üründe toplam stok depo stoklarıyla uyuşmuyor`);
});

test('TUTARLILIK-02: dashboard sayıları rapor ve listelerle tutarlı', async () => {
    const s = await admin();
    const dash = (await s.get('/api/dashboard/summary')).json;
    const products = (await s.get('/api/products?pageSize=1')).json;
    const low = (await s.get('/api/reports/low-stock?pageSize=1')).json;
    const warehouses = (await s.get('/api/warehouses')).json;
    const categories = (await s.get('/api/categories')).json;
    const pick = (o, re) => Object.entries(o || {}).filter(([k]) => re.test(k)).map(([k, v]) => `${k}=${v}`).join(', ');
    record('TUTARLILIK-02', {
        dashboard: dash, productsTotal: products?.totalCount, lowStockTotal: low?.totalCount,
        warehouses: warehouses?.length, categories: categories?.length,
        comparedFields: { products: pick(dash, /product/i), lowStock: pick(dash, /low/i), warehouses: pick(dash, /warehouse/i), categories: pick(dash, /categor/i) },
    });
    const field = (re) => Number(Object.entries(dash || {}).find(([k]) => re.test(k))?.[1]);
    if (!Number.isNaN(field(/^totalProducts?$/i))) assert.equal(field(/^totalProducts?$/i), products.totalCount, 'ürün sayısı');
    if (!Number.isNaN(field(/^lowStock(Count|Products)?$/i))) assert.equal(field(/^lowStock(Count|Products)?$/i), low.totalCount, 'düşük stok sayısı');
});

test('SINIR-01: liste uçlarında azami sayfa boyutu', async () => {
    const s = await admin();
    const out = {};
    for (const path of ['/api/products', '/api/customers', '/api/invoices', '/api/salesorders', '/api/stock-movements', '/api/reports/stock-levels', '/api/users/activity-log']) {
        const res = await s.get(`${path}?pageSize=100000`);
        out[path] = { status: res.status, returned: res.json?.items?.length ?? res.json?.logs?.length ?? (Array.isArray(res.json) ? res.json.length : null), total: res.json?.totalCount, kb: Math.round(res.text.length / 1024), ms: Math.round(res.ms) };
    }
    record('SINIR-01', out);
    for (const [p, v] of Object.entries(out)) assert.ok((v.returned ?? 0) <= 500, `${p} sayfa boyutunu sınırlamıyor: ${v.returned} kayıt`);
});

test('IDOR-01: kullanıcı başkasının bildirimini okundu yapamamalı', async () => {
    const s = await admin();
    const sales = await createUserSession(s, 'Sales');
    const adminNotifs = (await s.get('/api/notifications?take=50&includeRead=false')).json || [];
    const target = adminNotifs.find((n) => !n.isRead && n.userId && n.userId !== sales.userId) || adminNotifs[0];
    if (!target) { record('IDOR-01', { skipped: 'admin bildirimi yok' }); return; }
    const res = await sales.put(`/api/notifications/${target.id}/read`, {});
    const stillUnread = ((await s.get('/api/notifications?take=50&includeRead=false')).json || []).some((n) => n.id === target.id);
    record('IDOR-01', { status: res.status, targetWasBroadcast: !target.userId, adminStillUnread: stillUnread });
    if (target.userId) assert.ok(stillUnread, 'satış kullanıcısı admin’in bildirimini okundu yapabildi');
});
