/**
 * GlaStok Keyboard Shortcuts
 *
 * Power-user keyboard shortcut system. Routes commands to the
 * <KeyboardShortcuts /> Blazor component (mounted once in MainLayout).
 *
 * Implemented shortcuts:
 *   Global
 *     Ctrl/Cmd+K        Open topbar search dropdown
 *     Esc               Close any open modal/dropdown/drawer (handled
 *                       by dialog-utils.js / sidebar.js — this module
 *                       does not interfere with their handlers).
 *   Navigation (g X sequence — must press 'g' then second key within 1.5s)
 *     g h               Home
 *     g c               Customers
 *     g p               Products
 *     g s               Sales orders
 *     g i               Invoices
 *     g w               Warehouses
 *   Per page
 *     n                 Trigger the [data-shortcut="new"] button (list pages)
 *     Ctrl+S            Submit the first <form> on the page (form pages)
 *
 * Guards:
 *   - All shortcuts are suppressed while the user is typing in an
 *     input/textarea/select/contenteditable element. Ctrl-combos that
 *     do not collide with browser defaults (e.g. Ctrl+K for search) are
 *     intentionally allowed even from inputs.
 *   - Mac compatibility: 'Cmd' (metaKey) is treated like 'Ctrl' on macOS.
 *   - 'g X' sequence resets after 1.5s or any non-matching key.
 */
window.glasstockShortcuts = (function () {
    "use strict";

    var _dotnetRef = null;
    var _pendingSequence = null;
    var _sequenceTimer = null;
    var _initialized = false;

    var ROUTES = {
        h: "/",
        c: "/customers",
        p: "/products",
        s: "/sales-orders",
        i: "/invoices",
        w: "/warehouses",
    };

    function isInputFocused() {
        var el = document.activeElement;
        if (!el) return false;
        var tag = el.tagName;
        if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT") {
            return true;
        }
        if (el.isContentEditable) return true;
        return false;
    }

    function clearPendingSequence() {
        _pendingSequence = null;
        if (_sequenceTimer) {
            clearTimeout(_sequenceTimer);
            _sequenceTimer = null;
        }
    }

    function safeInvoke(method, arg) {
        if (!_dotnetRef) return;
        try {
            if (typeof arg === "undefined") {
                _dotnetRef.invokeMethodAsync(method);
            } else {
                _dotnetRef.invokeMethodAsync(method, arg);
            }
        } catch (_) {
            /* circuit teardown — ignore */
        }
    }

    function handleKeyDown(e) {
        // Ignore key repeats — sequences would otherwise misfire.
        if (e.repeat) return;

        var isMac =
            (navigator.userAgentData &&
                navigator.userAgentData.platform === "macOS") ||
            (navigator.platform || "").indexOf("Mac") !== -1;
        var ctrlKey = isMac ? e.metaKey : e.ctrlKey;

        // ----- Ctrl/Cmd + K  → search ----------------------------------
        if (ctrlKey && (e.key === "k" || e.key === "K")) {
            e.preventDefault();
            clearPendingSequence();
            safeInvoke("OpenSearch");
            return;
        }

        // ----- Ctrl + S  → submit first form ---------------------------
        if (ctrlKey && (e.key === "s" || e.key === "S")) {
            var form = document.querySelector("form");
            if (form) {
                e.preventDefault();
                clearPendingSequence();
                if (typeof form.requestSubmit === "function") {
                    try {
                        form.requestSubmit();
                    } catch (_) {
                        form.submit();
                    }
                } else {
                    form.submit();
                }
            }
            return;
        }

        // From here on, no shortcuts when the user is typing or holding
        // a modifier (we already handled the Ctrl/Cmd cases above).
        if (isInputFocused()) {
            // Typing inside an input cancels any pending 'g' sequence.
            if (_pendingSequence) clearPendingSequence();
            return;
        }
        if (ctrlKey || e.altKey) return;

        // ----- 'g X' navigation sequence -------------------------------
        if (_pendingSequence === "g") {
            var route = ROUTES[e.key];
            if (route) {
                e.preventDefault();
                clearPendingSequence();
                safeInvoke("NavigateTo", route);
            } else {
                clearPendingSequence();
            }
            return;
        }
        if (e.key === "g" || e.key === "G") {
            // Single 'g' arms the sequence. Don't preventDefault — we
            // want subsequent input typing to still work if the user
            // bails out by focusing an input.
            _pendingSequence = "g";
            if (_sequenceTimer) clearTimeout(_sequenceTimer);
            _sequenceTimer = setTimeout(clearPendingSequence, 1500);
            return;
        }

        // ----- 'n' → new item (list page) ------------------------------
        if (e.key === "n" || e.key === "N") {
            var addBtn = document.querySelector('[data-shortcut="new"]');
            if (addBtn && !addBtn.disabled) {
                e.preventDefault();
                addBtn.click();
            }
            return;
        }
    }

    function init(ref) {
        _dotnetRef = ref;
        if (_initialized) return;
        _initialized = true;
        document.addEventListener("keydown", handleKeyDown, true);
    }

    function focusSearchInput() {
        // The topbar search dropdown lives outside the C# component tree
        // we own (it's on MainLayout). Once it becomes visible, focus the
        // first <input> inside it. We retry briefly because the dropdown
        // is rendered conditionally and may need a render pass.
        var attempts = 0;
        var maxAttempts = 10;
        var iv = setInterval(function () {
            attempts++;
            var input = document.querySelector(
                ".gs-search-dropdown--visible .gs-search-dropdown__input",
            );
            if (input && typeof input.focus === "function") {
                clearInterval(iv);
                try {
                    input.focus();
                    input.select && input.select();
                } catch (_) {
                    /* ignore */
                }
            } else if (attempts >= maxAttempts) {
                clearInterval(iv);
            }
        }, 30);
    }

    function dispose() {
        if (!_initialized) return;
        _initialized = false;
        _dotnetRef = null;
        clearPendingSequence();
        document.removeEventListener("keydown", handleKeyDown, true);
    }

    return {
        init: init,
        dispose: dispose,
        focusSearchInput: focusSearchInput,
    };
})();
