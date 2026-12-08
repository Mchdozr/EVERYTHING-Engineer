// Eşzamanlılık ve veri bütünlüğü testleri.
// Her senaryo aynı kayda N isteği aynı anda gönderir ve ardından değişmezleri (invariant) doğrular:
//   stok >= 0, rezerve >= 0, rezerve <= stok, hareket defteri toplamı = stok, numaralar benzersiz, 500 yok.
import test from 'node:test';
import assert from 'node:assert/strict';
import {
    admin, request, uid, MovementType, createCustomer, createWarehouse, createCategory, createProduct, createUserSession,
    moveStock, stockLevel, stockedProduct, orderBody, invoiceBody, expectStatus, burst, countBy,
} from './lib/api.mjs';
import { config } from './lib/config.mjs';
import { record, percentile } from './lib/findings.mjs';

const N = config.concurrency;

function summarize(results) {
    return {
        statuses: countBy(results, (r) => r.status),
        messages: countBy(results.filter((r) => r.status >= 400), (r) => (r.text || '').replace(/[0-9]+/g, '#').slice(0, 90)),
        p50: percentile(results.map((r) => r.ms), 50),
        p95: percentile(results.map((r) => r.ms), 95),
        max: percentile(results.map((r) => r.ms), 100),
    };
}

async function ledgerNet(s, productId, warehouseId) {
    // Liste ucu sayfa başına en fazla 200 kayıt döner (fazlası istenirse 50): tüm sayfalar okunur.
    const items = [];
    for (let page = 1; ; page++) {
        const res = await s.get(`/api/stock-movements?productId=${productId}&pageSize=200&pageNumber=${page}`);
        const batch = res.json?.items || [];
        items.push(...batch);
        if (batch.length === 0 || items.length >= (res.json?.totalCount ?? 0)) break;
    }
    return items.reduce((acc, m) => {
        if (m.movementType === MovementType.Transfer) {
            if (m.warehouseId === warehouseId) return acc - m.quantity;
            if (m.destinationWarehouseId === warehouseId) return acc + m.quantity;
            return acc;
        }
        if (m.warehouseId !== warehouseId) return acc;
        const sign = { [MovementType.In]: 1, [MovementType.Out]: -1, [MovementType.Return]: 1, [MovementType.Sale]: -1 }[m.movementType];
        return sign ? acc + sign * m.quantity : acc;
    }, 0);
}

test(`CONC-01: aynı ürüne ${N} paralel stok çıkışı (stok 10)`, async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 10 });
    const results = await burst(N, () => moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Out, quantity: 1 }));
    const ok = results.filter((r) => r.status === 201 || r.status === 200).length;
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const net = await ledgerNet(s, product.id, warehouse.id);
    const summary = summarize(results);
    record('CONC-01', { parallel: N, initial: 10, succeeded: ok, finalQuantity: lvl.quantity, ledgerNet: net, ...summary,
        spuriousFailures: lvl.quantity > 0 ? results.filter((r) => r.status >= 400).length : 0 });
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.ok(lvl.quantity >= 0, 'stok negatife düşmemeli');
    assert.equal(lvl.quantity, 10 - ok, 'kayıp güncelleme olmamalı');
    assert.equal(net, lvl.quantity, 'hareket defteri stokla tutarlı olmalı');
    assert.equal(ok, Math.min(10, N), `stok yeterliyken çakışma yüzünden reddedilen istek olmamalı (başarılı ${ok}/${Math.min(10, N)})`);
});

test(`CONC-02: aynı ürüne ${N} paralel stok girişi`, async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 0 });
    const results = await burst(N, () => moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.In, quantity: 1 }));
    const ok = results.filter((r) => r.status === 201 || r.status === 200).length;
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const summary = summarize(results);
    record('CONC-02', { parallel: N, succeeded: ok, finalQuantity: lvl.quantity, ...summary });
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.equal(lvl.quantity, ok, 'kayıp güncelleme olmamalı');
    assert.equal(ok, N, `stok girişleri çakışma yüzünden reddedilmemeli (başarılı ${ok}/${N})`);
});

