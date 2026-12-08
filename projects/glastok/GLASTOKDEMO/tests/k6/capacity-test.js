// Kapasite (sınır) testi: kademeli artan eşzamanlı kullanıcı ile gerçekçi okuma/yazma karışımı.
// Amaç: hangi kullanıcı sayısında gecikmenin/hata oranının kabul edilemez hale geldiğini bulmak.
//
// Çalıştırma (izole test ortamı, API ASPNETCORE_ENVIRONMENT=Performance):
//   k6 run -e BASE_URL=http://localhost:5015 -e PERF_USERNAME=admin -e PERF_PASSWORD=... tests/k6/capacity-test.js
// Kademeler STEPS ile değiştirilebilir: -e STEPS=10,25,50,100 -e STEP_SECONDS=60
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate, Trend, Counter } from 'k6/metrics';
import { authParams, login } from './lib/auth.js';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5015';
const STEPS = (__ENV.STEPS || '10,25,50,100,150').split(',').map((s) => parseInt(s, 10));
const STEP_SECONDS = parseInt(__ENV.STEP_SECONDS || '60', 10);
const THINK = parseFloat(__ENV.THINK_SECONDS || '1');

const errors = new Rate('errors');
const serverErrors = new Counter('server_errors_5xx');
const conflicts = new Counter('business_rejections_4xx');
const metrics = {};
const failures = {};
for (const name of ['dashboard', 'products', 'stock_report', 'movements_list', 'stock_in', 'stock_out', 'invoice_create', 'invoice_issue', 'orders_list']) {
    metrics[name] = new Trend(`${name}_duration`, true);
    failures[name] = new Rate(`${name}_failed`);
}

export const options = {
    maxRedirects: 0,
    discardResponseBodies: false,
    scenarios: {
        steps: {
            executor: 'ramping-vus',
            startVUs: 0,
            stages: STEPS.flatMap((vus) => [{ duration: '10s', target: vus }, { duration: `${STEP_SECONDS}s`, target: vus }]),
            gracefulRampDown: '10s',
        },
    },
    thresholds: {
        errors: ['rate<0.05'],
        server_errors_5xx: ['count<1'],
    },
    summaryTrendStats: ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max', 'count'],
};

export function setup() {
    const token = login(BASE_URL);
    const p = authParams(token, 'setup', { headers: { 'Content-Type': 'application/json' } });
    const suffix = `${Date.now()}`.slice(-8);
    const cat = http.post(`${BASE_URL}/api/categories`, JSON.stringify({ name: `CAP-KAT-${suffix}`, description: 'k6' }), p).json();
    const wh = http.post(`${BASE_URL}/api/warehouses`, JSON.stringify({ name: `CAP-DEPO-${suffix}`, code: `CAP${suffix}`, address: 'k6' }), p).json();
    const products = [];
    for (let i = 0; i < 60; i++) {
        const prod = http.post(`${BASE_URL}/api/products`, JSON.stringify({ code: `CAP-${suffix}-${i}`, name: `Kapasite urun ${i}`, categoryId: cat.id, unitPrice: 100 + i, minStockLevel: 0 }), p).json();
        const seed = http.post(`${BASE_URL}/api/stock-movements`, JSON.stringify({ productId: prod.id, warehouseId: wh.id, movementType: 1, quantity: 500000, notes: 'k6 seed' }), p);
        if (seed.status !== 201) throw new Error(`Kurulum başarısız: stok girişi ${seed.status} ${seed.body}`);
        products.push(prod.id);
    }
    const customerRes = http.post(`${BASE_URL}/api/customers`, JSON.stringify({ type: 2, name: `CAP-MUSTERI-${suffix}`, companyName: `CAP Musteri ${suffix} Ltd.`, taxNumber: String(1000000000 + Math.floor(Math.random() * 8999999999)).slice(0, 10), taxOffice: 'Test' }), p);
    if (customerRes.status !== 201 || !wh.id || !cat.id || products.length === 0) {
        throw new Error(`Kurulum başarısız: müşteri ${customerRes.status} ${customerRes.body}`);
    }
    return { token, warehouseId: wh.id, products, customerId: customerRes.json('id') };
}

