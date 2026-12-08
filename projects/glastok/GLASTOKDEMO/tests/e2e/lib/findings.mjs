// Test sırasında ölçülen değerleri/kanıtları rapora aktarmak için JSON satırları yazar.
// E2E_RESULTS_DIR tanımlı değilse yalnızca konsola yazar.
import { appendFileSync, mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { config } from './config.mjs';

let file;
function target() {
    if (!config.resultsDir) return null;
    if (!file) {
        mkdirSync(config.resultsDir, { recursive: true });
        file = join(config.resultsDir, 'e2e-evidence.jsonl');
    }
    return file;
}

/**
 * @param {string} id   Kısa kimlik (ör. "CONC-01")
 * @param {object} data Ölçümler / kanıt
 */
export function record(id, data) {
    const line = JSON.stringify({ id, at: new Date().toISOString(), ...data });
    const f = target();
    if (f) appendFileSync(f, line + '\n');
    if (process.env.E2E_VERBOSE === '1') console.log(`[evidence] ${line}`);
}

/** Basit yüzdelik hesap (ms dizileri için). */
export function percentile(values, p) {
    if (!values.length) return 0;
    const sorted = [...values].sort((a, b) => a - b);
    const idx = Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1);
    return Math.round(sorted[Math.max(0, idx)]);
}
