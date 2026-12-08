// Güvenlik ve yetkilendirme testleri: rol matrisi, token, kilitleme, başlıklar, girdi sınırları.
import test, { before } from 'node:test';
import assert from 'node:assert/strict';
import { createHmac } from 'node:crypto';
import {
    admin, request, login, uid, MovementType, createCustomer, createUserSession, stockedProduct, orderBody, invoiceBody,
    expectStatus, moveStock, RoleTemplates, dtoDefaultPermissions,
} from './lib/api.mjs';
import { config } from './lib/config.mjs';
import { record } from './lib/findings.mjs';

const ROLES = ['Sales', 'SeniorSales', 'Warehouse', 'SeniorWarehouse', 'User'];
const sessions = {};
let fx; // ortak fikstür

before(async () => {
    const s = await admin();
    for (const role of ROLES) sessions[role] = await createUserSession(s, role);
    const { product, warehouse } = await stockedProduct(s, { quantity: 500 });
    const customer = await createCustomer(s);
    fx = { s, product, warehouse, customer };
});

/** Her çağrıda yeni bir taslak sipariş/fatura üretir (yan etkili uçlar için). */
async function freshDraftOrder() {
    return expectStatus(await fx.s.post('/api/salesorders', orderBody(fx.customer.id, fx.warehouse.id, [{ productId: fx.product.id, quantity: 1 }])), 201).json;
}
async function freshConfirmedOrder() {
    const o = await freshDraftOrder();
    expectStatus(await fx.s.put(`/api/salesorders/${o.id}/confirm`, {}), [200, 204]);
    return o;
}
async function freshDraftInvoice() {
    return expectStatus(await fx.s.post('/api/invoices', invoiceBody(fx.customer.id, fx.warehouse.id, [{ productId: fx.product.id, quantity: 1 }])), 201).json;
}
async function freshIssuedInvoice() {
    const inv = await freshDraftInvoice();
    expectStatus(await fx.s.put(`/api/invoices/${inv.id}/issue`, {}), [200, 204]);
    return inv;
}

// [etiket, izinli roller (UI şablonlarına göre beklenen), istek üreticisi]
const MATRIX = [
    ['Ürün listele', ['Sales', 'SeniorSales', 'Warehouse', 'SeniorWarehouse', 'User'], (u) => u.get('/api/products?pageSize=5')],
    ['Ürün oluştur', ['SeniorWarehouse'], (u) => u.post('/api/products', { code: uid('RBAC'), name: 'rbac', categoryId: fx.product.categoryId, unitPrice: 1, minStockLevel: 0 })],
    ['Ürün sil', [], (u) => u.del('/api/products/99999999?reason=rbac')],
    ['Stok hareketi oluştur', ['Warehouse', 'SeniorWarehouse'], (u) => moveStock(u, { productId: fx.product.id, warehouseId: fx.warehouse.id, type: MovementType.In, quantity: 1 })],
    ['Müşteri listele', ['Sales', 'SeniorSales'], (u) => u.get('/api/customers?pageSize=5')],
    ['Müşteri sil', [], (u) => u.del('/api/customers/99999999')],
    ['Sipariş oluştur', ['Sales', 'SeniorSales'], (u) => u.post('/api/salesorders', orderBody(fx.customer.id, fx.warehouse.id, [{ productId: fx.product.id, quantity: 1 }]))],
    ['Sipariş onayla', ['SeniorSales', 'SeniorWarehouse'], async (u) => u.put(`/api/salesorders/${(await freshDraftOrder()).id}/confirm`, {})],
    ['Onaylı siparişi iptal et (başkasının)', ['SeniorSales'], async (u) => u.put(`/api/salesorders/${(await freshConfirmedOrder()).id}/cancel`, {})],
    ['Sevkiyat durumu güncelle', ['Warehouse', 'SeniorWarehouse'], async (u) => u.put(`/api/salesorders/${(await freshConfirmedOrder()).id}/fulfillment-status`, { status: 1 })],
    ['Fatura oluştur', ['Sales', 'SeniorSales'], (u) => u.post('/api/invoices', invoiceBody(fx.customer.id, fx.warehouse.id, [{ productId: fx.product.id, quantity: 1 }]))],
    ['Fatura kes', ['Sales', 'SeniorSales'], async (u) => u.put(`/api/invoices/${(await freshDraftInvoice()).id}/issue`, {})],
    ['Fatura iptal', ['SeniorSales'], async (u) => u.put(`/api/invoices/${(await freshIssuedInvoice()).id}/cancel`, {})],
    ['Stok raporu', ['Sales', 'SeniorSales', 'Warehouse', 'SeniorWarehouse'], (u) => u.get('/api/reports/stock-levels?pageSize=5')],
    ['CSV dışa aktar (CanExportReports)', ['SeniorSales', 'SeniorWarehouse'], (u) => u.get('/api/reports/stock-levels/export')],
    ['Kârlılık raporu (gelişmiş)', ['SeniorWarehouse'], (u) => u.get('/api/reports/profitability?pageSize=5')],
    ['Kategori oluştur', ['SeniorWarehouse'], (u) => u.post('/api/categories', { name: uid('RBACKAT'), description: 'x' })],
    ['Depo oluştur', ['Warehouse', 'SeniorWarehouse'], (u) => u.post('/api/warehouses', { name: uid('RBACWH'), code: uid('RW').slice(0, 20), address: 'x' })],
    ['Kullanıcı listesi', [], (u) => u.get('/api/users')],
    ['Aktivite logu', [], (u) => u.get('/api/users/activity-log?pageSize=5')],
    ['Firma profili', [], (u) => u.get('/api/companyprofile')],
    ['Ürün içe aktarma şablonu', [], (u) => u.get('/api/product-import/template')],
];

