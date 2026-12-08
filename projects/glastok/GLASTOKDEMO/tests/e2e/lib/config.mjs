// E2E test yapılandırması.
// Bu testler veri oluşturur, eşzamanlı yük üretir ve rate limit'leri zorlar.
// YALNIZCA izole test ortamına (yerel Docker stack) karşı çalıştırın — canlı demo/production'a ASLA.

const DEFAULT_BASE_URL = 'http://localhost:5015';

export const config = Object.freeze({
    baseUrl: (process.env.E2E_BASE_URL || DEFAULT_BASE_URL).replace(/\/+$/, ''),
    uiBaseUrl: (process.env.E2E_UI_BASE_URL || 'http://localhost:5112').replace(/\/+$/, ''),
    adminUsername: process.env.E2E_ADMIN_USERNAME || 'admin',
    adminPassword: process.env.E2E_ADMIN_PASSWORD || '',
    // Test sırasında oluşturulan kullanıcılara verilen şifre (karmaşıklık kuralını sağlar).
    userPassword: process.env.E2E_USER_PASSWORD || 'E2e!Test-Pass42',
    resultsDir: process.env.E2E_RESULTS_DIR || '',
    allowedHosts: (process.env.E2E_ALLOWED_HOSTS || 'localhost,127.0.0.1')
        .split(',')
        .map((h) => h.trim().toLowerCase())
        .filter(Boolean),
    // API ASPNETCORE_ENVIRONMENT=Production ile çalışıyorsa 1 yapın; rate limit testleri buna göre beklenti kurar.
    productionLimits: process.env.E2E_PRODUCTION_LIMITS === '1',
    // Eşzamanlılık testlerinde paralel istek sayısı.
    concurrency: Number.parseInt(process.env.E2E_CONCURRENCY || '20', 10),
    // Login isteklerine rastgele X-Client-IP ekler (IP başına 20/5dk login limitine takılmamak için).
    // Yalnızca API bu başlığa güvendiği sürece etkilidir (bkz. güvenlik raporu, X-Client-IP sahteciliği).
    // Başlık güveni düzeltildikten sonra E2E_ROTATE_CLIENT_IP=0 ile çalıştırın.
    rotateClientIp: process.env.E2E_ROTATE_CLIENT_IP !== '0',
    // İsteğe bağlı: test stack'in JWT_SECRET_KEY değeri (süresi dolmuş / sahte token testleri için).
    jwtSecret: process.env.E2E_JWT_SECRET || '',
});

let checked = false;

/** Testlerin yanlışlıkla canlı ortama karşı koşmasını engeller. */
export function assertSafeTarget() {
    if (checked) return;
    for (const url of [config.baseUrl, config.uiBaseUrl]) {
        const host = new URL(url).hostname.toLowerCase();
        if (!config.allowedHosts.includes(host)) {
            throw new Error(
                `E2E hedefi izinli değil: ${host}. Yalnızca izole test ortamı kullanın ` +
                `(E2E_ALLOWED_HOSTS ile açıkça izin verin).`);
        }
        if (/glastok\.com$/i.test(host)) {
            throw new Error('Canlı glastok.com alan adlarına karşı E2E testi çalıştırılamaz.');
        }
    }
    if (!config.adminPassword) {
        throw new Error('E2E_ADMIN_PASSWORD zorunludur (test stack ADMIN_PASSWORD değeri).');
    }
    checked = true;
}
