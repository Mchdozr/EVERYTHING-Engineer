import path from 'node:path';
import { defineConfig } from '@playwright/test';
import { env, assertSafeTarget } from './lib/env.js';

// Canlı ortama karşı yanlışlıkla çalıştırmayı daha config yüklenirken engelle.
assertSafeTarget();

const launchOptions = {};
if (process.env.E2E_CHROMIUM_PATH) {
    // Ör. /opt/pw-browsers/chromium — npm playwright sürümü kurulu tarayıcı build'iyle eşleşmezse.
    launchOptions.executablePath = process.env.E2E_CHROMIUM_PATH;
}

export default defineConfig({
    testDir: './specs',
    globalSetup: './global-setup.js',
    // Paylaşılan stack'e yük bindirmemek için seri çalışır (kapasite testi kendi context'lerini açar).
    fullyParallel: false,
    workers: 1,
    retries: 0,
    timeout: 240_000,
    expect: { timeout: 15_000 },
    outputDir: path.join(env.artifactsDir, 'test-results'),
    reporter: [
        ['list'],
        ['json', { outputFile: path.join(env.artifactsDir, 'results.json') }],
        ['html', { outputFolder: path.join(env.artifactsDir, 'html-report'), open: 'never' }],
    ],
    use: {
        baseURL: env.uiBaseUrl,
        viewport: { width: 1366, height: 900 },
        locale: 'tr-TR',
        timezoneId: 'Europe/Istanbul',
        acceptDownloads: true,
        actionTimeout: 15_000,
        navigationTimeout: 30_000,
        // Trace'ler form değerlerini (şifre dahil) içerebilir → varsayılan kapalı.
        trace: process.env.E2E_TRACE === '1' ? 'retain-on-failure' : 'off',
        screenshot: 'only-on-failure',
        video: 'off',
        launchOptions,
    },
    projects: [
        { name: 'chromium', use: { browserName: 'chromium' } },
    ],
});
