import fs from 'node:fs';
import path from 'node:path';
import { chromium } from '@playwright/test';
import { env, assertSafeTarget, ensureDir, runId } from './lib/env.js';
import { apiLogin } from './lib/api.js';
import { loginViaUi } from './lib/blazor.js';

async function probe(url) {
    try {
        const res = await fetch(url, { redirect: 'manual' });
        return res.status;
    } catch (err) {
        return `unreachable (${err.cause?.code || err.message})`;
    }
}

export default async function globalSetup() {
    assertSafeTarget();
    ensureDir(env.artifactsDir);

    const uiStatus = await probe(`${env.uiBaseUrl}/health`);
    const apiStatus = await probe(`${env.apiBaseUrl}/health`);
    if (uiStatus !== 200) throw new Error(`UI erişilemiyor: ${env.uiBaseUrl}/health -> ${uiStatus}`);
    if (apiStatus !== 200) throw new Error(`API erişilemiyor: ${env.apiBaseUrl}/health -> ${apiStatus}`);

    // Admin kimlik bilgisi doğrulaması (değer loglanmaz).
    await apiLogin(env.adminUsername, env.adminPassword);

    // GÜV-13: oturum HttpOnly çerezde. Çalıştırma başına BİR KEZ arayüzden admin girişi yapılır, çerez
    // dosyaya (600) yazılır; injectSession her context'e ekler. Worker yeniden başlasa da yeni giriş
    // yapılmaz (API giriş hız sınırı). Değer loglanmaz.
    const browser = await chromium.launch(process.env.E2E_CHROMIUM_PATH ? { executablePath: process.env.E2E_CHROMIUM_PATH } : {});
    try {
        const context = await browser.newContext({ baseURL: env.uiBaseUrl });
        await loginViaUi(await context.newPage(), env.adminUsername, env.adminPassword);
        ensureDir(path.dirname(env.adminCookiesPath));
        fs.writeFileSync(env.adminCookiesPath, JSON.stringify(await context.cookies()), { mode: 0o600 });
    } finally {
        await browser.close();
    }

    // Worker süreçleri aynı çalıştırma kimliğini kullansın (UI-E2E-<runId>-n veri adları).
    process.env.E2E_RUN_ID = runId;

    fs.writeFileSync(path.join(env.artifactsDir, 'run-info.json'), JSON.stringify({
        startedAt: new Date().toISOString(),
        uiBaseUrl: env.uiBaseUrl,
        apiBaseUrl: env.apiBaseUrl,
        adminUsername: env.adminUsername,
        runId,
        capacityLevels: env.capacityLevels,
        idleSeconds: env.idleSeconds,
    }, null, 2));
}
