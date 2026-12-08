import net from 'node:net';
import dns from 'node:dns/promises';
import { fileURLToPath } from 'node:url';

const productionHosts = new Set([
    'glastok.com',
    'www.glastok.com',
    'demo.glastok.com',
    'api.demo.glastok.com',
]);

function normalizeHost(value) {
    return value
        .trim()
        .toLowerCase()
        .replace(/^\[|\]$/g, '')
        .replace(/\.+$/g, '');
}

function isForbiddenAddress(address) {
    const normalized = address.toLowerCase();
    const mappedIpv4 = normalized.match(/^::ffff:(\d+\.\d+\.\d+\.\d+)$/)?.[1];
    if (mappedIpv4) return isForbiddenAddress(mappedIpv4);

    const family = net.isIP(normalized);
    if (family === 4) {
        const [a, b] = normalized.split('.').map(Number);
        return a === 0
            || a === 10
            || a === 100 && b >= 64 && b <= 127
            || a === 127
            || a === 169 && b === 254
            || a === 172 && b >= 16 && b <= 31
            || a === 192 && (b === 0 || b === 168)
            || a === 198 && (b === 18 || b === 19)
            || a >= 224;
    }
    if (family === 6) {
        return normalized === '::'
            || normalized === '::1'
            || normalized.startsWith('fc')
            || normalized.startsWith('fd')
            || /^fe[89ab]/.test(normalized)
            || normalized.startsWith('ff');
    }
    return true;
}

export async function validateStagingTarget(
    baseUrl,
    allowedHostsValue,
    lookup = dns.lookup) {
    if (!baseUrl) throw new Error('STAGING_BASE_URL is required.');

    let target;
    try {
        target = new URL(baseUrl);
    } catch {
        throw new Error('STAGING_BASE_URL must be a valid absolute URL.');
    }

    if (target.protocol !== 'https:') throw new Error('External staging requires HTTPS.');
    if (target.username || target.password) {
        throw new Error('Credentials in STAGING_BASE_URL are forbidden.');
    }

    const host = normalizeHost(target.hostname);
    if (!host || net.isIP(host) || host === 'localhost') {
        throw new Error('IP literals and localhost are forbidden staging targets.');
    }
    if (productionHosts.has(host)) {
        throw new Error('Production targets are forbidden for performance tests.');
    }

    const allowedHosts = (allowedHostsValue || '')
        .split(/[\s,]+/)
        .map(normalizeHost)
        .filter(Boolean);
    if (allowedHosts.length === 0) {
        throw new Error('PERF_STAGING_ALLOWED_HOSTS must not be empty.');
    }
    if (allowedHosts.some(candidate => net.isIP(candidate) || productionHosts.has(candidate))) {
        throw new Error('The staging allowlist contains a forbidden host.');
    }
    if (!allowedHosts.includes(host)) {
        throw new Error('The staging hostname is not allowlisted.');
    }

    const addresses = await lookup(host, { all: true, verbatim: true });
    if (!Array.isArray(addresses) || addresses.length === 0) {
        throw new Error('The staging hostname did not resolve.');
    }
    if (addresses.some(result => isForbiddenAddress(result.address))) {
        throw new Error('The staging hostname resolves to a forbidden network.');
    }

    return host;
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
    try {
        await validateStagingTarget(
            process.env.BASE_URL,
            process.env.PERF_STAGING_ALLOWED_HOSTS);
    } catch (error) {
        console.error(`::error::${error.message}`);
        process.exitCode = 1;
    }
}
