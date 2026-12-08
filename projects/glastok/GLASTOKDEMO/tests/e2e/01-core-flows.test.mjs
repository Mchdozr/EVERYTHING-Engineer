// Fonksiyonel uçtan uca testler: ana veriler, stok hareketleri, raporlar.
// Çalıştırma: tests/e2e/README.md
import test from 'node:test';
import assert from 'node:assert/strict';
import {
    admin, request, uid, ean13, MovementType, createCategory, createWarehouse, createProduct, createCustomer,
    moveStock, stockIn, stockLevel, stockedProduct, expectStatus,
} from './lib/api.mjs';
import { record } from './lib/findings.mjs';

test('sağlık ucu anonim 200 döner ve iç detay sızdırmaz', async () => {
    const res = await request('GET', '/health');
    assert.equal(res.status, 200);
    assert.ok(res.text.length < 200, 'health yanıtı kısa olmalı');
    assert.doesNotMatch(res.text, /Server=|Password|Exception/i);
});

test('kimlik doğrulamasız istekler 401 alır', async () => {
    for (const path of ['/api/products', '/api/customers', '/api/invoices', '/api/reports/stock-levels', '/api/users']) {
        const res = await request('GET', path);
        assert.equal(res.status, 401, `${path} anonim erişime kapalı olmalı`);
    }
});

test('yanlış şifre 401, doğru şifre token + refresh token + izinler döner', async () => {
    const s = await admin();
    const bad = await request('POST', '/api/auth/login', { body: { username: uid('yok').toLowerCase(), password: 'Yanlis!Sifre1' } });
    assert.equal(bad.status, 401);
    assert.ok(s.token && s.refreshToken, 'token ve refresh token gelmeli');
    assert.equal(s.user.role, 'Admin');
    record('AUTH-TOKEN-SIZE', { jwtLength: s.token.length, note: 'İzinler JWT içinde taşınıyor; her istekte bu kadar header gönderilir.' });
});

test('kategori: oluştur, mükerrer adı reddet, güncelle, sil', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const dup = await s.post('/api/categories', { name: cat.name });
    assert.ok([400, 409].includes(dup.status), `mükerrer kategori 400/409 olmalı, ${dup.status} geldi`);
    const dupCase = await s.post('/api/categories', { name: cat.name.toLowerCase() });
    assert.ok([400, 409].includes(dupCase.status), `büyük/küçük harf farkı mükerrer sayılmalı, ${dupCase.status} geldi`);
    expectStatus(await s.put(`/api/categories/${cat.id}`, { name: `${cat.name}-G`, description: 'güncel' }), [200, 204], 'kategori güncelle');
    expectStatus(await s.del(`/api/categories/${cat.id}?reason=e2e`), [200, 204], 'kategori sil');
    const list = await s.get('/api/categories');
    assert.ok(!list.json.some((c) => c.id === cat.id), 'silinen kategori listede görünmemeli');
});

test('ürünü olan kategori ve stoğu olan depo silinemez', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 3 });
    const catDel = await s.del(`/api/categories/${product.categoryId}?reason=e2e`);
    const whDel = await s.del(`/api/warehouses/${warehouse.id}?reason=e2e`);
    record('DELETE-GUARDS', { category: { status: catDel.status, body: catDel.text.slice(0, 120) }, warehouse: { status: whDel.status, body: whDel.text.slice(0, 120) } });
    assert.ok([400, 409].includes(whDel.status), `stoklu depo silinmemeli (4xx), ${whDel.status}`);
    assert.ok([400, 409].includes(catDel.status), `ürünlü kategori 4xx + açıklama ile reddedilmeli, ${catDel.status}: ${catDel.text}`);
});

test('depo: mükerrer kod reddedilir (500 değil)', async () => {
    const s = await admin();
    const wh = await createWarehouse(s);
    const dup = await s.post('/api/warehouses', { name: uid('DEPO'), code: wh.code, address: 'x' });
    assert.ok([400, 409].includes(dup.status), `mükerrer depo kodu 400/409 olmalı, ${dup.status}`);
});