test('CONC-03: rezervasyon yarışı — 10 taslak sipariş aynı anda onaylanır (stok 3)', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 3 });
    const customer = await createCustomer(s);
    const drafts = [];
    for (let i = 0; i < 10; i++) {
        const r = await s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1 }]));
        if (r.status === 201) drafts.push(r.json.id);
    }
    const results = await burst(drafts.length, (i) => s.put(`/api/salesorders/${drafts[i]}/confirm`, {}));
    const ok = results.filter((r) => r.status === 204 || r.status === 200).length;
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const summary = summarize(results);
    record('CONC-03', { draftsCreated: drafts.length, confirmed: ok, ...lvl, ...summary });
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.ok(lvl.reserved <= lvl.quantity, `rezerve (${lvl.reserved}) stoku (${lvl.quantity}) aşmamalı`);
    assert.equal(lvl.reserved, ok, 'rezerve miktar onaylanan sipariş sayısına eşit olmalı');
    assert.equal(ok, 3, `tam 3 sipariş onaylanmalı (başarılı ${ok})`);
    for (const id of drafts) await s.put(`/api/salesorders/${id}/cancel`, {});
});

test('CONC-04: aynı siparişe çift tıklama — 10 paralel onay', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 10 });
    const customer = await createCustomer(s);
    const order = expectStatus(await s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 4 }])), 201).json;
    const results = await burst(10, () => s.put(`/api/salesorders/${order.id}/confirm`, {}));
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const summary = summarize(results);
    record('CONC-04', { ...summary, reservedAfter: lvl.reserved });
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.equal(lvl.reserved, 4, 'rezervasyon bir kez yapılmalı');
    const okCount = (summary.statuses[204] || 0) + (summary.statuses[200] || 0);
    assert.equal(okCount, 1, `yalnızca bir onay başarılı olmalı (${okCount})`);
});

test('CONC-05: aynı onaylı siparişe 10 paralel iptal', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 10 });
    const customer = await createCustomer(s);
    const order = expectStatus(await s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 4 }])), 201).json;
    expectStatus(await s.put(`/api/salesorders/${order.id}/confirm`, {}), [200, 204]);
    const results = await burst(10, () => s.put(`/api/salesorders/${order.id}/cancel`, {}));
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const summary = summarize(results);
    record('CONC-05', { ...summary, reservedAfter: lvl.reserved, quantityAfter: lvl.quantity });
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.equal(lvl.reserved, 0);
    assert.equal(lvl.quantity, 10);
});

test(`CONC-06: ${N} paralel fatura oluşturma — numaralar benzersiz, hata yok`, async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 1000 });
    const customer = await createCustomer(s);
    const results = await burst(N, () => s.post('/api/invoices', invoiceBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1 }])));
    const created = results.filter((r) => r.status === 201).map((r) => r.json);
    const numbers = created.map((i) => i.invoiceNumber);
    const summary = summarize(results);
    record('CONC-06', { parallel: N, created: created.length, uniqueNumbers: new Set(numbers).size, ...summary });
    for (const inv of created) await s.del(`/api/invoices/${inv.id}`);
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.equal(new Set(numbers).size, numbers.length, 'fatura numaraları benzersiz olmalı');
    assert.equal(created.length, N, `tüm faturalar oluşturulabilmeli (${created.length}/${N})`);
});

test(`CONC-07: ${N} paralel sipariş oluşturma — numaralar benzersiz`, async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 1000 });
    const customer = await createCustomer(s);
    const results = await burst(N, () => s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1 }])));
    const created = results.filter((r) => r.status === 201).map((r) => r.json);
    const summary = summarize(results);
    record('CONC-07', { parallel: N, created: created.length, uniqueNumbers: new Set(created.map((o) => o.orderNumber)).size, ...summary });
    for (const o of created) await s.put(`/api/salesorders/${o.id}/cancel`, {});
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.equal(new Set(created.map((o) => o.orderNumber)).size, created.length);
    assert.equal(created.length, N, `tüm siparişler oluşturulabilmeli (${created.length}/${N})`);
});

test('CONC-08: aynı faturaya 10 paralel "kes" — stok bir kez düşer', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 5 });
    const customer = await createCustomer(s);
    const inv = expectStatus(await s.post('/api/invoices', invoiceBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 2 }])), 201).json;
    const results = await burst(10, () => s.put(`/api/invoices/${inv.id}/issue`, {}));
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const summary = summarize(results);
    record('CONC-08', { ...summary, quantityAfter: lvl.quantity });
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.equal(lvl.quantity, 3, 'stok yalnızca bir kez düşmeli');
});

