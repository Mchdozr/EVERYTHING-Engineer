// Bağımlılıksız (Node 22 fetch) API istemcisi + test fikstürleri.
import { randomUUID } from 'node:crypto';
import { config, assertSafeTarget } from './config.mjs';

export const MovementType = Object.freeze({
    In: 1, Out: 2, Transfer: 3, Adjustment: 4, Return: 5, Sale: 6, Reserve: 7, ReleaseReservation: 8,
});
export const OrderStatus = Object.freeze({ Draft: 1, Confirmed: 2, Invoiced: 3, Cancelled: 4 });
export const InvoiceStatus = Object.freeze({ Draft: 1, Issued: 2, Cancelled: 3 });
export const Fulfillment = Object.freeze({ None: 0, Preparing: 1, Packed: 2, Shipped: 3, Delivered: 4 });

/** Kısa, benzersiz ve kod alanlarına uygun (A-Z0-9-) bir sonek üretir. */
export function uid(prefix = 'E2E') {
    return `${prefix}-${Date.now().toString(36).toUpperCase()}${randomUUID().slice(0, 6).toUpperCase()}`;
}

/** EAN-13 uyumlu (kontrol hanesi doğru) rastgele barkod. */
export function ean13() {
    const digits = [8, 6, 9];
    while (digits.length < 12) digits.push(Math.floor(Math.random() * 10));
    const sum = digits.reduce((acc, d, i) => acc + d * (i % 2 === 0 ? 1 : 3), 0);
    digits.push((10 - (sum % 10)) % 10);
    return digits.join('');
}

/**
 * Ham HTTP isteği. Hata fırlatmaz; { status, json, text, headers, ms } döner.
 * body: obje → JSON; FormData/Blob/Uint8Array → olduğu gibi.
 */
export async function request(method, path, { token, body, headers = {}, signal } = {}) {
    assertSafeTarget();
    const h = { Accept: 'application/json', ...headers };
    let payload;
    if (body !== undefined && body !== null) {
        if (body instanceof FormData || body instanceof Blob || body instanceof Uint8Array) {
            payload = body;
        } else {
            h['Content-Type'] = 'application/json';
            payload = JSON.stringify(body);
        }
    }
    if (token) h.Authorization = `Bearer ${token}`;

    const started = performance.now();
    let res;
    try {
        res = await fetch(config.baseUrl + path, { method, headers: h, body: payload, redirect: 'manual', signal });
    } catch (err) {
        return { status: 0, ok: false, json: null, text: String(err?.cause?.code || err), headers: new Headers(), ms: performance.now() - started };
    }
    const buf = Buffer.from(await res.arrayBuffer());
    const ms = performance.now() - started;
    const text = buf.toString('utf8');
    let json = null;
    if (text && (res.headers.get('content-type') || '').includes('json')) {
        try { json = JSON.parse(text); } catch { /* not json */ }
    }
    return { status: res.status, ok: res.ok, json, text, bytes: buf, headers: res.headers, ms };
}

/** Beklenen durum kodu değilse açıklayıcı hata fırlatır. */
export function expectStatus(res, expected, context = '') {
    const list = Array.isArray(expected) ? expected : [expected];
    if (!list.includes(res.status)) {
        const snippet = (res.text || '').slice(0, 400);
        throw new Error(`${context} beklenen HTTP ${list.join('/')} ama ${res.status} geldi: ${snippet}`);
    }
    return res;
}

/** RFC 2544 benchmark aralığından (198.18.0.0/15) rastgele IPv4. */
export function randomTestIp() {
    return `198.${18 + Math.floor(Math.random() * 2)}.${Math.floor(Math.random() * 256)}.${1 + Math.floor(Math.random() * 254)}`;
}

export async function login(username, password, extra = {}) {
    const headers = { ...(extra.headers || {}) };
    if (config.rotateClientIp && !headers['X-Client-IP']) headers['X-Client-IP'] = randomTestIp();
    return request('POST', '/api/auth/login', { ...extra, headers, body: { username, password, rememberMe: false } });
}

export class Session {
    constructor(token, refreshToken, user, password) {
        this.token = token;
        this.refreshToken = refreshToken;
        this.user = user;
        this.password = password;
    }

    static async login(username, password, extra = {}) {
        const res = await login(username, password, extra);
        expectStatus(res, 200, `login(${username})`);
        return new Session(res.json.token, res.json.refreshToken, res.json.user, password);
    }

    req(method, path, opts = {}) { return request(method, path, { token: this.token, ...opts }); }
    get(path, opts) { return this.req('GET', path, opts); }
    post(path, body, opts = {}) { return this.req('POST', path, { body, ...opts }); }
    put(path, body, opts = {}) { return this.req('PUT', path, { body, ...opts }); }
    del(path, opts) { return this.req('DELETE', path, opts); }

    async ok(method, path, body, expected = [200, 201, 204]) {
        const res = await this.req(method, path, body === undefined ? {} : { body });
        return expectStatus(res, expected, `${method} ${path}`);
    }
}

