import test from 'node:test';
import assert from 'node:assert/strict';
import { checkStagingHealth } from './check-staging-health.mjs';

test('health check disables redirect following', async () => {
    let options;
    await checkStagingHealth('https://staging.example.com', async (_url, requestOptions) => {
        options = requestOptions;
        return { status: 204 };
    });

    assert.equal(options.redirect, 'manual');
});

test('health check rejects redirects', async () => {
    await assert.rejects(
        checkStagingHealth(
            'https://staging.example.com',
            async () => ({ status: 302 })),
        /HTTP 302/);
});
