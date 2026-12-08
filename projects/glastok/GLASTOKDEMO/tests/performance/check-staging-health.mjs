import { fileURLToPath } from 'node:url';

export async function checkStagingHealth(baseUrl, fetchImplementation = fetch) {
    const response = await fetchImplementation(
        `${baseUrl.replace(/\/+$/, '')}/health`,
        { redirect: 'manual' });
    if (response.status < 200 || response.status >= 300) {
        throw new Error(`Staging health check failed (HTTP ${response.status}).`);
    }
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
    try {
        await checkStagingHealth(process.env.BASE_URL);
    } catch (error) {
        console.error(`::error::${error.message}`);
        process.exitCode = 1;
    }
}