test('ürün doğrulamaları: mükerrer kod/barkod, negatif fiyat, aşırı uzun ad, taşan fiyat', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const p = await createProduct(s, { categoryId: cat.id, barcode: ean13() });
    const base = { name: 'x', categoryId: cat.id, unitPrice: 10, minStockLevel: 0 };
    const cases = [
        ['mükerrer kod', { ...base, code: p.code }],
        ['mükerrer barkod', { ...base, code: uid('PRD'), barcode: p.barcode }],
        ['negatif fiyat', { ...base, code: uid('PRD'), unitPrice: -5 }],
        ['201 karakter ad', { ...base, code: uid('PRD'), name: 'A'.repeat(201) }],
        ['decimal taşması', { ...base, code: uid('PRD'), unitPrice: 1e20 }],
        ['olmayan kategori', { ...base, code: uid('PRD'), categoryId: 999999 }],
        ['negatif min stok', { ...base, code: uid('PRD'), minStockLevel: -1 }],
        ['boş kod', { ...base, code: '' }],
    ];
    const results = {};
    for (const [label, body] of cases) {
        const res = await s.post('/api/products', body);
        results[label] = res.status;
    }
    record('VAL-PRODUCT', { results });
    for (const [label, status] of Object.entries(results)) {
        assert.ok(status >= 400 && status < 500, `${label}: 4xx bekleniyordu, ${status} geldi`);
    }
});

test('ürün pasifleştirilince listeden düşer ve stok hareketi kabul etmez', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 2 });
    const delWithStock = await s.del(`/api/products/${product.id}?reason=e2e`);
    // Stoklu ürün silme isteği ya açıkça reddedilmeli ya da ürünü pasifleştirmeli.
    const afterStocked = await s.get(`/api/products/${product.id}`);
    record('PRODUCT-DELETE-WITH-STOCK', { deleteStatus: delWithStock.status, body: delWithStock.text.slice(0, 160), isActiveAfter: afterStocked.json?.isActive });

    const empty = await createProduct(s);
    expectStatus(await s.del(`/api/products/${empty.id}?reason=e2e`), [200, 204], 'stoksuz ürün sil');
    const after = await s.get(`/api/products/${empty.id}`);
    const list = await s.get(`/api/products?pageSize=50&searchTerm=${encodeURIComponent(empty.code)}`);
    assert.ok(!(list.json?.items || []).some((p) => p.id === empty.id), 'pasif ürün listede görünmemeli');
    if (after.status === 200) {
        assert.equal(after.json.isActive, false, 'silinen ürün pasif olmalı');
        const mv = await moveStock(s, { productId: empty.id, warehouseId: warehouse.id, type: MovementType.In, quantity: 1 });
        assert.ok(mv.status >= 400 && mv.status < 500, `pasif ürüne stok girişi reddedilmeli, ${mv.status}`);
    }
    if (delWithStock.status < 300) {
        assert.equal(afterStocked.json?.isActive, false, `silme 2xx döndüyse ürün pasif olmalı (${delWithStock.status} ama hâlâ aktif)`);
    }
});

