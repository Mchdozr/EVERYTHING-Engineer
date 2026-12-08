// Excel / PDF ile toplu ürün içe aktarma (/api/product-import).
import test from 'node:test';
import assert from 'node:assert/strict';
import { admin, uid, ean13, createCategory, createProduct, createUserSession, expectStatus } from './lib/api.mjs';
import { xlsx, pdf } from './lib/files.mjs';
import { record } from './lib/findings.mjs';

const XLSX_TYPE = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';

async function upload(session, buffer, fileName, categoryId) {
    const fd = new FormData();
    fd.append('file', new Blob([buffer], { type: fileName.endsWith('.pdf') ? 'application/pdf' : XLSX_TYPE }), fileName);
    fd.append('categoryId', String(categoryId));
    return session.post('/api/product-import/file', fd);
}

async function productsInCategory(s, categoryId) {
    const res = await s.get(`/api/products?pageSize=200&searchTerm=`);
    let items = res.json?.items || [];
    for (let page = 2; page <= (res.json?.totalPages || 1) && page <= 40; page++) {
        items = items.concat((await s.get(`/api/products?pageSize=200&pageNumber=${page}`)).json?.items || []);
    }
    return items.filter((p) => p.categoryId === categoryId).map((p) => ({ code: p.code, name: p.name, price: p.unitPrice }));
}

async function findByCode(s, code) {
    const res = await s.get(`/api/products?pageSize=5&searchTerm=${encodeURIComponent(code)}`);
    return (res.json?.items || []).find((p) => p.code === code);
}

test('şablon indirilir ve geçerli bir xlsx dosyasıdır', async () => {
    const s = await admin();
    const res = await s.get('/api/product-import/template', { headers: { Accept: '*/*' } });
    assert.equal(res.status, 200);
    assert.equal(res.bytes.subarray(0, 2).toString(), 'PK');
});

test('Excel: başlıklı geçerli satırlar içe aktarılır, TR/EN fiyat biçimleri doğru okunur', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const c = [uid('IMP'), uid('IMP'), uid('IMP')];
    const file = xlsx([
        ['Kod', 'Ad', 'Fiyat', 'Barkod', 'Aciklama', 'MinStok'],
        [c[0], 'Led Panel P10', '1.250,50', ean13(), 'TR biçimi', 5],
        [c[1], 'Led Modul', '1,234.75', null, 'EN biçimi', 0],
        [c[2], 'Guc Kaynagi', 12.5, null, 'sayı hücresi', 2],
    ]);
    const res = expectStatus(await upload(s, file, 'urunler.xlsx', cat.id), 200, 'içe aktar');
    const prices = {};
    for (const code of c) prices[code] = (await findByCode(s, code))?.unitPrice;
    record('IMPORT-BASIC', { result: res.json, prices });
    assert.equal(res.json.importedCount, 3);
    assert.deepEqual(Object.values(prices), [1250.5, 1234.75, 12.5]);
});

test('Excel: sayı hücresindeki 3 ondalıklı fiyat 1000 ile çarpılmamalı (0,125 TL)', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const code = uid('IMP');
    const res = expectStatus(await upload(s, xlsx([['Kod', 'Ad', 'Fiyat'], [code, 'Serit Led metre', 0.125], [uid('IMP'), 'Kablo', 2.375]]), 'fiyat.xlsx', cat.id), 200);
    const price = (await findByCode(s, code))?.unitPrice;
    // Fiyat kolonu decimal(18,2): 0,125 TL kuruşa yuvarlanır (0,13). Hata, 1000 ile çarpılıp 125 TL olmasıydı (İÇE-01).
    record('IMPORT-3-DECIMAL', { result: res.json, storedPrice: price, expected: 0.13 });
    assert.equal(price, 0.13, `0.125 TL fiyat ${price} olarak kaydedildi`);
});

test('Excel: dosya içinde mükerrer barkod tüm içe aktarmayı düşürmemeli', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const bc = ean13();
    const codes = [uid('IMP'), uid('IMP'), uid('IMP')];
    const res = await upload(s, xlsx([['Kod', 'Ad', 'Fiyat', 'Barkod'], [codes[0], 'A', 10, bc], [codes[1], 'B', 11, bc], [codes[2], 'C', 12, null]]), 'dup.xlsx', cat.id);
    const imported = [];
    for (const code of codes) if (await findByCode(s, code)) imported.push(code);
    record('IMPORT-DUP-BARCODE-IN-FILE', { status: res.status, body: res.text.slice(0, 200), importedCodes: imported.length });
    assert.equal(res.status, 200, `mükerrer barkod satırı hata olarak raporlanmalı, istek ${res.status} döndü`);
    assert.equal(res.json.importedCount, 2);
    assert.equal(res.json.failedCount, 1);
});

test('Excel: sistemde var olan barkod satırı raporlanmalı, kalan satırlar işlenmeli', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const existing = await createProduct(s, { categoryId: cat.id, barcode: ean13() });
    const after = uid('IMP');
    const res = await upload(s, xlsx([['Kod', 'Ad', 'Fiyat', 'Barkod'], [uid('IMP'), 'Var olan barkod', 10, existing.barcode], [after, 'Sonraki satir', 11, null]]), 'dup2.xlsx', cat.id);
    const afterImported = Boolean(await findByCode(s, after));
    record('IMPORT-DUP-BARCODE-EXISTING', { status: res.status, body: res.text.slice(0, 200), laterRowImported: afterImported });
    assert.equal(res.status, 200, `var olan barkod 500 yerine satır hatası olmalı (${res.status})`);
    assert.ok(afterImported, 'sorunlu satırdan sonraki satırlar da işlenmeli');
});