test('rol bazlı yetki matrisi UI şablonlarıyla uyumlu olmalı', async () => {
    const rows = [];
    const mismatches = [];
    for (const [label, allowed, call] of MATRIX) {
        const row = { label };
        for (const role of ROLES) {
            const res = await call(sessions[role]);
            const denied = res.status === 403;
            row[role] = res.status;
            const expectedAllowed = allowed.includes(role);
            if (expectedAllowed === denied) mismatches.push({ label, role, status: res.status, expected: expectedAllowed ? 'izinli' : 'yasak', body: (res.text || '').slice(0, 100) });
        }
        rows.push(row);
    }
    record('SEC-RBAC-MATRIX', { rows, mismatches });
    assert.deepEqual(mismatches, [], `yetki uyumsuzlukları:\n${mismatches.map((m) => `${m.label} / ${m.role}: ${m.status} (beklenen ${m.expected})`).join('\n')}`);
});

test('depo kullanıcısı sipariş fiyatlarını görmemeli (Core rol varsayılanı)', async () => {
    const o = await freshDraftOrder();
    const res = await sessions.Warehouse.get(`/api/salesorders/${o.id}`);
    const priced = res.json && Number(res.json.grandTotal) > 0;
    record('SEC-WAREHOUSE-PRICING', { status: res.status, grandTotalVisible: priced, template: RoleTemplates.Warehouse.canViewSalesOrderPricing });
    assert.ok(!priced, 'Warehouse rolü (UI ile oluşturulmuş) sipariş tutarlarını görüyor');
});

test('pasifleştirilen kullanıcının mevcut access token’ı hemen geçersiz olmalı', async () => {
    const s = await admin();
    const u = await createUserSession(s, 'Warehouse');
    const before = await u.get('/api/products?pageSize=1');
    assert.equal(before.status, 200);
    const del = await s.del(`/api/users/${u.userId}`);
    const after = await u.get('/api/products?pageSize=1');
    const write = await moveStock(u, { productId: fx.product.id, warehouseId: fx.warehouse.id, type: MovementType.In, quantity: 1 });
    const refresh = await request('POST', '/api/auth/refresh', { body: { refreshToken: u.refreshToken } });
    record('SEC-DEACTIVATED-USER', { deactivateStatus: del.status, readAfter: after.status, writeAfter: write.status, refreshAfter: refresh.status,
        note: `access token ömrü: JwtSettings ExpirationInMinutes (prod 120 dk)` });
    assert.notEqual(refresh.status, 200, 'pasif kullanıcı refresh yapamamalı');
    assert.equal(write.status, 401, `pasif kullanıcı yazma işlemi yapabiliyor (${write.status})`);
});

