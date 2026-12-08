// 1) Giriş akışı: anonim yönlendirme, hatalı şifre mesajı, boş form doğrulaması,
//    doğru giriş (returnUrl), çıkış ve çıkış sonrası oturum durumu.
//
// GÜVENLİK: Hatalı şifre denemeleri admin hesabıyla YAPILMAZ (API, kullanıcı adı başına
// 20 / IP+kullanıcı başına 5 başarısız denemede kilitler; paylaşılan stack'teki diğer
// testleri bozar). Bunun yerine bu dosyanın oluşturduğu tek kullanımlık kullanıcı kullanılır.

import { test, expect } from '../lib/fixtures.js';
import { env, runId } from '../lib/env.js';
import { adminToken, createUser } from '../lib/api.js';
import {
    loginViaUi, submitLoginForm, readSessionStorage, sessionCookie, waitForPageReady, mainHeading,
} from '../lib/blazor.js';
import { snap, mergeResult } from '../lib/artifacts.js';
import { errorBarState } from '../lib/monitor.js';

const RESULT = 'login';
let throwaway; // { username, password }

test.beforeAll(async () => {
    const token = await adminToken();
    throwaway = { username: `ui-e2e-login-${runId.toLowerCase()}`, password: env.userPassword };
    await createUser(token, { username: throwaway.username, role: 'Sales', password: throwaway.password });
});

test('anonim kullanıcı korumalı rotalardan returnUrl ile /login sayfasına yönlendirilir', async ({ page, monitor }) => {
    const routes = ['/', '/products', '/quick-sale', '/admin/users', '/settings/company', '/invoices/1'];
    const rows = [];
    for (const route of routes) {
        const t0 = Date.now();
        await page.goto(route, { waitUntil: 'domcontentloaded' });
        await page.waitForURL(/\/login/, { timeout: 15000 }).catch(() => {});
        const ready = await waitForPageReady(page);
        const url = new URL(page.url());
        rows.push({
            route,
            finalPath: url.pathname,
            returnUrl: url.searchParams.get('returnUrl'),
            ms: Date.now() - t0,
            state: ready.state,
        });
        expect.soft(url.pathname, `${route} -> /login yönlendirmesi`).toBe('/login');
        expect.soft(url.searchParams.get('returnUrl'), `${route} returnUrl korunmalı`).toBe(route);
        await expect.soft(page.locator('#login-username')).toBeVisible();
    }
    mergeResult(RESULT, 'anonymousRedirects', rows);
    mergeResult(RESULT, 'anonymousRedirectErrors', monitor.since());
});

test('login sayfasında hata yokken Blazor hata çubuğu ("Beklenmeyen bir hata oluştu") görünmez', async ({ page }) => {
    await page.goto('/login', { waitUntil: 'domcontentloaded' });
    await page.locator('#login-username').waitFor({ state: 'visible' });
    await page.waitForTimeout(1000);
    const bar = await errorBarState(page);
    const shots = {
        desktopFullPage: await snap(page, 'login-error-bar-desktop-fullpage', { fullPage: true }),
    };
    mergeResult(RESULT, 'loginErrorBar', { ...bar, shots });
    expect(bar.activated, 'Blazor gerçek bir hata bildirmemeli').toBe(false);
    expect(bar.rendered, `#blazor-error-ui hatasız durumda layout'ta görünür (top=${bar.top}px, position=${bar.position})`).toBe(false);
});

test('boş form gönderildiğinde doğrulama mesajları görünür', async ({ page }) => {
    await page.goto('/login', { waitUntil: 'domcontentloaded' });
    await page.locator('#login-username').waitFor({ state: 'visible' });
    await page.locator('button.login-shell__submit').click();
    const messages = page.locator('.validation-message, .login-shell__validation');
    await expect(messages.first()).toBeVisible({ timeout: 10000 });
    const texts = await messages.allInnerTexts();
    mergeResult(RESULT, 'emptySubmitValidation', texts);
    expect(texts.join(' | ')).toContain('Kullanıcı adı zorunludur');
    expect(texts.join(' | ')).toContain('Şifre zorunludur');
});

test('hatalı şifre: kullanıcıya hata mesajı gösterilir ve kullanıcı adı korunur', async ({ page, monitor }) => {
    await page.goto('/login', { waitUntil: 'domcontentloaded' });
    await submitLoginForm(page, throwaway.username, 'Yanlis!Sifre-123');
    // Butonun "Giriş yapılıyor..." durumuna girip çıkmasını izle, sonra mesajı bekle.
    const error = page.locator('.login-shell__error');
    const appeared = await error.waitFor({ state: 'visible', timeout: 10000 }).then(() => true).catch(() => false);
    const observed = {
        errorShown: appeared,
        errorText: appeared ? (await error.innerText()).trim() : null,
        usernameFieldAfter: await page.locator('#login-username').inputValue().catch(() => null),
        passwordFieldEmpty: (await page.locator('#login-password').inputValue().catch(() => '')) === '',
        url: page.url(),
        screenshot: await snap(page, 'login-wrong-password'),
        errors: monitor.since(),
    };
    mergeResult(RESULT, 'wrongPassword', observed);
    expect(observed.errorShown, 'Hatalı şifre sonrası .login-shell__error görünmeli').toBe(true);
    expect.soft(observed.errorText).toContain('Kullanıcı adı veya şifre hatalı');
    expect.soft(observed.usernameFieldAfter, 'Kullanıcı adı alanı temizlenmemeli').toBe(throwaway.username);
});

