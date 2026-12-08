import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate, Trend } from 'k6/metrics';
import { authParams, login, recordAuthError } from './lib/auth.js';
import { addResponseMetrics } from './lib/http-metrics.js';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5015';
const errors = new Rate('errors');
const dashboardDuration = new Trend('dashboard_duration', true);
const dashboardResponseSize = new Trend('dashboard_response_size');

export const options = {
    scenarios: {
        dashboard: {
            executor: 'constant-vus',
            vus: Number(__ENV.DASHBOARD_VUS || 5),
            duration: __ENV.DASHBOARD_DURATION || '2m',
        },
    },
    thresholds: {
        errors: ['rate<0.01'],
        auth_errors: ['rate==0'],
        dashboard_duration: ['p(95)<500', 'p(99)<1000'],
        dashboard_response_size: ['p(95)<32768'],
    },
};

export function setup() {
    return { token: login(BASE_URL) };
}

export default function (data) {
    get(data.token, '/api/dashboard/summary', 'Dashboard Summary', dashboardDuration, dashboardResponseSize);

    sleep(Math.random() * 2 + 1);
}

function get(token, path, endpointName, durationMetric, sizeMetric) {
    const response = http.get(`${BASE_URL}${path}`, authParams(token, endpointName));
    addResponseMetrics(response, durationMetric, sizeMetric);
    recordAuthError(response, endpointName);
    const valid = check(response, {
        [`${endpointName} status 200`]: (r) => r.status === 200,
        [`${endpointName} contract`]: (r) => {
            if (r.status !== 200) return false;
            try {
                const body = r.json();
                return ['productCount', 'warehouseCount', 'categoryCount', 'lowStock',
                    'recentMovements', 'warehouseMovements']
                    .every((field) => Object.prototype.hasOwnProperty.call(body, field));
            } catch (_) {
                return false;
            }
        },
    });
    errors.add(!valid);
}

export function handleSummary(data) {
    return {
        [__ENV.RESULTS_PATH || 'tests/k6/results/dashboard-summary.json']: JSON.stringify(data, null, 2),
    };
}