test('izni geri alınan kullanıcı eski token’la işlem yapamamalı', async () => {
    const s = await admin();
    const u = await createUserSession(s, 'Warehouse');
    const perms = { ...RoleTemplates.Warehouse, canCreateStockMovements: false };
    const upd = await s.put(`/api/users/${u.userId}/permissions`, { ...dtoDefaultPermissions(), ...perms });
    const write = await moveStock(u, { productId: fx.product.id, warehouseId: fx.warehouse.id, type: MovementType.In, quantity: 1 });
    record('SEC-PERMISSION-REVOKE-LAG', { updateStatus: upd.status, writeWithOldToken: write.status });
    // GÜV-03: izin değişikliği güvenlik damgasını yeniler, eski token tümden geçersiz (401); 403 de red.
    assert.ok([401, 403].includes(write.status), `izin geri alındıktan sonra eski token ile stok hareketi yapılabiliyor (${write.status})`);
});

test('JWT manipülasyonu reddedilir', async () => {
    const s = await admin();
    const [h, p, sig] = sessions.User.token.split('.');
    const payload = JSON.parse(Buffer.from(p, 'base64url').toString());
    const roleKey = Object.keys(payload).find((k) => /role$/i.test(k)) || 'role';
    const forged = { ...payload, [roleKey]: 'Admin' };
    const b64 = (o) => Buffer.from(JSON.stringify(o)).toString('base64url');
    const variants = {
        imzasıDeğişmemişPayload: `${h}.${b64(forged)}.${sig}`,
        algNone: `${b64({ alg: 'none', typ: 'JWT' })}.${b64(forged)}.`,
        bozukİmza: `${h}.${p}.${sig.slice(0, -4)}AAAA`,
        rastgele: 'abc.def.ghi',
    };
    if (config.jwtSecret) {
        const sign = (pl) => {
            const head = b64({ alg: 'HS256', typ: 'JWT' });
            const body = b64(pl);
            return `${head}.${body}.${createHmac('sha256', config.jwtSecret).update(`${head}.${body}`).digest('base64url')}`;
        };
        variants.süresiDolmuş = sign({ ...payload, exp: Math.floor(Date.now() / 1000) - 60, nbf: Math.floor(Date.now() / 1000) - 3600 });
        variants.yanlışAudience = sign({ ...payload, aud: 'BaskaUygulama' });
    }
    const results = {};
    for (const [k, token] of Object.entries(variants)) results[k] = (await request('GET', '/api/users', { token })).status;
    record('SEC-JWT-TAMPER', { results, adminOk: (await s.get('/api/users')).status });
    for (const [k, v] of Object.entries(results)) assert.equal(v, 401, `${k} → ${v}`);
});

test('login kilitleme: 5 hatalı denemeden sonra kilitlenir; X-Client-IP değiştirilerek atlatılabilir mi?', async () => {
    const s = await admin();
    const victim = await createUserSession(s, 'User');
    const uname = victim.user.username;
    const ipA = '203.0.113.10';
    const statuses = [];
    for (let i = 0; i < 6; i++) statuses.push((await login(uname, 'Yanlis!Sifre1', { headers: { 'X-Client-IP': ipA } })).status);
    const correctSameIp = (await login(uname, config.userPassword, { headers: { 'X-Client-IP': ipA } })).status;
    const correctOtherIp = (await login(uname, config.userPassword, { headers: { 'X-Client-IP': '203.0.113.99' } })).status;
    // Rate limit (IP başına 20/5dk) X-Client-IP rotasyonu ile aşılabiliyor mu? (parola püskürtme senaryosu)
    const spray = [];
    for (let i = 0; i < 25; i++) spray.push((await login(uid('yok').toLowerCase(), 'Yanlis!Sifre1', { headers: { 'X-Client-IP': `203.0.113.${100 + i}` } })).status);
    const noSpoof = [];
    for (let i = 0; i < 25; i++) noSpoof.push((await login(uid('yok').toLowerCase(), 'Yanlis!Sifre1', { headers: { 'X-Client-IP': '203.0.113.250' } })).status);
    record('SEC-LOCKOUT', { wrongAttempts: statuses, correctSameIp, correctOtherIp,
        sprayRotatingIp: { attempts: 25, rateLimited: spray.filter((x) => x === 429).length },
        sameIp: { attempts: 25, rateLimited: noSpoof.filter((x) => x === 429).length } });
    assert.equal(correctSameIp, 429, 'aynı IP+kullanıcı kilitlenmeli');
    assert.ok(noSpoof.some((x) => x === 429), 'aynı IP’den 25 deneme rate limit’e takılmalı');
    assert.ok(spray.some((x) => x === 429), `X-Client-IP değiştirilerek login rate limit’i tamamen atlatılabiliyor (${spray.filter((x) => x === 429).length}/25 engellendi)`);
});