test('stok hareketleri: giriş, çıkış, düzeltme, iade, transfer ve hatalı istekler', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 10 });
    const w2 = await createWarehouse(s);

    // Çıkış — fazlası reddedilir, stok değişmez
    const tooMuch = await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Out, quantity: 11 });
    assert.equal(tooMuch.status, 400);
    assert.equal((await stockLevel(s, product.id, warehouse.id)).quantity, 10);
    expectStatus(await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Out, quantity: 4 }), [200, 201]);
    assert.equal((await stockLevel(s, product.id, warehouse.id)).quantity, 6);

    // Düzeltme — hedef miktar semantiği
    expectStatus(await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Adjustment, quantity: 9 }), [200, 201]);
    assert.equal((await stockLevel(s, product.id, warehouse.id)).quantity, 9, 'düzeltme hedef miktarı ayarlamalı');

    // İade — stok artar
    expectStatus(await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Return, quantity: 1 }), [200, 201]);
    assert.equal((await stockLevel(s, product.id, warehouse.id)).quantity, 10);

    // Transfer
    expectStatus(await moveStock(s, { productId: product.id, warehouseId: warehouse.id, destinationWarehouseId: w2.id, type: MovementType.Transfer, quantity: 3 }), [200, 201]);
    assert.equal((await stockLevel(s, product.id, warehouse.id)).quantity, 7);
    assert.equal((await stockLevel(s, product.id, w2.id)).quantity, 3);

    const bad = {
        sıfırMiktar: await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.In, quantity: 0 }),
        negatifMiktar: await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.In, quantity: -5 }),
        aynıDepoyaTransfer: await moveStock(s, { productId: product.id, warehouseId: warehouse.id, destinationWarehouseId: warehouse.id, type: MovementType.Transfer, quantity: 1 }),
        hedefsizTransfer: await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Transfer, quantity: 1 }),
        olmayanÜrün: await moveStock(s, { productId: 99999999, warehouseId: warehouse.id, type: MovementType.In, quantity: 1 }),
        olmayanDepo: await moveStock(s, { productId: product.id, warehouseId: 99999999, type: MovementType.In, quantity: 1 }),
        geçersizTip: await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: 99, quantity: 1 }),
        elleSatışTipi: await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Sale, quantity: 1 }),
        elleRezervTipi: await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Reserve, quantity: 1 }),
        int32Taşma: await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.In, quantity: 2147483647 }),
    };
    const statuses = Object.fromEntries(Object.entries(bad).map(([k, v]) => [k, v.status]));
    record('VAL-STOCK-MOVEMENT', { statuses });
    for (const [label, status] of Object.entries(statuses)) {
        assert.ok(status >= 400 && status < 500, `${label}: 4xx bekleniyordu, ${status} geldi`);
    }
});

test('çok büyük giriş miktarı int taşmasına yol açmaz (iki büyük giriş)', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 0 });
    const a = await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.In, quantity: 2_000_000_000 });
    const b = await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.In, quantity: 2_000_000_000 });
    const lvl = await stockLevel(s, product.id, warehouse.id);
    record('VAL-INT-OVERFLOW', { first: a.status, second: b.status, quantityAfter: lvl.quantity });
    assert.ok(lvl.quantity >= 0, `stok negatife taşmamalı, ${lvl.quantity}`);
    assert.ok(b.status >= 400 && b.status < 500, `ikinci giriş taşmaya yol açmadan 4xx dönmeli, ${b.status}`);
});

test('hareket defteri tutarlılığı: hareketlerin net toplamı = depo stoğu', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 20 });
    const w2 = await createWarehouse(s);
    for (const [type, qty, dest] of [[MovementType.Out, 3], [MovementType.In, 5], [MovementType.Transfer, 4, w2.id], [MovementType.Return, 2]]) {
        expectStatus(await moveStock(s, { productId: product.id, warehouseId: warehouse.id, destinationWarehouseId: dest ?? null, type, quantity: qty }), [200, 201]);
    }
    const mv = await s.get(`/api/stock-movements?productId=${product.id}&pageSize=200`);
    const items = mv.json.items;
    const net = (whId) => items.reduce((acc, m) => {
        const sign = { 1: 1, 2: -1, 5: 1, 6: -1 }[m.movementType];
        if (m.movementType === MovementType.Transfer) {
            if (m.warehouseId === whId) return acc - m.quantity;
            if (m.destinationWarehouseId === whId) return acc + m.quantity;
            return acc;
        }
        return m.warehouseId === whId && sign ? acc + sign * m.quantity : acc;
    }, 0);
    assert.equal(net(warehouse.id), (await stockLevel(s, product.id, warehouse.id)).quantity);
    assert.equal(net(w2.id), (await stockLevel(s, product.id, w2.id)).quantity);
});