function rec(res, name, okStatuses = [200, 201, 204]) {
    metrics[name].add(res.timings.duration);
    const ok = okStatuses.includes(res.status);
    failures[name].add(!ok);
    errors.add(!ok);
    if (res.status >= 500 || res.status === 0) serverErrors.add(1, { endpoint: name });
    else if (!ok) conflicts.add(1, { endpoint: name, status: String(res.status) });
    check(res, { [`${name} ok`]: () => ok });
    return res;
}

export default function (data) {
    const get = (path, name) => rec(http.get(`${BASE_URL}${path}`, authParams(data.token, name)), name);
    const post = (path, body, name) => rec(http.post(`${BASE_URL}${path}`, JSON.stringify(body), authParams(data.token, name, { headers: { 'Content-Type': 'application/json' } })), name);
    const pid = data.products[Math.floor(Math.random() * data.products.length)];
    const roll = Math.random();

    if (roll < 0.20) get('/api/dashboard/summary', 'dashboard');
    else if (roll < 0.40) get(`/api/products?pageNumber=1&pageSize=20`, 'products');
    else if (roll < 0.50) get(`/api/reports/stock-levels?pageNumber=1&pageSize=50`, 'stock_report');
    else if (roll < 0.60) get(`/api/stock-movements?pageNumber=1&pageSize=50`, 'movements_list');
    else if (roll < 0.70) get(`/api/salesorders?pageNumber=1&pageSize=20`, 'orders_list');
    else if (roll < 0.80) post('/api/stock-movements', { productId: pid, warehouseId: data.warehouseId, movementType: 1, quantity: 1, notes: 'k6' }, 'stock_in');
    else if (roll < 0.90) post('/api/stock-movements', { productId: pid, warehouseId: data.warehouseId, movementType: 2, quantity: 1, notes: 'k6' }, 'stock_out');
    else {
        const inv = post('/api/invoices', { customerId: data.customerId, warehouseId: data.warehouseId, notes: 'k6', items: [{ productId: pid, quantity: 1, unitPrice: 100, vatRate: 20, discountRate: 0 }] }, 'invoice_create');
        if (inv.status === 201) {
            const id = inv.json('id');
            rec(http.put(`${BASE_URL}/api/invoices/${id}/issue`, '{}', authParams(data.token, 'invoice_issue', { headers: { 'Content-Type': 'application/json' } })), 'invoice_issue');
        }
    }
    sleep(THINK * (0.5 + Math.random()));
}

export function handleSummary(data) {
    return {
        stdout: textSummary(data),
        [__ENV.RESULTS_PATH || 'capacity-summary.json']: JSON.stringify(data, null, 2),
    };
}

function textSummary(data) {
    const lines = ['', 'Kapasite testi özeti', '--------------------'];
    for (const [name, m] of Object.entries(data.metrics)) {
        if (!name.endsWith('_duration') || !m.values) continue;
        const v = m.values;
        lines.push(`${name.padEnd(26)} n=${String(v.count).padStart(6)}  p50=${Math.round(v.med)}ms  p95=${Math.round(v['p(95)'])}ms  p99=${Math.round(v['p(99)'])}ms  max=${Math.round(v.max)}ms`);
    }
    const failed = Object.entries(data.metrics)
        .filter(([n, m]) => n.endsWith('_failed') && (m.values?.rate ?? 0) > 0)
        .map(([n, m]) => `${n.replace('_failed', '')}=${((m.values.rate) * 100).toFixed(1)}%`);
    if (failed.length) lines.push(`başarısız oranlar: ${failed.join('  ')}`);
    const e = data.metrics.errors?.values?.rate ?? 0;
    lines.push(`hata oranı=${(e * 100).toFixed(2)}%  5xx=${data.metrics.server_errors_5xx?.values?.count ?? 0}  4xx-iş-kuralı=${data.metrics.business_rejections_4xx?.values?.count ?? 0}`);
    lines.push(`toplam istek=${data.metrics.http_reqs?.values?.count}  rps=${(data.metrics.http_reqs?.values?.rate ?? 0).toFixed(1)}`);
    return lines.join('\n') + '\n';
}
