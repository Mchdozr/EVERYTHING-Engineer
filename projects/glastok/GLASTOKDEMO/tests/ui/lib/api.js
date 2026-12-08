// Küçük API yardımcıları (Node fetch). Yalnızca test hazırlığı ve doğrulama için:
// rol kullanıcıları oluşturma, {id}'li rotalar için gerçek kayıt bulma, stok kontrolü.
// Şifreler/token'lar asla loglanmaz.

import { env } from './env.js';

export class ApiError extends Error {
    constructor(method, path, status, body) {
        super(`${method} ${path} -> HTTP ${status}: ${String(body).slice(0, 300)}`);
        this.status = status;
        this.body = body;
    }
}

export async function apiRequest(method, path, { token, body, headers = {}, raw = false } = {}) {
    const res = await fetch(env.apiBaseUrl + path, {
        method,
        headers: {
            ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
            ...(token ? { Authorization: `Bearer ${token}` } : {}),
            ...headers,
        },
        body: body !== undefined ? JSON.stringify(body) : undefined,
    });
    if (raw) return res;
    const text = await res.text();
    let json = null;
    if (text && (res.headers.get('content-type') || '').includes('json')) {
        try { json = JSON.parse(text); } catch { json = null; }
    }
    return { status: res.status, ok: res.ok, json, text };
}

async function expectOk(method, path, opts) {
    const r = await apiRequest(method, path, opts);
    if (!r.ok) throw new ApiError(method, path, r.status, r.text);
    return r.json;
}

/** API login → { token, refreshToken, user } */
export async function apiLogin(username, password) {
    const r = await apiRequest('POST', '/api/auth/login', { body: { username, password } });
    if (!r.ok || !r.json?.token) {
        throw new ApiError('POST', '/api/auth/login', r.status, `login failed for ${username}`);
    }
    return { token: r.json.token, refreshToken: r.json.refreshToken, user: r.json.user };
}

let adminSessionPromise = null;
/** Çalışan (worker) başına bir kez admin oturumu açar. */
export function adminSession() {
    if (!adminSessionPromise) {
        adminSessionPromise = apiLogin(env.adminUsername, env.adminPassword);
    }
    return adminSessionPromise;
}

export async function adminToken() {
    return (await adminSession()).token;
}

// ---------- Okuma yardımcıları ----------

export async function firstId(path, token) {
    const json = await expectOk('GET', path, { token });
    const items = Array.isArray(json) ? json : json?.items;
    return items && items.length > 0 ? items[0].id : null;
}

export async function searchProducts(token, term) {
    return expectOk('GET', `/api/products/search?searchTerm=${encodeURIComponent(term)}&pageSize=20`, { token });
}

export async function getProduct(token, id) {
    return expectOk('GET', `/api/products/${id}`, { token });
}

export async function getProductStockLevels(token, id) {
    return expectOk('GET', `/api/products/${id}/stock-levels`, { token });
}

export async function getWarehouses(token) {
    return expectOk('GET', '/api/warehouses', { token });
}

export async function getCategories(token) {
    return expectOk('GET', '/api/categories', { token });
}

export async function listInvoices(token, pageSize = 50) {
    return expectOk('GET', `/api/invoices?pageNumber=1&pageSize=${pageSize}`, { token });
}

export async function getInvoice(token, id) {
    return expectOk('GET', `/api/invoices/${id}`, { token });
}

export async function listSalesOrders(token, pageSize = 50, status) {
    const s = status ? `&status=${status}` : '';
    return expectOk('GET', `/api/salesorders?pageNumber=1&pageSize=${pageSize}${s}`, { token });
}

// ---------- Yazma yardımcıları (yalnızca UI-E2E- önekli veri) ----------

export async function createCustomer(token, name) {
    return expectOk('POST', '/api/customers', {
        token,
        body: {
            type: 1,
            name,
            phone: '05550000000',
            email: `${name.toLowerCase().replace(/[^a-z0-9]+/g, '-')}@example.invalid`,
            address: 'UI-E2E test adresi',
            city: 'İstanbul',
            notes: 'Playwright UI E2E testi tarafından oluşturuldu',
        },
    });
}

export async function createProduct(token, { code, name, barcode, categoryId, unitPrice = 100, minStockLevel = 0 }) {
    return expectOk('POST', '/api/products', {
        token,
        body: { code, name, barcode, categoryId, unitPrice, minStockLevel, description: 'UI-E2E' },
    });
}

export async function createStockIn(token, { productId, warehouseId, quantity }) {
    return expectOk('POST', '/api/stock-movements', {
        token,
        body: { productId, warehouseId, movementType: 1, quantity, notes: 'UI-E2E hazırlık' },
    });
}

/** UserPermissionsTemplates.cs ile birebir (Sales / Warehouse şablonları). */
export const PERMISSION_TEMPLATES = Object.freeze({
    Sales: {
        canViewDashboard: true, canUseQuickSale: true,
        canViewProducts: true, canViewCategories: true, canViewWarehouses: true,
        canViewStockMovements: true,
        canViewCustomers: true, canEditCustomers: true,
        canViewSalesOrders: true, canCreateSalesOrders: true, canCancelSalesOrders: true,
        canViewInvoices: true, canCreateInvoices: true, canIssueInvoices: true,
        canViewReports: true, canViewNotifications: true, canUseGlobalSearch: true,
        canViewSettingsProfile: true,
    },
    Warehouse: {
        canViewDashboard: true,
        canViewProducts: true, canViewCategories: true,
        canViewWarehouses: true, canEditWarehouses: true,
        canViewStockMovements: true, canCreateStockMovements: true,
        canViewReports: true,
        canViewSalesOrders: true, canManageSalesOrderFulfillment: true,
        canViewNotifications: true, canUseGlobalSearch: true,
        canViewSettingsProfile: true,
    },
});

/** POST /api/users — rol + şablon izinleriyle kullanıcı oluşturur. */
export async function createUser(token, { username, role, password, permissions }) {
    const r = await apiRequest('POST', '/api/users', {
        token,
        body: {
            username,
            email: `${username.toLowerCase()}@example.invalid`,
            password,
            role,
            permissions: permissions ?? PERMISSION_TEMPLATES[role] ?? {},
        },
    });
    // 409: aynı çalıştırmada worker yeniden başlatıldıysa kullanıcı zaten var → idempotent.
    if (r.status === 409) return { username, role, existed: true };
    if (r.status !== 201 && r.status !== 200) {
        throw new ApiError('POST', '/api/users', r.status, r.text);
    }
    return r.json;
}