let adminSessionPromise;
/** Testler arasında paylaşılan admin oturumu (login rate limit'ini harcamamak için). */
export function admin() {
    adminSessionPromise ??= Session.login(config.adminUsername, config.adminPassword);
    return adminSessionPromise;
}

// ---------------------------------------------------------------- fikstürler

export async function createCategory(s, name = uid('KAT')) {
    const res = await s.ok('POST', '/api/categories', { name, description: 'E2E test kategorisi' });
    return res.json;
}

export async function createWarehouse(s, name = uid('DEPO')) {
    const code = uid('WH').slice(0, 20);
    const res = await s.ok('POST', '/api/warehouses', { name, code, address: 'E2E test deposu' });
    return res.json;
}

export async function createProduct(s, { categoryId, price = 100, minStock = 0, barcode = null, code = uid('PRD'), name } = {}) {
    if (!categoryId) categoryId = (await createCategory(s)).id;
    const res = await s.ok('POST', '/api/products', {
        code, name: name || `E2E Ürün ${code}`, description: 'E2E', barcode, categoryId, unitPrice: price, minStockLevel: minStock,
    });
    return res.json;
}

export async function createCustomer(s, overrides = {}) {
    const name = uid('MUSTERI');
    const res = await s.ok('POST', '/api/customers', {
        type: 2, name, companyName: `${name} Ltd.`, taxNumber: String(1000000000 + Math.floor(Math.random() * 8999999999)).slice(0, 10),
        taxOffice: 'Kadıköy', phone: '05551112233', email: `${name.toLowerCase()}@example.com`,
        address: 'Test Mah. 1', city: 'İstanbul', district: 'Kadıköy', postalCode: '34000', ...overrides,
    });
    return res.json;
}

export async function moveStock(s, { productId, warehouseId, type, quantity, destinationWarehouseId = null, notes = 'E2E' }) {
    return s.post('/api/stock-movements', { productId, warehouseId, destinationWarehouseId, movementType: type, quantity, notes });
}

export async function stockIn(s, productId, warehouseId, quantity) {
    const res = await moveStock(s, { productId, warehouseId, type: MovementType.In, quantity });
    return expectStatus(res, [200, 201], 'stok girişi').json;
}

/** Ürünün bir depodaki { quantity, reservedQuantity, availableQuantity } değerleri. */
export async function stockLevel(s, productId, warehouseId) {
    const res = await s.ok('GET', `/api/products/${productId}/stock-levels`, undefined, 200);
    const row = (res.json || []).find((r) => r.warehouseId === warehouseId);
    return row
        ? { quantity: row.quantity, reserved: row.reservedQuantity, available: row.availableQuantity, pendingDraft: row.pendingDraftQuantity }
        : { quantity: 0, reserved: 0, available: 0, pendingDraft: 0 };
}

/** Ürün + depo + başlangıç stoğu hazır bir senaryo. */
export async function stockedProduct(s, { quantity = 10, price = 100, warehouseId } = {}) {
    const warehouse = warehouseId ? { id: warehouseId } : await createWarehouse(s);
    const product = await createProduct(s, { price });
    if (quantity > 0) await stockIn(s, product.id, warehouse.id, quantity);
    return { product, warehouse };
}

export function orderBody(customerId, warehouseId, lines, extra = {}) {
    return {
        customerId, warehouseId, notes: 'E2E', deliveryAddress: 'E2E adres',
        items: lines.map((l) => ({ productId: l.productId, quantity: l.quantity, unitPrice: l.unitPrice ?? 100, vatRate: l.vatRate ?? 20, discountRate: l.discountRate ?? 0 })),
        ...extra,
    };
}

export function invoiceBody(customerId, warehouseId, lines, extra = {}) {
    return {
        customerId, warehouseId, notes: 'E2E',
        items: lines.map((l) => ({ productId: l.productId, quantity: l.quantity, unitPrice: l.unitPrice ?? 100, vatRate: l.vatRate ?? 20, discountRate: l.discountRate ?? 0 })),
        ...extra,
    };
}