test('doğru giriş: /login → ana sayfa (dashboard); returnUrl korunur', async ({ page, monitor }) => {
    // a) Doğrudan /login
    const t0 = Date.now();
    await loginViaUi(page, env.adminUsername, env.adminPassword);
    const ready = await waitForPageReady(page);
    const direct = {
        finalPath: new URL(page.url()).pathname,
        heading: await mainHeading(page),
        msToDashboardReady: Date.now() - t0,
        readyState: ready.state,
        sessionKeys: Object.keys(await readSessionStorage(page)).sort(),
        cookie: await sessionCookie(page.context()),
        screenshot: await snap(page, 'login-dashboard'),
    };
    expect(direct.finalPath).toBe('/');
    expect(direct.readyState).toBe('ready');
    expect(direct.heading).toBe('Ana Sayfa');
    // GÜV-13: token tarayıcı depolamasında yok; oturum HttpOnly çerezde.
    expect(direct.sessionKeys).not.toContain('glasstock-auth-token');
    expect(direct.sessionKeys).not.toContain('glasstock-refresh-token');
    expect(direct.cookie?.httpOnly, 'oturum çerezi HttpOnly olmalı').toBe(true);
    expect(direct.cookie?.sameSite).toBe('Lax');

    // b) returnUrl: oturum yokken /products → login → /products
    await page.context().clearCookies();
    await page.goto('/products', { waitUntil: 'domcontentloaded' });
    await page.waitForURL(/\/login\?returnUrl=%2Fproducts/, { timeout: 15000 });
    await submitLoginForm(page, env.adminUsername, env.adminPassword);
    await page.waitForURL((u) => new URL(u).pathname === '/products', { timeout: 30000 });
    const ready2 = await waitForPageReady(page);
    const viaReturnUrl = { finalPath: new URL(page.url()).pathname, heading: await mainHeading(page), readyState: ready2.state };
    expect(viaReturnUrl.heading).toBe('Ürünler');

    mergeResult(RESULT, 'correctLogin', { direct, viaReturnUrl, errors: monitor.since() });
});

test('çıkış: oturum temizlenir, korumalı sayfa yeniden login ister; eski çerez işe yaramaz', async ({ page, browser, monitor }) => {
    await loginViaUi(page, throwaway.username, throwaway.password);
    await waitForPageReady(page);
    // GÜV-13: refresh token tarayıcıya hiç gelmez (sunucu tarafı oturumda); çıkışta API'de iptal
    // edildiği birim testlerinde (BffTokenServiceTests / BffEndpointTests) doğrulanır. Burada çalınmış
    // bir çerez kopyasının çıkıştan sonra işe yaramadığı denenir.
    const cookieBefore = await sessionCookie(page.context());
    expect(cookieBefore, 'giriş sonrası oturum çerezi olmalı').toBeTruthy();

    const logoutBtn = page.locator('.nav-logout-btn');
    await expect(logoutBtn).toBeVisible();
    await logoutBtn.click();
    await page.waitForURL(/\/login/, { timeout: 15000 });
    const after = await readSessionStorage(page);

    // Korumalı sayfaya tekrar git → login
    await page.goto('/products', { waitUntil: 'domcontentloaded' });
    await page.waitForURL(/\/login/, { timeout: 15000 }).catch(() => {});
    const protectedAfterLogout = new URL(page.url()).pathname;

    // Çıkıştan önce kopyalanan çerez başka bir tarayıcıda hâlâ oturum açar mı?
    const thief = await browser.newContext({ baseURL: new URL(page.url()).origin });
    await thief.addCookies([cookieBefore]);
    const thiefPage = await thief.newPage();
    await thiefPage.goto('/products', { waitUntil: 'domcontentloaded' });
    const replayedCookiePath = new URL(thiefPage.url()).pathname;
    await thief.close();

    const observed = {
        sessionKeysAfterLogout: Object.keys(after),
        cookieAfterLogout: !!(await sessionCookie(page.context())),
        protectedAfterLogout,
        replayedCookiePath,
        errors: monitor.since(),
    };
    mergeResult(RESULT, 'logout', observed);
    expect(observed.cookieAfterLogout, 'çıkışta oturum çerezi silinmeli').toBe(false);
    expect(observed.protectedAfterLogout).toBe('/login');
    expect(observed.replayedCookiePath, 'çıkış sonrası eski çerezle oturum açılamamalı').toBe('/login');
});