test('Excel: başlığın üstünde firma/başlık satırı varsa başlık ürün olarak içeri alınmamalı', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const code = uid('IMP');
    const title = `LEDAJANS FIYAT LISTESI ${uid('T')}`;
    const res = expectStatus(await upload(s, xlsx([[title], ['Kod', 'Ad', 'Fiyat'], [code, 'Led Panel', 100]]), 'baslik.xlsx', cat.id), [200, 400]);
    const created = await productsInCategory(s, cat.id);
    record('IMPORT-TITLE-ROW', { status: res.status, result: res.json, created });
    // Doğru davranış: yalnızca veri satırı işlenir; başlık/sütun adı satırları ürün olmaz ve hata olarak da sayılmaz.
    assert.equal(res.json?.importedCount, 1, `yalnızca 1 ürün içe aktarılmalı: ${JSON.stringify(res.json)}`);
    assert.equal(res.json?.failedCount, 0, `başlık satırları veri satırı gibi işlendi: ${JSON.stringify(res.json?.failures)}`);
    assert.deepEqual(created.map((p) => p.code), [code], `kategoride beklenmeyen ürünler: ${JSON.stringify(created)}`);
});

test('Excel: 1000 satır sınırı aşıldığında kullanıcı uyarılmalı', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const prefix = uid('BULK');
    const rows = [['Kod', 'Ad', 'Fiyat']];
    for (let i = 0; i < 1050; i++) rows.push([`${prefix}-${i}`, `Toplu urun ${i}`, 10 + i]);
    const started = Date.now();
    const res = expectStatus(await upload(s, xlsx(rows), 'toplu.xlsx', cat.id), 200);
    const seconds = (Date.now() - started) / 1000;
    record('IMPORT-1000-LIMIT', { rows: 1050, result: { importedCount: res.json.importedCount, failedCount: res.json.failedCount }, seconds,
        responseMentionsLimit: /1000|sınır|limit/i.test(res.text) });
    assert.equal(res.json.importedCount + res.json.failedCount, 1050, `1050 satırın ${1050 - res.json.importedCount - res.json.failedCount} tanesi sessizce atlandı`);
});


for (const [variant, sep] of [['"|" ile ayrılmış (ekibin örnek dosyası gibi)', ' | '], ['düz metin (sütunlar boşlukla ayrılmış)', '   ']]) {
    test(`PDF ${variant}: ürünler doğru okunur; başlık/toplam satırları ürün olmaz`, async () => {
        const s = await admin();
        const cat = await createCategory(s);
        const codes = [uid('PDF'), uid('PDF')];
        const lines = ['URUN FIYAT LISTESI 2026', ['Kod', 'Ad', 'Fiyat'].join(sep), [codes[0], 'Led Panel P5', '1.250,00'].join(sep), [codes[1], 'Kontrol Karti', '450,90'].join(sep), ['Toplam', '', '1.700,90'].join(sep)];
        const res = expectStatus(await upload(s, pdf(lines), 'liste.pdf', cat.id), 200);
        const created = await productsInCategory(s, cat.id);
        const expected = { [codes[0]]: 1250, [codes[1]]: 450.9 };
        const correct = created.filter((p) => expected[p.code] === p.price).length;
        record(`IMPORT-PDF-${sep.trim() ? 'PIPE' : 'PLAIN'}`, { lines, result: res.json, created });
        assert.equal(correct, 2, `2 ürün doğru kod+fiyatla oluşmalı; oluşanlar: ${JSON.stringify(created)}`);
        assert.equal(res.json?.failedCount, 0, `başlık/toplam satırları veri satırı gibi işlendi: ${JSON.stringify(res.json?.failures)}`);
        assert.equal(created.length, 2, `başlık/toplam satırları da ürün olarak kaydedildi: ${created.map((p) => p.name).join(' | ')}`);
    });
}

test('yetki ve bozuk dosya: admin dışı 403, yanlış uzantı/bozuk içerik 400 (500 değil)', async () => {
    const s = await admin();
    const cat = await createCategory(s);
    const sales = await createUserSession(s, 'SeniorWarehouse');
    const out = {
        nonAdmin: (await upload(sales, xlsx([['Kod', 'Ad', 'Fiyat'], [uid('X'), 'x', 1]]), 'a.xlsx', cat.id)).status,
        csv: (await upload(s, Buffer.from('Kod;Ad;Fiyat\nA;B;1'), 'a.csv', cat.id)).status,
        corruptXlsx: (await upload(s, Buffer.from('bu bir excel değil'), 'bozuk.xlsx', cat.id)).status,
        corruptPdf: (await upload(s, Buffer.from('%PDF-1.4 bozuk'), 'bozuk.pdf', cat.id)).status,
        emptyFile: (await upload(s, Buffer.alloc(0), 'bos.xlsx', cat.id)).status,
        missingCategory: (await upload(s, xlsx([['Kod', 'Ad', 'Fiyat'], [uid('X'), 'x', 1]]), 'a.xlsx', 99999999)).status,
    };
    record('IMPORT-ABUSE', out);
    assert.equal(out.nonAdmin, 403);
    for (const k of ['csv', 'corruptXlsx', 'corruptPdf', 'emptyFile']) assert.ok(out[k] >= 400 && out[k] < 500, `${k} → ${out[k]}`);
});