/** UI'nin kullandığı rol şablonlarıyla (EstokDemo.Shared/UserPermissionsTemplates.cs) birebir izinler. */
export const RoleTemplates = Object.freeze({
    Sales: {
        canViewDashboard: true, canUseQuickSale: true, canViewProducts: true, canViewCategories: true, canViewWarehouses: true,
        canViewStockMovements: true, canViewCustomers: true, canEditCustomers: true,
        canViewSalesOrders: true, canCreateSalesOrders: true, canCancelSalesOrders: true,
        canViewInvoices: true, canCreateInvoices: true, canIssueInvoices: true,
        canViewReports: true, canViewNotifications: true, canUseGlobalSearch: true, canViewSettingsProfile: true,
        canViewSalesOrderPricing: true,
    },
    SeniorSales: {
        canViewDashboard: true, canUseQuickSale: true, canViewProducts: true, canViewCategories: true, canViewWarehouses: true,
        canViewStockMovements: true, canViewReports: true, canViewCustomers: true, canEditCustomers: true,
        // GÜV-04: sipariş onayı Kıdemli Satış'ta.
        canViewSalesOrders: true, canCreateSalesOrders: true, canConfirmSalesOrders: true, canCancelSalesOrders: true,
        canViewInvoices: true, canCreateInvoices: true, canIssueInvoices: true, canCancelInvoices: true,
        canExportReports: true, canViewNotifications: true, canUseGlobalSearch: true, canViewSettingsProfile: true,
        canViewSalesOrderPricing: true,
    },
    Warehouse: {
        canViewDashboard: true, canViewProducts: true, canViewCategories: true, canViewWarehouses: true, canEditWarehouses: true,
        canViewStockMovements: true, canCreateStockMovements: true, canViewReports: true,
        canViewSalesOrders: true, canManageSalesOrderFulfillment: true,
        canViewNotifications: true, canUseGlobalSearch: true, canViewSettingsProfile: true,
        // GÜV-07: depo rolleri sipariş tutarlarını görmez.
        canViewSalesOrderPricing: false,
    },
    SeniorWarehouse: {
        canViewDashboard: true, canViewProducts: true, canEditProducts: true,
        canViewCategories: true, canEditCategories: true, canDeleteCategories: true,
        canViewWarehouses: true, canEditWarehouses: true, canDeleteWarehouses: true,
        canViewStockMovements: true, canCreateStockMovements: true,
        canViewReports: true, canViewAdvancedReports: true, canExportReports: true,
        canViewSalesOrders: true, canConfirmSalesOrders: true, canManageSalesOrderFulfillment: true,
        canViewNotifications: true, canUseGlobalSearch: true, canViewSettingsProfile: true,
        canViewSalesOrderPricing: false,
    },
    User: { canViewSettingsProfile: true },
});

/** UI ile aynı şablonla rol kullanıcısı oluşturur ve oturum açar. */
export async function createUserSession(adminSession, role, permissions = RoleTemplates[role]) {
    const username = uid(role.toLowerCase()).toLowerCase().slice(0, 40);
    const res = await adminSession.post('/api/users', {
        username, email: `${username}@example.com`, password: config.userPassword, role, phone: null,
        permissions: { ...dtoDefaultPermissions(), ...permissions },
    });
    expectStatus(res, [200, 201], `kullanıcı oluştur (${role})`);
    const session = await Session.login(username, config.userPassword);
    session.userId = res.json.id;
    return session;
}

/**
 * UserPermissionsDto'nun C# varsayılanları (AuthDtos.cs): UI şablonları `new() { ... }` ile
 * kurulduğu için şablonda yazılmayan bu alanlar TRUE kalır.
 */
export function dtoDefaultPermissions() {
    return {
        ...allFalsePermissions(),
        canViewDashboard: true, canViewProducts: true, canViewCategories: true, canViewWarehouses: true,
        canViewStockMovements: true, canViewSettingsProfile: true, canViewSalesOrderPricing: true,
        canViewNotifications: true, canUseGlobalSearch: true,
    };
}

export function allFalsePermissions() {
    return Object.fromEntries([
        'canViewDashboard', 'canUseQuickSale', 'canViewProducts', 'canEditProducts', 'canDeleteProducts',
        'canViewCategories', 'canEditCategories', 'canDeleteCategories', 'canViewWarehouses', 'canEditWarehouses',
        'canDeleteWarehouses', 'canViewStockMovements', 'canCreateStockMovements', 'canViewReports', 'canViewAdvancedReports',
        'canImportData', 'canManageSettings', 'canViewSettingsProfile', 'canAccessSettingsCompany', 'canAccessSettingsGeneral',
        'canAccessSettingsMenu', 'canAccessSettingsTelegram', 'canViewCustomers', 'canEditCustomers', 'canDeleteCustomers',
        'canViewSalesOrders', 'canCreateSalesOrders', 'canConfirmSalesOrders', 'canViewSalesOrderPricing',
        'canManageSalesOrderFulfillment', 'canCancelSalesOrders', 'canViewInvoices', 'canCreateInvoices', 'canIssueInvoices',
        'canCancelInvoices', 'canExportReports', 'canSendEInvoice', 'canCancelEInvoice', 'canViewEInvoice',
        'canManageCompanyProfile', 'canManageUsers', 'canViewActivityLogs', 'canViewNotifications', 'canUseGlobalSearch',
    ].map((k) => [k, false]));
}

/** N adet isteği aynı anda başlatır (bariyer: hepsi hazırlanıp birlikte ateşlenir). */
export async function burst(n, fn) {
    let release;
    const gate = new Promise((r) => { release = r; });
    const tasks = Array.from({ length: n }, (_, i) => gate.then(() => fn(i)));
    release();
    return Promise.all(tasks);
}

export function countBy(items, keyFn) {
    const out = {};
    for (const it of items) {
        const k = keyFn(it);
        out[k] = (out[k] || 0) + 1;
    }
    return out;
}
