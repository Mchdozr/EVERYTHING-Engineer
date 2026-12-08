// docker stats örnekleme (yerel test stack'i için). Docker yoksa veya konteyner adı boşsa
// { error } döner; testleri düşürmez.

import { execFile, execFileSync } from 'node:child_process';

function toMiB(text) {
    const m = /([\d.]+)\s*([KMGT]i?B|B)/i.exec(text || '');
    if (!m) return null;
    const v = Number.parseFloat(m[1]);
    const unit = m[2].toUpperCase();
    const factor = { B: 1 / 1048576, KIB: 1 / 1024, KB: 1 / 1024, MIB: 1, MB: 1, GIB: 1024, GB: 1024, TIB: 1048576, TB: 1048576 }[unit] ?? null;
    return factor === null ? null : Math.round(v * factor * 10) / 10;
}

export function dockerStats(container) {
    if (!container) return { error: 'E2E_BLAZOR_CONTAINER boş — örnekleme kapalı' };
    try {
        const out = execFileSync('docker', ['stats', '--no-stream', '--format', '{{json .}}', container], {
            encoding: 'utf8', timeout: 30000, stdio: ['ignore', 'pipe', 'pipe'],
        });
        const j = JSON.parse(out.trim().split('\n')[0]);
        const [used, limit] = String(j.MemUsage || '').split('/').map((s) => s.trim());
        return {
            at: new Date().toISOString(),
            memUsage: j.MemUsage,
            memUsedMiB: toMiB(used),
            memLimitMiB: toMiB(limit),
            memPerc: j.MemPerc,
            cpuPerc: j.CPUPerc,
            pids: j.PIDs,
        };
    } catch (err) {
        return { error: String(err.message || err).split('\n')[0] };
    }
}


function parseStats(out) {
    const j = JSON.parse(out.trim().split('\n')[0]);
    const [used, limit] = String(j.MemUsage || '').split('/').map((s) => s.trim());
    return {
        at: new Date().toISOString(), memUsage: j.MemUsage, memUsedMiB: toMiB(used), memLimitMiB: toMiB(limit),
        memPerc: j.MemPerc, cpuPerc: j.CPUPerc, pids: j.PIDs,
    };
}

/** Olay döngüsünü bloklamayan docker stats. */
export function dockerStatsAsync(container) {
    return new Promise((resolve) => {
        if (!container) { resolve({ error: 'konteyner adı boş' }); return; }
        execFile('docker', ['stats', '--no-stream', '--format', '{{json .}}', container], { timeout: 30000 }, (err, stdout) => {
            if (err) resolve({ error: String(err.message).split('\n')[0] });
            else {
                try { resolve(parseStats(stdout)); } catch (e) { resolve({ error: e.message }); }
            }
        });
    });
}

/** Tur boyunca arka planda bellek/CPU örnekler; stop() örnekleri ve maksimumları döner. */
export function startStatsSampler(container, intervalMs = 2000) {
    const samples = [];
    let running = true;
    const loop = (async () => {
        while (running) {
            const s = await dockerStatsAsync(container);
            if (!s.error) samples.push(s);
            if (!running) break;
            await new Promise((r) => setTimeout(r, intervalMs));
        }
    })();
    return {
        async stop() {
            running = false;
            await loop;
            const mem = samples.map((s) => s.memUsedMiB).filter((v) => typeof v === 'number');
            const cpu = samples.map((s) => Number.parseFloat(s.cpuPerc)).filter((v) => Number.isFinite(v));
            return {
                count: samples.length,
                maxMemUsedMiB: mem.length ? Math.max(...mem) : null,
                maxCpuPerc: cpu.length ? Math.max(...cpu) : null,
                memLimitMiB: samples[0]?.memLimitMiB ?? null,
            };
        },
    };
}

/**
 * Blazor konteyner loglarından devre (circuit) yaşam döngüsü sayıları
 * (CircuitDiagnosticsHandler: "circuit opened" / "connection down" / "circuit closed").
 */
export function blazorCircuitLogCounts(container, sinceIso) {
    if (!container) return { error: 'konteyner adı boş' };
    try {
        const out = execFileSync('docker', ['logs', '--since', sinceIso, container], {
            encoding: 'utf8', timeout: 30000, maxBuffer: 64 * 1024 * 1024, stdio: ['ignore', 'pipe', 'pipe'],
        });
        // docker logs stdout+stderr: execFileSync yalnız stdout'u döner; uygulama logları stdout'a yazar.
        const count = (re) => (out.match(re) || []).length;
        return {
            opened: count(/Blazor circuit opened/g),
            connectionDown: count(/Blazor circuit connection down/g),
            closed: count(/Blazor circuit closed/g),
            unhandled: count(/Unhandled exception (in circuit|rendering component)/g),
            outOfMemory: count(/OutOfMemory/g),
        };
    } catch (err) {
        return { error: String(err.message || err).split('\n')[0] };
    }
}
