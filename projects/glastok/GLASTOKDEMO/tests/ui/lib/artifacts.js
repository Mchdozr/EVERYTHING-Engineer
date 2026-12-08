// Test çıktıları (ekran görüntüleri, ölçüm JSON'ları) — repo dışına yazılması önerilir
// (E2E_ARTIFACTS_DIR). Şifre/token ASLA buraya yazılmaz.

import fs from 'node:fs';
import path from 'node:path';
import { env, ensureDir } from './env.js';

export function slug(text) {
    return String(text)
        .normalize('NFKD')
        .replace(/[̀-ͯ]/g, '')
        .replace(/[^a-zA-Z0-9]+/g, '-')
        .replace(/^-+|-+$/g, '')
        .toLowerCase()
        .slice(0, 80) || 'root';
}

export function artifactPath(...parts) {
    const p = path.join(env.artifactsDir, ...parts);
    ensureDir(path.dirname(p));
    return p;
}

/** Ekran görüntüsü alır; hata olursa testi düşürmez. Dosya yolunu döner. */
export async function snap(page, name, { fullPage = false, dir = 'screens' } = {}) {
    const file = artifactPath(dir, `${slug(name)}.png`);
    try {
        await page.screenshot({ path: file, fullPage, timeout: 15000 });
        return file;
    } catch (err) {
        return `screenshot-failed: ${err.message.split('\n')[0]}`;
    }
}

/** Ölçüm/sonuç kaydı: artifacts/results/<name>.json */
export function writeResult(name, data) {
    const file = artifactPath('results', `${slug(name)}.json`);
    fs.writeFileSync(file, JSON.stringify(data, null, 2), 'utf8');
    return file;
}

/** Ölçüm/sonuç kaydını artifacts/results/<name>.json içine birleştirir (anahtar bazında). */
export function mergeResult(name, key, value) {
    const file = artifactPath('results', `${slug(name)}.json`);
    let current = {};
    try { current = JSON.parse(fs.readFileSync(file, 'utf8')); } catch { current = {}; }
    current[key] = value;
    fs.writeFileSync(file, JSON.stringify(current, null, 2), 'utf8');
    return file;
}
