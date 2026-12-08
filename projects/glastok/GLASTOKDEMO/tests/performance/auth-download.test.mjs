import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { readFile } from 'node:fs/promises';

const authSource = await readFile(
    new URL('../../EstokDemo.Blazor/wwwroot/js/auth.js', import.meta.url),
    'utf8');

function createContext(overrides = {}) {
    const removedKeys = [];
    const sessionStorage = {
        getItem: () => null,
        setItem: () => {},
        removeItem: key => { removedKeys.push(key); },
    };
    const window = {
        location: { pathname: '/', search: '', replace: () => {} },
        glasstockAuth: null,
        ...overrides,
    };
    window.window = window;
    const context = {
        window,
        sessionStorage,
        console,
        AbortController,
        Blob,
        URL,
        Uint8Array,
        setTimeout,
        atob: value => Buffer.from(value, 'base64').toString('binary'),
        document: {
            createElement: () => ({ click: () => {}, remove: () => {} }),
            body: { appendChild: () => {}, removeChild: () => {} },
        },
        navigator: { userAgent: '' },
        ...overrides,
    };
    vm.runInNewContext(authSource, context);
    context.removedKeys = removedKeys;
    return context;
}

test('file picker cancellation performs no fetch', async () => {
    let fetchCalls = 0;
    const context = createContext({
        fetch: async () => {
            fetchCalls++;
            throw new Error('fetch should not run');
        },
    });
    context.window.showSaveFilePicker = async () => {
        throw new DOMException('cancelled', 'AbortError');
    };

    await context.window.glasstockDownloads.downloadAuthorizedStream('/download', 'report.csv');

    assert.equal(fetchCalls, 0);
});

test('stream failure aborts fetch and file writer', async () => {
    let requestSignal;
    let writerAborted = false;
    const writable = {
        abort: async () => { writerAborted = true; },
    };
    const context = createContext({
        fetch: async (_url, options) => {
            requestSignal = options.signal;
            return {
                ok: true,
                status: 200,
                body: {
                    pipeTo: async (_writer, pipeOptions) => {
                        assert.equal(pipeOptions.signal, requestSignal);
                        throw new Error('write failed');
                    },
                },
                headers: { get: () => null },
            };
        },
    });
    context.window.showSaveFilePicker = async () => ({
        createWritable: async () => writable,
    });

    await assert.rejects(
        context.window.glasstockDownloads.downloadAuthorizedStream('/download', 'report.csv'),
        /write failed/);

    assert.equal(requestSignal.aborted, true);
    assert.equal(writerAborted, true);
});

// GÜV-13 (BFF): token tarayıcıda yok; indirme oturum çereziyle gider.
test('download sends no Authorization header and relies on the session cookie', async () => {
    let requestOptions;
    const context = createContext({
        fetch: async (_url, options) => {
            requestOptions = options;
            return {
                ok: true,
                status: 200,
                body: { getReader: () => ({ read: async () => ({ done: true }) }) },
                headers: { get: () => null },
            };
        },
    });

    await context.window.glasstockDownloads.downloadAuthorizedStream('/downloads/stock-report', 'report.csv');

    assert.equal(requestOptions.credentials, 'same-origin');
    assert.equal(requestOptions.headers, undefined);
});

test('completeLogin redeems the ticket with the BFF header and reports failure', async () => {
    const calls = [];
    let replaced = null;
    const context = createContext({
        fetch: async (url, options) => {
            calls.push({ url, options });
            return { ok: calls.length === 1 };
        },
    });
    context.window.location.replace = url => { replaced = url; };

    assert.equal(await context.window.glasstockAuth.completeLogin('bilet-1', '/products'), true);
    assert.equal(replaced, '/products');
    assert.equal(calls[0].url, '/bff/complete-login');
    assert.equal(calls[0].options.method, 'POST');
    assert.equal(calls[0].options.headers['X-Glastok-Bff'], '1');
    assert.deepEqual(JSON.parse(calls[0].options.body), { ticket: 'bilet-1' });

    replaced = null;
    assert.equal(await context.window.glasstockAuth.completeLogin('bilet-2', '//evil.example'), false);
    assert.equal(replaced, null);
});

test('open redirect is not possible after login', async () => {
    let replaced = null;
    const context = createContext({ fetch: async () => ({ ok: true }) });
    context.window.location.replace = url => { replaced = url; };

    await context.window.glasstockAuth.completeLogin('bilet', '//evil.example/path');

    assert.equal(replaced, '/');
});

test('legacy tokens left in sessionStorage are removed on load', () => {
    const context = createContext({ fetch: async () => ({ ok: true }) });

    assert.deepEqual(
        [...context.removedKeys].sort(),
        ['glasstock-auth-token', 'glasstock-refresh-token', 'glasstock-user']);
    assert.equal(typeof context.window.glasstockAuth.getToken, 'undefined');
});
