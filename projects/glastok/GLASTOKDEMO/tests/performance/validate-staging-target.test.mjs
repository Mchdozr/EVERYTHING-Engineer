import test from 'node:test';
import assert from 'node:assert/strict';
import { validateStagingTarget } from './validate-staging-target.mjs';

const publicDns = async () => [{ address: '203.0.113.10', family: 4 }];

test('accepts only an exact normalized HTTPS allowlist match', async () => {
    assert.equal(
        await validateStagingTarget(
            'https://Perf-Staging.Example.com./api',
            'other.example.com, perf-staging.example.com',
            publicDns),
        'perf-staging.example.com');
});

for (const [name, url, allowlist] of [
    ['invalid URL', 'not-a-url', 'staging.example.com'],
    ['HTTP URL', 'http://staging.example.com', 'staging.example.com'],
    ['IPv4 literal', 'https://127.0.0.1', '127.0.0.1'],
    ['IPv6 literal', 'https://[::1]', '::1'],
    ['URL credentials', 'https://user:pass@staging.example.com', 'staging.example.com'],
    ['production trailing dot', 'https://api.demo.glastok.com.', 'api.demo.glastok.com'],
    ['production in allowlist', 'https://api.demo.glastok.com', 'api.demo.glastok.com'],
    ['empty allowlist', 'https://staging.example.com', ''],
    ['hostname alias', 'https://alias.example.com', 'staging.example.com'],
]) {
    test(`rejects ${name}`, async () => {
        await assert.rejects(validateStagingTarget(url, allowlist, publicDns));
    });
}

for (const address of [
    '0.0.0.0',
    '10.1.2.3',
    '100.64.0.1',
    '127.0.0.1',
    '169.254.169.254',
    '172.16.0.1',
    '192.168.1.1',
    '224.0.0.1',
    '::',
    '::1',
    'fc00::1',
    'fe80::1',
    'ff02::1',
    '::ffff:127.0.0.1',
]) {
    test(`rejects DNS resolution to ${address}`, async () => {
        const lookup = async () => [{ address, family: address.includes(':') ? 6 : 4 }];
        await assert.rejects(
            validateStagingTarget(
                'https://staging.example.com',
                'staging.example.com',
                lookup),
            /forbidden network/);
    });
}

test('rejects a CNAME chain resolving to a private address', async () => {
    const cnameResult = async () => [{ address: '10.20.30.40', family: 4 }];
    await assert.rejects(
        validateStagingTarget(
            'https://alias.example.com',
            'alias.example.com',
            cnameResult),
        /forbidden network/);
});
