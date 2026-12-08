// Satış siparişi → fatura yaşam döngüsü, rezervasyon ve stok etkileri.
import test from 'node:test';
import assert from 'node:assert/strict';
import {
    admin, MovementType, OrderStatus, InvoiceStatus, Fulfillment, createCustomer, createWarehouse, moveStock,
    stockLevel, stockedProduct, orderBody, invoiceBody, expectStatus,
} from './lib/api.mjs';
import { record } from './lib/findings.mjs';

async function confirmedOrder(s, { stock = 10, qty = 4, price = 100 } = {}) {
    const { product, warehouse } = await stockedProduct(s, { quantity: stock, price });
    const customer = await createCustomer(s);
    const order = expectStatus(await s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: qty, unitPrice: price }])), 201, 'sipariş').json;
    expectStatus(await s.put(`/api/salesorders/${order.id}/confirm`, {}), [200, 204], 'onay');
    return { product, warehouse, customer, order };
}

test('sipariş yaşam döngüsü: taslak → onay (rezerve) → fatura → kes → iptal (stok iadesi + yeniden rezerve)', async () => {
    const s = await admin();
    const { product, warehouse, order } = await confirmedOrder(s, { stock: 10, qty: 4 });
    assert.match(order.orderNumber, /^SIP-\d{4}-\d{5}$/);
    let lvl = await stockLevel(s, product.id, warehouse.id);
    assert.deepEqual([lvl.quantity, lvl.reserved, lvl.available], [10, 4, 6], 'onay rezerve etmeli');

    const inv = expectStatus(await s.post('/api/invoices/from-order', { salesOrderId: order.id, warehouseId: warehouse.id }), 201, 'siparişten fatura').json;
    assert.match(inv.invoiceNumber, /^FTR-\d{4}-\d{5}$/);
    assert.equal(inv.status, InvoiceStatus.Draft);
    const second = await s.post('/api/invoices/from-order', { salesOrderId: order.id, warehouseId: warehouse.id });
    assert.ok([400, 409].includes(second.status), `aktif faturası olan siparişe ikinci fatura reddedilmeli, ${second.status}`);

    expectStatus(await s.put(`/api/invoices/${inv.id}/issue`, {}), [200, 204], 'kes');
    lvl = await stockLevel(s, product.id, warehouse.id);
    assert.deepEqual([lvl.quantity, lvl.reserved], [6, 0], 'kesim rezervasyonu tüketmeli');
    assert.equal((await s.get(`/api/salesorders/${order.id}`)).json.status, OrderStatus.Invoiced);

    const delIssued = await s.del(`/api/invoices/${inv.id}`);
    assert.ok([400, 409].includes(delIssued.status), `kesilmiş fatura silinememeli, ${delIssued.status}`);

    expectStatus(await s.put(`/api/invoices/${inv.id}/cancel`, {}), [200, 204], 'iptal');
    lvl = await stockLevel(s, product.id, warehouse.id);
    assert.deepEqual([lvl.quantity, lvl.reserved], [10, 4], 'iptal stoğu iade edip yeniden rezerve etmeli');
    assert.equal((await s.get(`/api/salesorders/${order.id}`)).json.status, OrderStatus.Confirmed);

    const again = await s.put(`/api/invoices/${inv.id}/cancel`, {});
    assert.ok([400, 409].includes(again.status), `iptal edilmiş fatura tekrar iptal edilemez, ${again.status}`);
});

test('iptal sonrası yeniden faturalama: eski (iptal) fatura sipariş bağlantısını korumalı', async () => {
    const s = await admin();
    const { warehouse, order } = await confirmedOrder(s, { stock: 5, qty: 2 });
    const first = expectStatus(await s.post('/api/invoices/from-order', { salesOrderId: order.id, warehouseId: warehouse.id }), 201).json;
    expectStatus(await s.put(`/api/invoices/${first.id}/issue`, {}), [200, 204]);
    expectStatus(await s.put(`/api/invoices/${first.id}/cancel`, {}), [200, 204]);
    const re = await s.post('/api/invoices/from-order', { salesOrderId: order.id, warehouseId: warehouse.id });
    const oldAfter = (await s.get(`/api/invoices/${first.id}`)).json;
    record('REINVOICE-LINK', { reinvoiceStatus: re.status, cancelledInvoiceSalesOrderId: oldAfter.salesOrderId, expected: order.id });
    assert.equal(re.status, 201, `yeniden faturalama mümkün olmalı: ${re.text.slice(0, 200)}`);
    assert.equal(oldAfter.salesOrderId, order.id, 'iptal edilen fatura hangi siparişe ait olduğunu kaybetmemeli (denetim izi)');
});

