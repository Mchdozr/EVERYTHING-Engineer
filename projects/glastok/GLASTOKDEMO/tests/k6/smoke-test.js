import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate, Trend } from 'k6/metrics';
import { authParams, login, recordAuthError } from './lib/auth.js';
import { addResponseMetrics } from './lib/http-metrics.js';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5015';
const errors = new Rate('errors');
const endpointMetrics = {
    products: metrics('products'),
    categories: metrics('categories'),
    warehouses: metrics('warehouses'),
    movements: metrics('movements'),
    stock_levels: metrics('stock_levels'),
    low_stock: metrics('low_stock'),
    sales_trends: metrics('sales_trends'),
};

const endpoints = [
    ['products', '/api/products?pageNumber=1&pageSize=10', 'Products List'],
    ['categories', '/api/categories', 'Categories'],
    ['warehouses', '/api/warehouses', 'Warehouses'],
    ['movements', '/api/stock-movements?pageNumber=1&pageSize=50', 'Stock Movements'],
    ['stock_levels', '/api/reports/stock-levels?pageNumber=1&pageSize=50', 'Stock Levels Report'],
    ['low_stock', '/api/reports/low-stock?pageNumber=1&pageSize=50', 'Low Stock Report'],
    ['sales_trends', '/api/reports/sales-trends?days=30', 'Sales Trends'],
];

export const options = {
    vus: 1,
    duration: __ENV.SMOKE_DURATION || '1m',
    thresholds: {
        errors: ['rate<0.1'],
        auth_errors: ['rate==0'],
        ...durationThresholds(Object.keys(endpointMetrics), 2000, 3000),
    },
};

export function setup() {
    return { token: login(BASE_URL) };
}

export default function (data) {
    for (const [key, path, name] of endpoints) {
        const response = http.get(`${BASE_URL}${path}`, authParams(data.token, name));
        record(endpointMetrics[key], response, name);
        sleep(0.5);
    }
}

function metrics(name) {
    return {
        duration: new Trend(`${name}_duration`, true),
        responseSize: new Trend(`${name}_response_size`),
    };
}

function record(metric, response, name) {
    addResponseMetrics(response, metric.duration, metric.responseSize);
    recordAuthError(response, name);
    errors.add(!check(response, { [`${name} status 200`]: (r) => r.status === 200 }));
}

function durationThresholds(names, p95, p99) {
    return Object.fromEntries(names.map((name) => [
        `${name}_duration`,
        [`p(95)<${p95}`, `p(99)<${p99}`],
    ]));
}

export function handleSummary(data) {
    return {
        [__ENV.RESULTS_PATH || 'tests/k6/results/smoke-summary.json']: JSON.stringify(data, null, 2),
    };
}