test('refresh token: eski token yeniden kullanılınca aile iptal edilir, çıkış sonrası refresh çalışmaz', async () => {
    const s = await admin();
    const u = await createUserSession(s, 'User');
    const first = await request('POST', '/api/auth/refresh', { body: { refreshToken: u.refreshToken } });
    await new Promise((r) => setTimeout(r, 1200));
    const reuse = await request('POST', '/api/auth/refresh', { body: { refreshToken: u.refreshToken } });
    const newer = first.json?.refreshToken ? await request('POST', '/api/auth/refresh', { body: { refreshToken: first.json.refreshToken } }) : null;
    const u2 = await createUserSession(s, 'User');
    const logout = await request('POST', '/api/auth/logout', { token: u2.token, body: { refreshToken: u2.refreshToken } });
    const afterLogout = await request('POST', '/api/auth/refresh', { body: { refreshToken: u2.refreshToken } });
    const accessAfterLogout = await u2.get('/api/products?pageSize=1');
    record('SEC-REFRESH', { first: first.status, reuseOldToken: reuse.status, newerAfterReuse: newer?.status, logout: logout.status, refreshAfterLogout: afterLogout.status, accessTokenAfterLogout: accessAfterLogout.status });
    assert.equal(first.status, 200);
    assert.notEqual(reuse.status, 200, 'kullanılmış refresh token tekrar kabul edilmemeli');
    assert.notEqual(afterLogout.status, 200, 'çıkış sonrası refresh çalışmamalı');
});

test('kullanıcı yönetimi: zayıf şifre, yetkisiz şifre/izin değişikliği', async () => {
    const s = await admin();
    const weak = await s.post('/api/users', { username: uid('weak').toLowerCase(), email: `${uid('w').toLowerCase()}@example.com`, password: '123456', role: 'User', permissions: {} });
    const sales = sessions.Sales;
    const other = sessions.Warehouse;
    const otherPwd = await sales.put(`/api/users/${other.userId}/password`, { newPassword: 'Baska!Sifre-2026', currentPassword: null });
    const selfPerm = await sales.put(`/api/users/${sales.userId}/permissions`, { canManageUsers: true });
    const createAdmin = await sales.post('/api/users', { username: uid('x').toLowerCase(), email: `${uid('x').toLowerCase()}@example.com`, password: 'Guclu!Sifre-2026', role: 'Admin', permissions: {} });
    const ownPwdNoCurrent = await sales.put(`/api/users/${sales.userId}/password`, { newPassword: 'Yeni!Sifre-2026x', currentPassword: null });
    record('SEC-USER-MGMT', { weakPassword: weak.status, changeOthersPassword: otherPwd.status, selfGrantPermission: selfPerm.status, nonAdminCreateAdmin: createAdmin.status, ownPasswordWithoutCurrent: ownPwdNoCurrent.status });
    assert.equal(weak.status, 400);
    assert.equal(otherPwd.status, 403);
    assert.equal(selfPerm.status, 403);
    assert.equal(createAdmin.status, 403);
    assert.ok(ownPwdNoCurrent.status >= 400, `mevcut şifre sorulmadan şifre değiştirilebiliyor (${ownPwdNoCurrent.status})`);
});