test('stok kontrolleri: yetersiz stokla sipariş/onay reddedilir, kısmi rezervasyon kalmaz', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 3 });
    const customer = await createCustomer(s);
    // UI (SalesOrderEdit) stoktan büyük taslağı engelliyor; API'nin de aynı kuralı uygulayıp uygulamadığını kaydet.
    const tooBig = await s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 4 }]));
    if (tooBig.status === 201) await s.put(`/api/salesorders/${tooBig.json.id}/cancel`, {});

    const a = expectStatus(await s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 2 }])), 201).json;
    const b = await s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 2 }]));
    if (b.status === 201) await s.put(`/api/salesorders/${b.json.id}/cancel`, {});
    record('DRAFT-PENDING-CHECK', { overStockDraftStatus: tooBig.status, secondDraftStatus: b.status, note: 'API taslak siparişte stok/açık taslak kontrolü yapıyor mu? (UI yapıyor)' });

    // Taslak varken stok elle düşülür → onay başarısız olmalı ve rezervasyon 0 kalmalı
    expectStatus(await moveStock(s, { productId: product.id, warehouseId: warehouse.id, type: MovementType.Out, quantity: 2 }), [200, 201]);
    const conf = await s.put(`/api/salesorders/${a.id}/confirm`, {});
    const lvl = await stockLevel(s, product.id, warehouse.id);
    assert.equal(conf.status, 400, `stok yetmezken onay reddedilmeli, ${conf.status}`);
    assert.equal(lvl.reserved, 0, 'başarısız onay rezervasyon bırakmamalı');
});

test('sipariş iptali rezervasyonu serbest bırakır; faturalanmış sipariş iptal edilemez', async () => {
    const s = await admin();
    const { product, warehouse, order } = await confirmedOrder(s, { stock: 8, qty: 5 });
    expectStatus(await s.put(`/api/salesorders/${order.id}/cancel`, {}), [200, 204], 'iptal');
    assert.equal((await stockLevel(s, product.id, warehouse.id)).reserved, 0);
    const o2 = await confirmedOrder(s, { stock: 5, qty: 1 });
    const inv = expectStatus(await s.post('/api/invoices/from-order', { salesOrderId: o2.order.id, warehouseId: o2.warehouse.id }), 201).json;
    expectStatus(await s.put(`/api/invoices/${inv.id}/issue`, {}), [200, 204]);
    const cancelInvoiced = await s.put(`/api/salesorders/${o2.order.id}/cancel`, {});
    assert.ok([400, 409].includes(cancelInvoiced.status), `faturalanmış sipariş iptal edilememeli, ${cancelInvoiced.status}`);
});

test('POST /api/invoices ile SalesOrderId verilerek siparişten-fatura kuralları atlanamamalı', async () => {
    const s = await admin();
    const { product, warehouse, customer, order } = await confirmedOrder(s, { stock: 10, qty: 3 });
    const res = await s.post('/api/invoices', invoiceBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1, unitPrice: 1 }], { salesOrderId: order.id }));
    let issued = null;
    if (res.status === 201) issued = await s.put(`/api/invoices/${res.json.id}/issue`, {});
    const orderAfter = (await s.get(`/api/salesorders/${order.id}`)).json;
    const lvl = await stockLevel(s, product.id, warehouse.id);
    record('INVOICE-SALESORDER-BYPASS', {
        createStatus: res.status, issueStatus: issued?.status, orderStatusAfter: orderAfter.status,
        stockAfter: lvl, note: '3 adetlik onaylı siparişe 1 adet, birim fiyatı 1 TL olan doğrudan fatura bağlandı mı?',
    });
    assert.ok([400, 409].includes(res.status), `doğrudan faturaya salesOrderId verilememeli, ${res.status}`);
});