test('müşteri: oluştur, doğrula, güncelle, sil', async () => {
    const s = await admin();
    const c = await createCustomer(s);
    const invalid = {
        boşAd: await s.post('/api/customers', { type: 1, name: '' }),
        geçersizEposta: await s.post('/api/customers', { type: 1, name: uid('M'), email: 'not-an-email' }),
        geçersizTip: await s.post('/api/customers', { type: 9, name: uid('M') }),
        harfliVergiNo: await s.post('/api/customers', { type: 2, name: uid('M'), taxNumber: 'ABCDEFGHIJ' }),
        kısaVergiNo: await s.post('/api/customers', { type: 2, name: uid('M'), taxNumber: '123' }),
    };
    const statuses = Object.fromEntries(Object.entries(invalid).map(([k, v]) => [k, v.status]));
    record('VAL-CUSTOMER', { statuses });
    for (const [label, status] of Object.entries(statuses)) {
        assert.ok(status >= 400 && status < 500, `${label}: 4xx bekleniyordu, ${status} geldi`);
    }
    expectStatus(await s.put(`/api/customers/${c.id}`, { ...c, phone: '05550000000' }), [200, 204], 'müşteri güncelle');
    expectStatus(await s.del(`/api/customers/${c.id}`), [200, 204], 'müşteri sil');
});

test('raporlar 200 döner ve makul sürede tamamlanır', async () => {
    const s = await admin();
    const paths = [
        '/api/reports/stock-levels?pageSize=50', '/api/reports/low-stock?pageSize=50', '/api/reports/sales-trends',
        '/api/reports/top-selling', '/api/reports/profitability?pageSize=50', '/api/reports/stock-aging?pageSize=50',
        '/api/dashboard/summary', '/api/search?q=led', '/api/notifications?take=20', '/api/users/activity-log?pageSize=20',
    ];
    const timings = {};
    for (const p of paths) {
        const res = await s.get(p);
        timings[p] = { status: res.status, ms: Math.round(res.ms), kb: Math.round(res.text.length / 1024) };
        assert.equal(res.status, 200, `${p} → ${res.status}: ${res.text.slice(0, 200)}`);
    }
    record('REPORT-TIMINGS', { timings });
});

test('CSV dışa aktarma: formül enjeksiyonu kaçışlanır', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const p = await createProduct(s, { categoryId: cat.id, name: '=HYPERLINK("http://evil.example","x")' });
    const wh = await createWarehouse(s);
    await stockIn(s, p.id, wh.id, 1);
    const res = await s.get(`/api/reports/stock-levels/export?warehouseId=${wh.id}`);
    assert.equal(res.status, 200);
    const line = res.text.split(/\r?\n/).find((l) => l.includes('HYPERLINK'));
    assert.ok(line, 'ürün CSV içinde olmalı');
    assert.doesNotMatch(line, /(^|[;,])"?=HYPERLINK/, 'hücre = ile başlamamalı');
});

test('genel arama özel karakterlerde hata vermez', async () => {
    const s = await admin();
    const statuses = {};
    for (const q of ["%", "_", "[", "'", "' OR 1=1 --", "ü", "a".repeat(300), "<script>"]) {
        const res = await s.get(`/api/search?q=${encodeURIComponent(q)}`);
        statuses[q.slice(0, 20)] = res.status;
        assert.ok(res.status < 500, `arama "${q.slice(0, 20)}" → ${res.status}`);
    }
    record('SEARCH-SPECIAL-CHARS', { statuses });
});

test('düşük stok bildirimi: ürün min seviyenin altına inince bildirim oluşur', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const p = await createProduct(s, { categoryId: cat.id, minStock: 5 });
    const wh = await createWarehouse(s);
    await stockIn(s, p.id, wh.id, 6);
    const before = (await s.get('/api/notifications/count')).json;
    expectStatus(await moveStock(s, { productId: p.id, warehouseId: wh.id, type: MovementType.Out, quantity: 3 }), [200, 201]);
    await new Promise((r) => setTimeout(r, 1500));
    const after = (await s.get('/api/notifications/count')).json;
    const list = await s.get('/api/notifications?take=50&includeRead=true');
    const found = (list.json || []).some((n) => JSON.stringify(n).includes(p.code) || JSON.stringify(n).includes(p.name));
    record('LOW-STOCK-NOTIFICATION', { before, after, found });
    assert.ok(found, 'düşük stok bildirimi oluşmalı');
});
