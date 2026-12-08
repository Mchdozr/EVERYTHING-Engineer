// Rota keşfi: Blazor Components/Pages/**/*.razor içindeki @page direktiflerinden.
// {id} parametreli rotalar API'den bulunan gerçek kayıtlarla doldurulur.

import fs from 'node:fs';
import path from 'node:path';
import { env } from './env.js';
import { apiRequest } from './api.js';

/** Kaynak dosyalar bulunamazsa kullanılacak yedek liste (2026-10 itibarıyla). */
const FALLBACK_ROUTES = [
    '/', '/login', '/forgot-password', '/Error', '/not-found', '/products', '/products/new', '/products/edit/{Id:int}',
    '/categories', '/categories/new', '/categories/edit/{Id:int}', '/warehouses', '/warehouses/new',
    '/warehouses/edit/{Id:int}', '/customers', '/customers/new', '/customers/{Id:int}', '/sales-orders',
    '/sales-orders/new', '/sales-orders/{Id:int}', '/quick-sale', '/invoices', '/invoices/new', '/invoices/{Id:int}',
    '/einvoice', '/stock-movements', '/stock-movements/new', '/stock-movements/edit/{Id:int}', '/reports/stock',
    '/reports/advanced', '/settings', '/settings/{Section}', '/profile', '/company-profile', '/menu-settings',
    '/telegram-settings', '/admin/import', '/admin/product-file-import', '/admin/users', '/admin/activity-log',
];

function walk(dir) {
    const out = [];
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
        const p = path.join(dir, entry.name);
        if (entry.isDirectory()) out.push(...walk(p));
        else if (entry.name.endsWith('.razor')) out.push(p);
    }
    return out;
}

/** [{ template, file }] — senkron (test üretimi modül yüklenirken yapılır). */
export function discoverRouteTemplates() {
    const dir = env.blazorPagesDir;
    if (!fs.existsSync(dir)) {
        return FALLBACK_ROUTES.map((template) => ({ template, file: '(fallback list)' }));
    }
    const rows = [];
    for (const file of walk(dir)) {
        const text = fs.readFileSync(file, 'utf8');
        for (const m of text.matchAll(/^\s*@page\s+"([^"]+)"/gm)) {
            rows.push({ template: m[1], file: path.relative(path.join(dir, '..', '..'), file) });
        }
    }
    rows.sort((a, b) => a.template.localeCompare(b.template));
    return rows;
}

export const SETTINGS_SECTIONS = ['profile', 'company', 'general', 'menu', 'telegram'];

async function firstItemId(token, apiPath, predicate = () => true) {
    const r = await apiRequest('GET', apiPath, { token });
    if (!r.ok) return null;
    const items = Array.isArray(r.json) ? r.json : r.json?.items || [];
    const found = items.find(predicate) || items[0];
    return found ? found.id : null;
}

/** {id} şablonları için gerçek ID'ler (admin token ile). */
export async function resolveRouteIds(token) {
    const ids = {
        product: await firstItemId(token, '/api/products?pageNumber=1&pageSize=50', (p) => /^LDR-/.test(p.code)),
        category: await firstItemId(token, '/api/categories'),
        warehouse: await firstItemId(token, '/api/warehouses'),
        customer: await firstItemId(token, '/api/customers?pageNumber=1&pageSize=50', (c) => c.id === 1),
        salesOrder: await firstItemId(token, '/api/salesorders?pageNumber=1&pageSize=50', (o) => o.status === 3),
        invoice: await firstItemId(token, '/api/invoices?pageNumber=1&pageSize=50', (i) => i.status === 2),
        stockMovement: await firstItemId(token, '/api/stock-movements?pageNumber=1&pageSize=5'),
    };
    return ids;
}

/** Şablonu somut URL(ler)e çevirir. */
export function expandTemplate(template, ids) {
    const t = template;
    if (t.includes('{Section}')) return SETTINGS_SECTIONS.map((s) => t.replace('{Section}', s));
    if (!t.includes('{')) return [t];
    const pick = () => {
        if (t.startsWith('/products/')) return ids.product;
        if (t.startsWith('/categories/')) return ids.category;
        if (t.startsWith('/warehouses/')) return ids.warehouse;
        if (t.startsWith('/customers/')) return ids.customer;
        if (t.startsWith('/sales-orders/')) return ids.salesOrder;
        if (t.startsWith('/invoices/')) return ids.invoice;
        if (t.startsWith('/stock-movements/')) return ids.stockMovement;
        return null;
    };
    const id = pick();
    return id ? [t.replace(/\{[^}]+\}/, String(id))] : [];
}