test('doğrudan fatura (Hızlı Satış akışı): yetersiz stokta kesim reddedilir, taslaklar birikir', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 1 });
    const customer = await createCustomer(s);
    const body = invoiceBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 2 }]);
    const drafts = [];
    for (let attempt = 0; attempt < 3; attempt++) {
        // QuickSale.razor: önce oluştur, sonra kes; kesim hata verirse kullanıcı tekrar dener
        const created = expectStatus(await s.post('/api/invoices', body), 201, 'taslak').json;
        drafts.push(created.id);
        const issue = await s.put(`/api/invoices/${created.id}/issue`, {});
        assert.equal(issue.status, 400, `stok yetmezken kesim reddedilmeli, ${issue.status}`);
    }
    const lvl = await stockLevel(s, product.id, warehouse.id);
    assert.equal(lvl.quantity, 1, 'başarısız kesim stoğu değiştirmemeli');
    const list = await s.get(`/api/invoices?pageSize=50&status=1&customerId=${customer.id}`);
    const leftoverDrafts = (list.json?.items || []).filter((i) => drafts.includes(i.id) && i.status === InvoiceStatus.Draft).length;
    record('QUICKSALE-ORPHAN-DRAFTS', { attempts: 3, leftoverDrafts, note: 'Her başarısız Hızlı Satış denemesi sahipsiz bir taslak fatura bırakır.' });
    for (const id of drafts) expectStatus(await s.del(`/api/invoices/${id}`), [200, 204], 'taslak sil');
});

test('tutar hesapları: indirim + KDV iki haneye yuvarlanır ve kendi içinde tutarlıdır', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 50 });
    const customer = await createCustomer(s);
    const inv = expectStatus(await s.post('/api/invoices', invoiceBody(customer.id, warehouse.id, [
        { productId: product.id, quantity: 3, unitPrice: 99.99, vatRate: 20, discountRate: 10 },
        { productId: product.id, quantity: 7, unitPrice: 0.33, vatRate: 1, discountRate: 0 },
    ])), 201).json;
    const decimals = (n) => (String(n).split('.')[1] || '').length;
    record('INVOICE-TOTALS', { subTotal: inv.subTotal, discountTotal: inv.discountTotal, vatTotal: inv.vatTotal, grandTotal: inv.grandTotal, items: inv.items?.map((i) => ({ q: i.quantity, p: i.unitPrice, vat: i.vatAmount, disc: i.discountAmount, line: i.lineTotal })) });
    for (const v of [inv.subTotal, inv.discountTotal, inv.vatTotal, inv.grandTotal]) assert.ok(decimals(v) <= 2, `tutar 2 haneyi aşmamalı: ${v}`);
    const lineSum = inv.items.reduce((a, i) => a + i.lineTotal, 0);
    assert.ok(Math.abs(lineSum - inv.grandTotal) < 0.011 || Math.abs((inv.subTotal - inv.discountTotal + inv.vatTotal) - inv.grandTotal) < 0.011,
        'genel toplam satırlarla veya ara toplam-indirim+KDV ile tutarlı olmalı');
    expectStatus(await s.del(`/api/invoices/${inv.id}`), [200, 204]);
});

