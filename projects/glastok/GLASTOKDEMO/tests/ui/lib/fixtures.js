// Ortak Playwright fixture'ları: her context'e DOM izleyici init script'i, her sayfaya monitor.

import { test as base, expect } from '@playwright/test';
import { MONITOR_INIT_SCRIPT, attachPageMonitor } from './monitor.js';
import { injectSession } from './blazor.js';

export const test = base.extend({
    context: async ({ context }, use) => {
        await context.addInitScript(MONITOR_INIT_SCRIPT, { trackDenied: true });
        await use(context);
    },
    monitor: async ({ page }, use) => {
        await use(attachPageMonitor(page));
    },
    /** Admin oturum çereziyle açılan sayfa (süreç başına tek arayüz girişi; GÜV-13). */
    adminPage: async ({ context, page }, use) => {
        await injectSession(context);
        await use(page);
    },
});

export { expect };
