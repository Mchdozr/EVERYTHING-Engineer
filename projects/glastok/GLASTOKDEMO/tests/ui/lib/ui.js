// Sayfa etkileşim yardımcıları (FormField etiketleri, tablolar, toast, onay diyaloğu, indirmeler).

import fs from 'node:fs';
import { artifactPath, slug } from './artifacts.js';

/** FormField bileşeni içindeki input/select/textarea (etiket metniyle). */
export function formField(page, labelText, inner = 'input, select, textarea') {
    return page.locator('.gs-form-field')
        .filter({ has: page.locator('label.gs-form-field__label', { hasText: labelText }) })
        .first()
        .locator(inner)
        .first();
}

/** FormField içindeki SearchableSelect tetikleyicisi (role=combobox). */
export function formCombobox(page, labelText) {
    return page.locator('.gs-form-field')
        .filter({ has: page.locator('label.gs-form-field__label', { hasText: labelText }) })
        .first()
        .locator('[role="combobox"]')
        .first();
}

/** Toast'ı bekler; { variant, text } döner (bulunamazsa null). */
export async function waitForToast(page, { variant, text, timeout = 15000 } = {}) {
    let sel = '.gs-toast';
    if (variant) sel += `.gs-toast--${variant}`;
    const loc = text ? page.locator(sel, { hasText: text }) : page.locator(sel);
    try {
        await loc.first().waitFor({ state: 'visible', timeout });
        const el = loc.first();
        const cls = (await el.getAttribute('class')) || '';
        return {
            variant: (/gs-toast--(\w+)/.exec(cls) || [])[1] || 'unknown',
            text: (await el.locator('.gs-toast__message').innerText().catch(() => el.innerText())).trim(),
        };
    } catch {
        return null;
    }
}

/** Son görünen toast'ı (herhangi bir variant) bekler. */
export async function nextToast(page, timeout = 15000) {
    return waitForToast(page, { timeout });
}

/** Açık ConfirmDialog'u onaylar; diyalog başlık/mesajını döner. */
export async function confirmDialog(page, { timeout = 10000 } = {}) {
    const dlg = page.locator('.gs-confirm-overlay[role="dialog"]').last();
    await dlg.waitFor({ state: 'visible', timeout });
    const info = {
        title: (await dlg.locator('.gs-confirm-dialog__title').innerText().catch(() => '')).trim(),
        message: (await dlg.locator('.gs-confirm-dialog__message').innerText().catch(() => '')).trim(),
        confirmText: (await dlg.locator('.gs-confirm-dialog__confirm').innerText().catch(() => '')).trim(),
    };
    await dlg.locator('.gs-confirm-dialog__confirm').click();
    await dlg.waitFor({ state: 'detached', timeout }).catch(() => {});
    return info;
}

/** Masaüstü tablo: başlık metnine göre sütun indeksi. */
export async function columnIndex(table, headerText) {
    const headers = await table.locator('thead th').allInnerTexts();
    return headers.findIndex((h) => h.trim().toLowerCase() === headerText.toLowerCase());
}

/** Tablo satırı (metin içeren). */
export function rowWithText(page, text) {
    return page.locator('table.gs-table tbody tr', { hasText: text }).first();
}

/**
 * Uygulama indirmeleri (glasstockDownloads.downloadAuthorizedStream) varsa File System Access
 * API'sini (showSaveFilePicker) kullanır. Headless Chromium'da bu diyalog açılamaz (AbortError →
 * uygulama "kullanıcı iptal etti" gibi sessizce çıkar). Firefox/Safari davranışını (blob indirme)
 * taklit etmek için API'yi sayfadan kaldırır.
 */
export async function disableFileSystemAccessApi(page) {
    return page.evaluate(() => {
        try { delete window.showSaveFilePicker; } catch { /* yoksay */ }
        try { delete Window.prototype.showSaveFilePicker; } catch { /* yoksay */ }
        return 'showSaveFilePicker' in window;
    });
}

/** download olayını bekler, dosyayı artifacts/downloads altına kaydeder. */
export async function captureDownload(page, trigger, name, { timeout = 30000 } = {}) {
    const [download] = await Promise.all([
        page.waitForEvent('download', { timeout }),
        trigger(),
    ]);
    const file = artifactPath('downloads', `${slug(name)}-${download.suggestedFilename()}`);
    await download.saveAs(file);
    const bytes = fs.readFileSync(file);
    return { file, suggestedFilename: download.suggestedFilename(), size: bytes.length, head: bytes.subarray(0, 8) };
}

/** Eleman varsa metnini döner, yoksa beklemeden null (innerText'in 15 sn beklemesini önler). */
export async function textIfPresent(locator) {
    if ((await locator.count()) === 0) return null;
    return (await locator.first().innerText({ timeout: 2000 }).catch(() => '')).trim();
}