test('CONC-09: kesilmiş faturaya 10 paralel iptal — stok bir kez iade edilir', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 5 });
    const customer = await createCustomer(s);
    const inv = expectStatus(await s.post('/api/invoices', invoiceBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 2 }])), 201).json;
    expectStatus(await s.put(`/api/invoices/${inv.id}/issue`, {}), [200, 204]);
    const results = await burst(10, () => s.put(`/api/invoices/${inv.id}/cancel`, {}));
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const summary = summarize(results);
    record('CONC-09', { ...summary, quantityAfter: lvl.quantity });
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.equal(lvl.quantity, 5, 'stok yalnızca bir kez iade edilmeli');
});

test(`CONC-10: Hızlı Satış yarışı — ${N} kasiyer son 5 ürünü aynı anda satar`, async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 5 });
    const customer = await createCustomer(s);
    const results = await burst(N, async () => {
        const created = await s.post('/api/invoices', invoiceBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1 }]));
        if (created.status !== 201) return { ...created, phase: 'create' };
        const issued = await s.put(`/api/invoices/${created.json.id}/issue`, {});
        return { ...issued, phase: 'issue', invoiceId: created.json.id };
    });
    const sold = results.filter((r) => r.phase === 'issue' && (r.status === 204 || r.status === 200)).length;
    const orphanDrafts = results.filter((r) => r.phase === 'issue' && r.status >= 400);
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const summary = summarize(results);
    record('CONC-10', { parallel: N, sold, orphanDrafts: orphanDrafts.length, quantityAfter: lvl.quantity, ...summary });
    for (const r of orphanDrafts) await s.del(`/api/invoices/${r.invoiceId}`);
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.ok(lvl.quantity >= 0, 'stok negatife düşmemeli');
    assert.equal(lvl.quantity, 5 - sold);
    assert.equal(sold, 5, `stok varken çakışma yüzünden satış kaybedilmemeli (satılan ${sold}/5)`);
});

test('CONC-11: depo transferi başka siparişin rezervasyonunu tüketmemeli', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 10 });
    const w2 = await createWarehouse(s);
    const customer = await createCustomer(s);
    const order = expectStatus(await s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 8 }])), 201).json;
    expectStatus(await s.put(`/api/salesorders/${order.id}/confirm`, {}), [200, 204]);
    const transfer = await moveStock(s, { productId: product.id, warehouseId: warehouse.id, destinationWarehouseId: w2.id, type: MovementType.Transfer, quantity: 5 });
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const inv = await s.post('/api/invoices/from-order', { salesOrderId: order.id, warehouseId: warehouse.id });
    const issue = inv.status === 201 ? await s.put(`/api/invoices/${inv.json.id}/issue`, {}) : null;
    record('CONC-11', { transferStatus: transfer.status, transferBody: transfer.text.slice(0, 120), afterTransfer: lvl, orderInvoiceIssue: issue?.status, issueBody: issue?.text?.slice(0, 160) });
    assert.equal(transfer.status, 400, `kullanılabilir stok 2 iken 5 adet transfer reddedilmeli, ${transfer.status}`);
});

test('CONC-12: aynı refresh token ile 2 paralel yenileme (iki sekme senaryosu)', async () => {
    const s = await admin();
    const user = await createUserSession(s, 'Sales');
    const results = await burst(2, () => request('POST', '/api/auth/refresh', { body: { refreshToken: user.refreshToken } }));
    const winner = results.find((r) => r.status === 200);
    const followUp = winner ? await request('POST', '/api/auth/refresh', { body: { refreshToken: winner.json.refreshToken } }) : null;
    record('CONC-12', { statuses: results.map((r) => r.status), followUpRefreshWithWinnerToken: followUp?.status,
        note: 'Yarışı kaybeden sekme "token reuse" algılanırsa kullanıcının TÜM oturumları iptal edilir.' });
    assert.ok(results.some((r) => r.status === 200), 'en az bir yenileme başarılı olmalı');
    assert.equal(followUp?.status, 200, 'yarışı kazanan sekmenin yeni token’ı geçerli kalmalı (aksi halde iki sekmeli kullanıcı oturumdan atılır)');
});

