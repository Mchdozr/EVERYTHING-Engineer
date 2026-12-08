import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';

const helperUrl = new URL('../k6/lib/http-metrics.js', import.meta.url);
const helperSource = await readFile(helperUrl, 'utf8');
const moduleUrl = `data:text/javascript;base64,${Buffer.from(helperSource).toString('base64')}`;
const { utf8ByteLength } = await import(moduleUrl);

test('UTF-8 byte length matches runtime encoding', () => {
    for (const value of ['', 'plain ascii', 'Türkçe ürün', 'stok 📦 ölçümü', '\ud800']) {
        assert.equal(utf8ByteLength(value), Buffer.byteLength(value, 'utf8'));
    }
});
