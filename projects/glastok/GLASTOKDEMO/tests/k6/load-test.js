import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate, Trend } from 'k6/metrics';
import { authParams, login, recordAuthError } from './lib/auth.js';
import { addResponseMetrics } from './lib/http-metrics.js';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5015';
const errors = new Rate('errors');
const productsDuration = new Trend('products_duration', true);
const productsResponseSize = new Trend('products_response_size');
const productSearchDuration = new Trend('product_search_duration', true);
const productSearchResponseSize = new Trend('product_search_response_size');
const categoriesDuration = new Trend('categories_duration', true);
const categoriesResponseSize = new Trend('categories_response_size');
const warehousesDuration = new Trend('warehouses_duration', true);
const warehousesResponseSize = new Trend('warehouses_response_size');
const movementsDuration = new Trend('movements_duration', true);
const movementsResponseSize = new Trend('movements_response_size');
const reportsDuration = new Trend('reports_duration', true);
const reportsResponseSize = new Trend('reports_response_size');

export const options = {
    maxRedirects: 0,
    stages: [
        { duration: '2m', target: 50 },
        { duration: '5m', target: 50 },
        { duration: '2m', target: 0 },
    ],
    thresholds: {
        errors: ['rate<0.01'],
        auth_errors: ['rate==0'],
        products_duration: ['p(95)<400', 'p(99)<900'],
        product_search_duration: ['p(95)<600', 'p(99)<1200'],
        categories_duration: ['p(95)<300', 'p(99)<700'],
        warehouses_duration: ['p(95)<300', 'p(99)<700'],
        movements_duration: ['p(95)<700', 'p(99)<1500'],
        reports_duration: ['p(95)<800', 'p(99)<1800'],
    },
};

export function setup() {
    return { token: login(BASE_URL) };
}

export default function (data) {
    let response = http.get(
        `${BASE_URL}/api/products?pageNumber=1&pageSize=10`,
        authParams(data.token, 'Products List'),
    );
    record(response, 'Products List', productsDuration, productsResponseSize);
    sleep(1);

    response = http.get(
        `${BASE_URL}/api/products?pageNumber=1&pageSize=10&searchTerm=PERF`,
        authParams(data.token, 'Products Search'),
    );
    record(response, 'Products Search', productSearchDuration, productSearchResponseSize);
    sleep(0.5);

    response = http.get(`${BASE_URL}/api/categories`, authParams(data.token, 'Categories'));
    record(response, 'Categories', categoriesDuration, categoriesResponseSize);
    sleep(0.5);

    response = http.get(`${BASE_URL}/api/warehouses`, authParams(data.token, 'Warehouses'));
    record(response, 'Warehouses', warehousesDuration, warehousesResponseSize);
    sleep(0.5);

    response = http.get(
        `${BASE_URL}/api/stock-movements?pageNumber=1&pageSize=50`,
        authParams(data.token, 'Stock Movements'),
    );
    record(response, 'Stock Movements', movementsDuration, movementsResponseSize);
    sleep(1);

    if (Math.random() < 0.3) {
        response = http.get(
            `${BASE_URL}/api/reports/stock-levels?pageNumber=1&pageSize=50`,
            authParams(data.token, 'Stock Levels Report'),
        );
        record(response, 'Stock Levels Report', reportsDuration, reportsResponseSize);
        sleep(1);

        response = http.get(
            `${BASE_URL}/api/reports/sales-trends?days=30`,
            authParams(data.token, 'Sales Trends'),
        );
        record(response, 'Sales Trends', reportsDuration, reportsResponseSize);
        sleep(1);

        response = http.get(
            `${BASE_URL}/api/reports/low-stock?pageNumber=1&pageSize=50`,
            authParams(data.token, 'Low Stock Report'),
        );
        record(response, 'Low Stock Report', reportsDuration, reportsResponseSize);

        response = http.get(
            `${BASE_URL}/api/reports/profitability?pageNumber=1&pageSize=50`,
            authParams(data.token, 'Profitability Report'),
        );
        record(response, 'Profitability Report', reportsDuration, reportsResponseSize);

        response = http.get(
            `${BASE_URL}/api/reports/stock-aging?pageNumber=1&pageSize=50`,
            authParams(data.token, 'Stock Aging Report'),
        );
        record(response, 'Stock Aging Report', reportsDuration, reportsResponseSize);
    }

    sleep(Math.random() * 2 + 1);
}

function record(response, endpointName, durationMetric, sizeMetric) {
    addResponseMetrics(response, durationMetric, sizeMetric);
    recordAuthError(response, endpointName);
    errors.add(!check(response, { [`${endpointName} status 200`]: (r) => r.status === 200 }));
}

export function handleSummary(data) {
    return {
        [__ENV.RESULTS_PATH || 'tests/k6/results/load-summary.json']: JSON.stringify(data, null, 2),
    };
}
