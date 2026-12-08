// Ortam yapılandırması + güvenlik kilidi.
// Bu testler veri oluşturur (UI-E2E- önekli) ve eşzamanlı Blazor oturumları açar.
// YALNIZCA izole test stack'ine karşı çalıştırın — canlı demo/production'a ASLA.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
export const projectRoot = path.resolve(here, '..');

function trimSlash(url) {
    return String(url).replace(/\/+$/, '');
}

function intEnv(name, fallback) {
    const raw = process.env[name];
    if (raw === undefined || raw === '') return fallback;
    const n = Number.parseInt(raw, 10);
    return Number.isFinite(n) ? n : fallback;
}

export const env = Object.freeze({
    uiBaseUrl: trimSlash(process.env.E2E_UI_BASE_URL || 'http://localhost:5112'),
    // API: E2E_API_BASE_URL (yoksa API testleriyle ortak E2E_BASE_URL) — rol kullanıcılarını
    // oluşturmak ve {id}'li rotalar için gerçek kayıt bulmak için kullanılır.
    apiBaseUrl: trimSlash(process.env.E2E_API_BASE_URL || process.env.E2E_BASE_URL || 'http://localhost:5015'),
    adminUsername: process.env.E2E_ADMIN_USERNAME || 'admin',
    adminPassword: process.env.E2E_ADMIN_PASSWORD || '',
    // Testte oluşturulan Sales/Warehouse kullanıcılarının şifresi (karmaşıklık kuralını sağlar).
    userPassword: process.env.E2E_USER_PASSWORD || 'UiE2e!Pass-2026',
    allowedHosts: (process.env.E2E_ALLOWED_HOSTS || '')
        .split(',')
        .map((h) => h.trim().toLowerCase())
        .filter(Boolean),
    artifactsDir: path.resolve(process.env.E2E_ARTIFACTS_DIR || path.join(projectRoot, 'artifacts')),
    // GÜV-13: global-setup'ın kaydettiği admin oturum çerezi (artifacts altında, git'e girmez).
    adminCookiesPath: path.join(
        path.resolve(process.env.E2E_ARTIFACTS_DIR || path.join(projectRoot, 'artifacts')), '.auth', 'admin-cookies.json'),
    // Blazor sayfa kaynakları (@page keşfi). Varsayılan: repo içindeki EstokDemo.Blazor.
    blazorPagesDir: path.resolve(process.env.E2E_BLAZOR_PAGES_DIR
        || path.join(projectRoot, '..', '..', 'EstokDemo.Blazor', 'Components', 'Pages')),
    // docker stats ile bellek örneklemek için Blazor konteyner adı (boş = örnekleme yok).
    blazorContainer: process.env.E2E_BLAZOR_CONTAINER ?? 'gt-blazor',
    apiContainer: process.env.E2E_API_CONTAINER ?? 'gt-api',
    // Kapasite testi seviyeleri (paralel browser context sayısı).
    capacityLevels: (process.env.E2E_CAPACITY_LEVELS || '5,15,30')
        .split(',')
        .map((n) => Number.parseInt(n.trim(), 10))
        .filter((n) => Number.isFinite(n) && n > 0),
    capacityMaxErrorRate: Number.parseFloat(process.env.E2E_CAPACITY_MAX_ERROR_RATE || '0.2'),
    // Oturum testi: sekme boşta bekleme süresi (saniye).
    idleSeconds: intEnv('E2E_IDLE_SECONDS', 150),
    // Sayfa "hazır" bekleme üst sınırı (ms).
    pageReadyTimeoutMs: intEnv('E2E_PAGE_READY_TIMEOUT_MS', 20000),
    // Excel şablonunu DEĞİŞTİRMEDEN yüklemek için 1 yapın (örnek satır ORN-001 ürününü oluşturur!).
    importUnmodifiedTemplate: process.env.E2E_IMPORT_UNMODIFIED_TEMPLATE === '1',
});

const BLOCKED_HOST_PATTERNS = [/(^|\.)glastok\.com$/i, /(^|\.)ledajans\.com$/i];
const BLOCKED_IPS = new Set(['<PROD_SERVER_IP>', '<OLD_VPS_IP>', '<CDN_IP>']);
const DEFAULT_ALLOWED = new Set(['localhost', '127.0.0.1', '[::1]', '::1']);

/**
 * Testlerin yanlışlıkla canlı ortama karşı koşmasını engeller.
 * Yalnızca localhost/127.0.0.1 veya E2E_ALLOWED_HOSTS içindeki host'lara izin verir.
 * Production alan adları/IP'leri allowlist'te olsa bile reddedilir.
 */
export function assertSafeTarget() {
    for (const [label, url] of [['E2E_UI_BASE_URL', env.uiBaseUrl], ['E2E_API_BASE_URL', env.apiBaseUrl]]) {
        let parsed;
        try {
            parsed = new URL(url);
        } catch {
            throw new Error(`${label} geçerli bir URL değil: ${url}`);
        }
        if (parsed.username || parsed.password) {
            throw new Error(`${label} içinde kimlik bilgisi olamaz.`);
        }
        const host = parsed.hostname.toLowerCase();
        if (BLOCKED_HOST_PATTERNS.some((re) => re.test(host)) || BLOCKED_IPS.has(host)) {
            throw new Error(`${label}: canlı/production host'una (${host}) karşı UI testi çalıştırılamaz.`);
        }
        if (!DEFAULT_ALLOWED.has(host) && !env.allowedHosts.includes(host)) {
            throw new Error(
                `${label}: hedef host izinli değil: ${host}. Yalnızca izole test stack'i kullanın ` +
                '(localhost/127.0.0.1 veya E2E_ALLOWED_HOSTS ile açıkça izin verin).');
        }
    }
    if (!env.adminPassword) {
        throw new Error('E2E_ADMIN_PASSWORD zorunludur (test stack ADMIN_PASSWORD değeri). Değeri loglamayın.');
    }
}

export function ensureDir(dir) {
    fs.mkdirSync(dir, { recursive: true });
    return dir;
}

/** Çalıştırma başına benzersiz, kısa kimlik (UI-E2E- önekli veri adları için). */
export const runId = (process.env.E2E_RUN_ID
    || `${Date.now().toString(36)}${Math.floor(Math.random() * 1296).toString(36)}`).toUpperCase();

let seq = 0;
/** UI-E2E-<run>-<n> biçiminde benzersiz ad üretir. */
export function uniqueName(label = '') {
    seq += 1;
    return `UI-E2E-${label ? `${label}-` : ''}${runId}-${seq}`;
}

/** 13 haneli, çalıştırmaya özgü sayısal barkod (EAN-13 biçimi; checksum zorunlu değil). */
export function uniqueBarcode() {
    seq += 1;
    const base = `${Date.now()}${seq}`.slice(-10);
    return `869${base.padStart(10, '0')}`;
}
