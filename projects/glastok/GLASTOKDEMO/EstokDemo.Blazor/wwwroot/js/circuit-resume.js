(function () {
    if (!window.__glastokCircuit) {
        window.__glastokCircuit = { down: false };
        var NativeWebSocket = window.WebSocket;
        window.WebSocket = new Proxy(NativeWebSocket, {
            construct: function (target, args) {
                var ws = Reflect.construct(target, args);
                try {
                    var address = String(args[0] || "");
                    if (address.indexOf("_blazor") !== -1) {
                        ws.addEventListener("close", function () { window.__glastokCircuit.down = true; });
                        ws.addEventListener("open", function () { window.__glastokCircuit.down = false; });
                    }
                } catch (e) { /* ignore */ }
                return ws;
            }
        });
    }

    var hiddenAt = 0;
    var RELOAD_KEY = "glastok-circuit-reload-at";
    var EXTEND_KEY = "glastok-offer-extend";
    var HIDDEN_BEFORE_RECOVER_MS = 15000;
    var EXTEND_AFTER_MS = 60000;
    var sessionHelper = null;

    window.glastokSession = {
        watch: function (helper) { sessionHelper = helper; },
        consumeOffer: function () {
            try {
                var flagged = sessionStorage.getItem(EXTEND_KEY) === "1";
                sessionStorage.removeItem(EXTEND_KEY);
                return flagged;
            } catch (e) {
                return false;
            }
        }
    };

    function markExtendOffer() {
        try { sessionStorage.setItem(EXTEND_KEY, "1"); } catch (e) { /* private mode */ }
        if (!sessionHelper) return;
        sessionHelper.invokeMethodAsync("OnReturnedFromBackground").then(function () {
            try { sessionStorage.removeItem(EXTEND_KEY); } catch (e) { /* private mode */ }
        }).catch(function () { /* devre koptuysa bayrak yenilemede okunur */ });
    }

    function modalState() {
        var modal = document.getElementById("components-reconnect-modal");
        if (!modal) return "";
        if (modal.classList.contains("components-reconnect-rejected")) return "rejected";
        if (modal.classList.contains("components-reconnect-failed")) return "failed";
        if (modal.classList.contains("components-reconnect-show")) return "show";
        return "";
    }

    function dashboardStuck() {
        return !!document.querySelector(".home[aria-busy='true']");
    }

    function reloadOnce() {
        var now = Date.now();
        var prev = 0;
        try {
            prev = Number(sessionStorage.getItem(RELOAD_KEY) || 0);
        } catch (e) {
            prev = 0;
        }
        if (now - prev < 15000) return false;
        try {
            sessionStorage.setItem(RELOAD_KEY, String(now));
        } catch (e) { /* private mode */ }
        window.location.reload();
        return true;
    }

    function recoverIfNeeded() {
        var state = modalState();
        var circuit = window.__glastokCircuit;
        var down = !!(circuit && circuit.down)
            || state === "show"
            || state === "failed"
            || state === "rejected";
        if (down || dashboardStuck()) reloadOnce();
    }

    document.addEventListener("visibilitychange", function () {
        if (document.hidden) {
            hiddenAt = Date.now();
            return;
        }
        var hiddenFor = hiddenAt ? Date.now() - hiddenAt : 0;
        hiddenAt = 0;
        if (hiddenFor >= EXTEND_AFTER_MS) markExtendOffer();
        if (hiddenFor < HIDDEN_BEFORE_RECOVER_MS) return;
        setTimeout(recoverIfNeeded, 1200);
    });

    window.addEventListener("pageshow", function (ev) {
        if (ev.persisted) reloadOnce();
    });

    var modal = document.getElementById("components-reconnect-modal");
    if (modal && window.MutationObserver) {
        new MutationObserver(function () {
            var state = modalState();
            if (state === "failed" || state === "rejected") reloadOnce();
        }).observe(modal, { attributes: true, attributeFilter: ["class"] });
    }
})();
