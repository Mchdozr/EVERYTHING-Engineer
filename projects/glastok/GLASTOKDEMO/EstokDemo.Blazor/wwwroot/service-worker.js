// Service Worker for GlaStok PWA
//
// CHOICE: option (a) from the Phase 1 plan — register the SW so the app
// can be installable, but DO NOT precache anything.
//
// Why no precache:
//   - This is a Blazor Server app. There is no static `/index.html` to cache;
//     the previous list at `urlsToCache` referenced a path that 404s and the
//     SW install therefore failed every time, breaking PWA installability.
//   - Blazor Server pages are server-rendered and require an active SignalR
//     connection — caching the document HTML would serve a stale shell that
//     cannot reconnect, leaving users stuck on a blank screen.
//
// What this SW does:
//   - Registers cleanly (no install errors).
//   - Activates immediately and claims existing clients.
//   - Passes every fetch straight through to the network — no offline shim.
//
// If a real offline strategy is needed later, switch to a runtime cache for
// `/_framework/blazor.web.js`, `/css/glasstock-design-system.css`, `/app.css`,
// favicons, and the manifest, with `NetworkFirst` for documents.

const CACHE_NAME = "glastok-v" + Date.now();

self.addEventListener("install", () => {
    self.skipWaiting();
});

self.addEventListener("activate", (event) => {
    event.waitUntil(
        Promise.all([
            // Wipe any caches a previous SW version created.
            caches
                .keys()
                .then((names) =>
                    Promise.all(names.map((name) => caches.delete(name))),
                ),
            self.clients.claim(),
        ]),
    );
});

// No fetch handler — letting the browser handle requests directly is the
// safest no-op behaviour. Adding an empty handler would still incur a SW
// round-trip for every request, so we deliberately omit it.
