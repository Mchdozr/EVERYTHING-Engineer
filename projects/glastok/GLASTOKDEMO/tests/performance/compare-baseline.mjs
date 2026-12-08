import { readFileSync } from 'node:fs';

const [baselinePath, suiteName, resultPath] = process.argv.slice(2);
if (!baselinePath || !suiteName || !resultPath) {
    console.error('Kullanım: node compare-baseline.mjs <baseline.json> <suite> <k6-summary.json>');
    process.exit(2);
}

const baseline = JSON.parse(readFileSync(baselinePath, 'utf8'));
const result = JSON.parse(readFileSync(resultPath, 'utf8'));
const suite = baseline.suites?.[suiteName];
if (!suite) {
    console.error(`Baseline suite bulunamadı: ${suiteName}`);
    process.exit(2);
}

const allowance = 1 + (baseline.allowedRegressionPercent ?? 0) / 100;
const failures = [];

for (const [path, expected] of Object.entries(suite)) {
    const separator = path.indexOf('.');
    const metricName = path.slice(0, separator);
    const valueName = path.slice(separator + 1);
    const actual = result.metrics?.[metricName]?.values?.[valueName];
    if (typeof actual !== 'number') {
        failures.push(`${path}: sonuç metriği yok`);
        continue;
    }

    const limit = expected === 0 ? 0 : expected * allowance;
    if (actual > limit) {
        failures.push(`${path}: ${actual.toFixed(3)} > ${limit.toFixed(3)}`);
    }
}

if (failures.length > 0) {
    console.error(`Performans regresyon kapısı başarısız (${suiteName}):`);
    failures.forEach((failure) => console.error(`- ${failure}`));
    process.exit(1);
}

console.log(`Performans regresyon kapısı geçti: ${suiteName}`);