test('KDV / indirim / fiyat doğrulamaları', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 50 });
    const customer = await createCustomer(s);
    const tryInv = (line) => s.post('/api/invoices', invoiceBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1, ...line }]));
    const tryOrder = (line) => s.post('/api/salesorders', orderBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1, ...line }]));
    const results = {};
    for (const [label, line] of [
        ['kdv18(eski)', { vatRate: 18 }], ['kdv8(eski)', { vatRate: 8 }], ['kdv25(geçersiz)', { vatRate: 25 }], ['kdv-1', { vatRate: -1 }],
        ['indirim150', { discountRate: 150 }], ['indirim-5', { discountRate: -5 }], ['fiyat0', { unitPrice: 0 }], ['fiyat-1', { unitPrice: -1 }],
        ['miktar0', { quantity: 0 }], ['miktar-2', { quantity: -2 }],
    ]) {
        const inv = await tryInv(line);
        const ord = await tryOrder(line);
        results[label] = { fatura: inv.status, siparis: ord.status };
        if (inv.status === 201) await s.del(`/api/invoices/${inv.json.id}`);
        if (ord.status === 201) await s.put(`/api/salesorders/${ord.json.id}/cancel`, {});
    }
    record('VAL-VAT-DISCOUNT', { results, note: 'Türkiye KDV oranları 10 Temmuz 2023 itibarıyla %0/%1/%10/%20' });
    for (const label of ['kdv25(geçersiz)', 'kdv-1', 'indirim150', 'indirim-5', 'fiyat-1', 'miktar0', 'miktar-2']) {
        assert.ok(results[label].fatura >= 400 && results[label].siparis >= 400, `${label} reddedilmeli: ${JSON.stringify(results[label])}`);
    }
});

test('sevkiyat durumu geçişleri', async () => {
    const s = await admin();
    const { order } = await confirmedOrder(s, { stock: 5, qty: 1 });
    const set = (status) => s.put(`/api/salesorders/${order.id}/fulfillment-status`, { status });
    const steps = {};
    for (const [label, st] of [['Hazırlanıyor', Fulfillment.Preparing], ['Paketlendi', Fulfillment.Packed], ['Kargoda', Fulfillment.Shipped], ['TeslimEdildi', Fulfillment.Delivered], ['geri:Hazırlanıyor', Fulfillment.Preparing], ['geçersiz:9', 9]]) {
        steps[label] = (await set(st)).status;
    }
    const draft = expectStatus(await s.post('/api/salesorders', orderBody(order.customerId, order.warehouseId, [{ productId: order.items[0].productId, quantity: 1 }])), 201).json;
    steps['taslakSiparişeSevkiyat'] = (await s.put(`/api/salesorders/${draft.id}/fulfillment-status`, { status: Fulfillment.Shipped })).status;
    await s.put(`/api/salesorders/${draft.id}/cancel`, {});
    record('FULFILLMENT-TRANSITIONS', { steps });
    assert.ok([200, 204].includes(steps['Kargoda']));
    assert.ok(steps['geçersiz:9'] >= 400, 'geçersiz durum reddedilmeli');
    assert.ok(steps['taslakSiparişeSevkiyat'] >= 400, 'taslak siparişte sevkiyat durumu değiştirilememeli');
});

test('fatura PDF: geçerli PDF döner, süre ve boyut ölçülür', async () => {
    const s = await admin();
    const { product, warehouse } = await stockedProduct(s, { quantity: 5 });
    const customer = await createCustomer(s);
    const inv = expectStatus(await s.post('/api/invoices', invoiceBody(customer.id, warehouse.id, [{ productId: product.id, quantity: 1 }])), 201).json;
    expectStatus(await s.put(`/api/invoices/${inv.id}/issue`, {}), [200, 204]);
    const pdf = await s.get(`/api/invoices/${inv.id}/pdf`, { headers: { Accept: 'application/pdf' } });
    record('INVOICE-PDF', { status: pdf.status, ms: Math.round(pdf.ms), bytes: pdf.bytes?.length, contentType: pdf.headers.get('content-type') });
    assert.equal(pdf.status, 200);
    assert.equal(pdf.bytes.subarray(0, 4).toString(), '%PDF');
});

test('fatura listesi ve sipariş numaraları benzersiz', async () => {
    const s = await admin();
    const inv = await s.get('/api/invoices?pageSize=100');
    const ord = await s.get('/api/salesorders?pageSize=100');
    const dup = (arr) => arr.length - new Set(arr).size;
    assert.equal(dup(inv.json.items.map((i) => i.invoiceNumber)), 0);
    assert.equal(dup(ord.json.items.map((o) => o.orderNumber)), 0);
    record('LIST-PAGESIZE', { invoicesReturned: inv.json.items.length, ordersReturned: ord.json.items.length, requested: 100 });
});
