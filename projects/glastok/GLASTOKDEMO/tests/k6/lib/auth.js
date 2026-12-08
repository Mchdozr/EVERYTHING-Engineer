import http from 'k6/http';
import { check, fail } from 'k6';
import { Rate } from 'k6/metrics';

export const authErrors = new Rate('auth_errors');

export function login(baseUrl) {
    const username = __ENV.PERF_USERNAME;
    const password = __ENV.PERF_PASSWORD;

    if (!username || !password) {
        fail('PERF_USERNAME ve PERF_PASSWORD zorunludur.');
    }

    const response = http.post(
        `${baseUrl}/api/auth/login`,
        JSON.stringify({ username, password, rememberMe: false }),
        {
            headers: { 'Content-Type': 'application/json' },
            tags: { name: 'Auth Login' },
        },
    );

    authErrors.add(response.status === 401 || response.status === 403);
    const valid = check(response, {
        'login status 200': (r) => r.status === 200,
        'login token returned': (r) => Boolean(r.json('token')),
    });

    if (!valid) {
        fail(`Performans testi kimlik doğrulaması başarısız (HTTP ${response.status}).`);
    }

    return response.json('token');
}

export function authParams(token, endpointName, extra = {}) {
    return {
        ...extra,
        headers: {
            ...(extra.headers || {}),
            Authorization: `Bearer ${token}`,
        },
        tags: { ...(extra.tags || {}), name: endpointName, endpoint: endpointName },
    };
}

export function recordAuthError(response, endpointName) {
    authErrors.add(response.status === 401 || response.status === 403, {
        endpoint: endpointName,
    });
}