test('CONC-13: aynı kullanıcı adı / ürün kodu / kategori adı ile paralel oluşturma — 500 olmamalı', async () => {
    const s = await admin();
    const uname = uid('dup').toLowerCase();
    const users = await burst(8, (i) => s.post('/api/users', { username: uname, email: `${uname}${i}@example.com`, password: config.userPassword, role: 'User', permissions: { canViewSettingsProfile: true } }));
    const code = uid('DUP');
    const cat = await createCategory(s);
    const products = await burst(8, () => s.post('/api/products', { code, name: 'dup', categoryId: cat.id, unitPrice: 1, minStockLevel: 0 }));
    const catName = uid('DUPKAT');
    const cats = await burst(8, () => s.post('/api/categories', { name: catName, description: 'x' }));
    const whCode = uid('DUPWH').slice(0, 20);
    const whs = await burst(8, () => s.post('/api/warehouses', { name: uid('W'), code: whCode, address: 'x' }));
    const out = {
        users: countBy(users, (r) => r.status), products: countBy(products, (r) => r.status),
        categories: countBy(cats, (r) => r.status), warehouses: countBy(whs, (r) => r.status),
    };
    record('CONC-13', out);
    for (const [k, v] of Object.entries(out)) {
        assert.equal((v[201] || 0) + (v[200] || 0), 1, `${k}: tam bir kayıt oluşmalı ${JSON.stringify(v)}`);
        assert.ok(!v[500], `${k}: 500 yerine 409/400 dönmeli ${JSON.stringify(v)}`);
    }
});

test('CONC-14: aynı ürüne 10 paralel güncelleme — çakışma 409 ile yönetilmeli', async () => {
    const s = await admin();
    const p = await createProduct(s);
    const results = await burst(10, (i) => s.put(`/api/products/${p.id}`, {
        code: p.code, name: `${p.name} v${i}`, description: `v${i}`, barcode: null, categoryId: p.categoryId, unitPrice: 100 + i, minStockLevel: 0,
    }));
    const after = (await s.get(`/api/products/${p.id}`)).json;
    const summary = summarize(results);
    record('CONC-14', { ...summary, finalName: after.name, finalPrice: after.unitPrice,
        note: 'Son yazan kazanır mı (lost update) yoksa sürüm kontrolü (rowversion/ETag) var mı?' });
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
});

test('CONC-15: karma yük (kaos) sonrası değişmezler korunur', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 30 });
    const customer = await createCustomer(s);
    const orders = [];
    const ops = Array.from({ length: 60 }, (_, i) => i);
    const results = await burst(ops.length, async (i) => {
        switch (i % 6) {
            case 0: return moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.In, quantity: 2 });
            case 1: return moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Out, quantity: 1 });
            case 2: {
                const o = await s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1 }]));
                if (o.status !== 201) return o;
                orders.push(o.json.id);
                return s.put(`/api/salesorders/${o.json.id}/confirm`, {});
            }
            case 3: {
                const inv = await s.post('/api/invoices', invoiceBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1 }]));
                if (inv.status !== 201) return inv;
                const r = await s.put(`/api/invoices/${inv.json.id}/issue`, {});
                if (r.status >= 400) await s.del(`/api/invoices/${inv.json.id}`);
                return r;
            }
            case 4: return moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Return, quantity: 1 });
            default: {
                const id = orders[Math.floor(Math.random() * Math.max(1, orders.length))];
                return id ? s.put(`/api/salesorders/${id}/cancel`, {}) : moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.In, quantity: 1 });
            }
        }
    });
    const lvl = await stockLevel(s, product.id, warehouse.id);
    const net = await ledgerNet(s, product.id, warehouse.id);
    let openReserved = 0;
    for (const id of orders) {
        const o = (await s.get(`/api/salesorders/${id}`)).json;
        if (o.status === 2) openReserved += o.items.filter((it) => it.productId === product.id).reduce((a, it) => a + it.quantity, 0);
    }
    const summary = summarize(results);
    record('CONC-15', { operations: ops.length, ...summary, final: lvl, ledgerNet: net, openReservedFromOrders: openReserved });
    assert.ok(!summary.statuses[500], '500 hatası olmamalı');
    assert.ok(lvl.quantity >= 0 && lvl.reserved >= 0 && lvl.reserved <= lvl.quantity, `değişmezler bozuldu: ${JSON.stringify(lvl)}`);
    assert.equal(net, lvl.quantity, 'hareket defteri toplamı stokla eşit olmalı');
    assert.equal(lvl.reserved, openReserved, 'rezerve miktar açık (onaylı) siparişlerin toplamına eşit olmalı');
});