test('güvenlik başlıkları ve CORS', async () => {
    const api = await request('GET', '/health');
    const s = await admin();
    const authed = await s.get('/api/products?pageSize=1');
    const pick = (h) => Object.fromEntries(['x-content-type-options', 'x-frame-options', 'referrer-policy', 'content-security-policy', 'strict-transport-security', 'permissions-policy', 'server', 'x-powered-by', 'cache-control']
        .map((k) => [k, h.get(k)]));
    const ui = await fetch(config.uiBaseUrl + '/login', { redirect: 'manual' });
    const cors = await fetch(config.baseUrl + '/api/products', { method: 'OPTIONS', headers: { Origin: 'https://evil.example', 'Access-Control-Request-Method': 'GET' } });
    const out = { apiHealth: pick(api.headers), apiAuthed: pick(authed.headers), ui: pick(ui.headers), corsEvilAllowOrigin: cors.headers.get('access-control-allow-origin') };
    record('SEC-HEADERS', out);
    assert.equal(out.apiAuthed['x-content-type-options'], 'nosniff');
    assert.ok(!out.corsEvilAllowOrigin, 'yabancı origin’e CORS izni verilmemeli');
    assert.ok(out.ui['x-frame-options'] || /frame-ancestors/.test(out.ui['content-security-policy'] || ''), 'UI clickjacking’e karşı korunmalı');
});

test('girdi sınırları: büyük gövde, dev sayfa boyutu, XSS içeriği', async () => {
    const s = await admin();
    const big = await s.post('/api/categories', { name: uid('BIG'), description: 'x'.repeat(2 * 1024 * 1024) });
    const hugePage = await s.get('/api/products?pageSize=100000');
    const hugeMovements = await s.get('/api/stock-movements?pageSize=100000');
    const xssName = '<img src=x onerror=alert(1)>';
    const xss = await s.post('/api/customers', { type: 1, name: xssName });
    record('SEC-INPUT-LIMITS', {
        twoMbBody: big.status,
        productsPageSize100k: { status: hugePage.status, returned: hugePage.json?.items?.length, kb: Math.round(hugePage.text.length / 1024), ms: Math.round(hugePage.ms) },
        movementsPageSize100k: { status: hugeMovements.status, returned: hugeMovements.json?.items?.length, kb: Math.round(hugeMovements.text.length / 1024), ms: Math.round(hugeMovements.ms) },
        xssStored: xss.status, xssEchoedRaw: xss.json?.name === xssName,
    });
    assert.ok([400, 413].includes(big.status), `2 MB gövde reddedilmeli (${big.status})`);
    assert.ok((hugePage.json?.items?.length ?? 0) <= 200, 'sayfa boyutu sunucuda sınırlanmalı');
    assert.ok((hugeMovements.json?.items?.length ?? 0) <= 1000, 'hareket sayfa boyutu sunucuda sınırlanmalı');
});

test('hata yanıtları iç ayrıntı sızdırmaz', async () => {
    const s = await admin();
    const samples = {
        search500: await s.get('/api/search?q=led'),
        badJson: await request('POST', '/api/products', { token: s.token, body: new Blob(['{bad json'], { type: 'application/json' }), headers: { 'Content-Type': 'application/json' } }),
        notFound: await s.get('/api/products/99999999'),
    };
    const leaks = {};
    for (const [k, r] of Object.entries(samples)) leaks[k] = { status: r.status, leak: /(at EstokDemo|Microsoft\.|SqlException|StackTrace|\/w\/src|\\src\\)/.test(r.text), body: r.text.slice(0, 160) };
    record('SEC-ERROR-LEAK', leaks);
    for (const [k, v] of Object.entries(leaks)) assert.ok(!v.leak, `${k} yanıtı iç ayrıntı sızdırıyor`);
});

test('aktivite logu güvenlik olaylarını kaydeder', async () => {
    const s = await admin();
    const res = await s.get('/api/users/activity-log?pageSize=200');
    const items = res.json?.items || res.json?.logs || [];
    const types = {};
    for (const it of items) {
        const key = `${it.actionType ?? it.action ?? '?'}:${it.entityType ?? '?'}`;
        types[key] = (types[key] || 0) + 1;
    }
    record('SEC-AUDIT-COVERAGE', { status: res.status, sampled: items.length, types,
        note: 'Sipariş/fatura/müşteri işlemleri ve başarısız girişler denetim kaydında görünüyor mu?' });
    assert.equal(res.status, 200);
});
