import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter, Rate, Trend } from 'k6/metrics';
import { authParams, login, recordAuthError } from './lib/auth.js';
import { addResponseMetrics } from './lib/http-metrics.js';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5015';
const errors = new Rate('errors');
const timeouts = new Counter('timeouts');
const productsDuration = new Trend('products_duration', true);
const productsResponseSize = new Trend('products_response_size');
const categoriesDuration = new Trend('categories_duration', true);
const categoriesResponseSize = new Trend('categories_response_size');
const warehousesDuration = new Trend('warehouses_duration', true);
const warehousesResponseSize = new Trend('warehouses_response_size');
const movementsDuration = new Trend('movements_duration', true);
const movementsResponseSize = new Trend('movements_response_size');
const reportsDuration = new Trend('reports_duration', true);
const reportsResponseSize = new Trend('reports_response_size');

export const options = {
    stages: [
        { duration: '2m', target: 50 },
        { duration: '3m', target: 100 },
        { duration: '3m', target: 150 },
        { duration: '3m', target: 200 },
        { duration: '2m', target: 200 },
        { duration: '3m', target: 0 },
    ],
    thresholds: {
        errors: ['rate<0.1'],
        auth_errors: ['rate==0'],
        products_duration: ['p(95)<1500', 'p(99)<3000'],
        categories_duration: ['p(95)<1000', 'p(99)<2500'],
        warehouses_duration: ['p(95)<1000', 'p(99)<2500'],
        movements_duration: ['p(95)<2000', 'p(99)<4000'],
        reports_duration: ['p(95)<2500', 'p(99)<5000'],
    },
};

export function setup() {
    return { token: login(BASE_URL) };
}

export default function (data) {
    const random = Math.random();
    if (random < 0.4) {
        request(data.token, '/api/products?pageNumber=1&pageSize=10', 'Products', productsDuration, productsResponseSize);
    } else if (random < 0.6) {
        request(data.token, '/api/categories', 'Categories', categoriesDuration, categoriesResponseSize);
    } else if (random < 0.75) {
        request(data.token, '/api/warehouses', 'Warehouses', warehousesDuration, warehousesResponseSize);
    } else if (random < 0.9) {
        request(data.token, '/api/stock-movements?pageNumber=1&pageSize=50', 'Stock Movements', movementsDuration, movementsResponseSize);
    } else {
        request(data.token, '/api/reports/stock-levels?pageNumber=1&pageSize=50', 'Reports', reportsDuration, reportsResponseSize);
    }

    sleep(Math.random() * 0.5);
}

function request(token, path, endpointName, durationMetric, sizeMetric) {
    const response = http.get(
        `${BASE_URL}${path}`,
        authParams(token, endpointName, { timeout: '10s' }),
    );
    addResponseMetrics(response, durationMetric, sizeMetric);
    recordAuthError(response, endpointName);
    if (response.status === 0) {
        timeouts.add(1);
    }
    errors.add(!check(response, { [`${endpointName} status 200`]: (r) => r.status === 200 }));
}

export function handleSummary(data) {
    return {
        [__ENV.RESULTS_PATH || 'tests/k6/results/stress-summary.json']: JSON.stringify(data, null, 2),
    };
}
