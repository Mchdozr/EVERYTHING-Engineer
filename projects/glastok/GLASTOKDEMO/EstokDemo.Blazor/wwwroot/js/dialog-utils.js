/**
 * GlaStok Dialog Utilities
 * Body scroll lock, focus trap, focus restoration, Escape handling
 * Used by ConfirmDialog, ConfirmationModal and any future modal/drawer.
 */
(function () {
    "use strict";

    // Stack of currently-open dialogs so nested dialogs do not stomp each other's
    // body styles or focus state.
    var _stack = [];

    /** Nested locks: dialog opens + mobile sidebar both call lockBody. A single
     *  boolean gsPrevOverflow cannot stack — previously opening the drawer while
     *  overflow was already "hidden" overwrote the saved value with "hidden", so
     *  the last unlock() restored "hidden" and the page never scrolled again. */
    var _bodyScrollLockCount = 0;

    var FOCUSABLE_SELECTOR = [
        "a[href]",
        "area[href]",
        "button:not([disabled])",
        "input:not([disabled]):not([type=hidden])",
        "select:not([disabled])",
        "textarea:not([disabled])",
        "iframe",
        "[tabindex]:not([tabindex='-1'])",
        "[contenteditable=true]",
    ].join(",");

    function getFocusable(container) {
        if (!container) return [];
        var els = container.querySelectorAll(FOCUSABLE_SELECTOR);
        return Array.prototype.filter.call(els, function (el) {
            // Skip aria-hidden / inert / display:none elements.
            if (el.hasAttribute("disabled")) return false;
            if (el.getAttribute("aria-hidden") === "true") return false;
            if (el.offsetParent === null && el.getClientRects().length === 0) {
                return false;
            }
            return true;
        });
    }

    function lockScroll() {
        var body = document.body;
        if (_bodyScrollLockCount === 0) {
            body.dataset.gsPrevOverflow = body.style.overflow || "";
            body.dataset.gsPrevPaddingRight = body.style.paddingRight || "";
            body.style.overflow = "hidden";
            var sbw =
                window.innerWidth - document.documentElement.clientWidth;
            if (sbw > 0) {
                body.style.paddingRight = sbw + "px";
            }
        }
        _bodyScrollLockCount++;
    }

    function unlockScroll() {
        if (_bodyScrollLockCount <= 0) return;
        _bodyScrollLockCount--;
        if (_bodyScrollLockCount === 0) {
            var body = document.body;
            body.style.overflow = body.dataset.gsPrevOverflow || "";
            body.style.paddingRight = body.dataset.gsPrevPaddingRight || "";
            delete body.dataset.gsPrevOverflow;
            delete body.dataset.gsPrevPaddingRight;
        }
    }

    function onKeydown(e) {
        if (_stack.length === 0) return;
        var top = _stack[_stack.length - 1];

        if (e.key === "Escape" || e.key === "Esc") {
            if (top.dotNetRef && top.escapeMethod) {
                e.preventDefault();
                try {
                    top.dotNetRef.invokeMethodAsync(top.escapeMethod);
                } catch (_) {
                    /* circuit may have torn down; ignore */
                }
            }
            return;
        }

        if (e.key === "Tab" && top.element) {
            var focusables = getFocusable(top.element);
            if (focusables.length === 0) {
                e.preventDefault();
                top.element.focus();
                return;
            }
            var first = focusables[0];
            var last = focusables[focusables.length - 1];
            var active = document.activeElement;
            if (e.shiftKey) {
                if (active === first || !top.element.contains(active)) {
                    e.preventDefault();
                    last.focus();
                }
            } else {
                if (active === last) {
                    e.preventDefault();
                    first.focus();
                }
            }
        }
    }

    /**
     * Open a dialog: lock body scroll, save current focus, install focus trap
     * and Escape handler. Auto-focus the first focusable element (or the element
     * matching `autofocusSelector` if provided).
     *
     * @param {string} elementId      Id of the dialog root element.
     * @param {object} dotNetRef      DotNetObjectReference for callbacks.
     * @param {string} escapeMethod   .NET method to invoke on Escape (no args).
     * @param {string} autofocusSelector CSS selector for the element that should receive focus first.
     */
    window.glasstockDialog = window.glasstockDialog || {};

    window.glasstockDialog.open = function (
        elementId,
        dotNetRef,
        escapeMethod,
        autofocusSelector,
    ) {
        var el = document.getElementById(elementId);
        if (!el) return false;

        var entry = {
            id: elementId,
            element: el,
            dotNetRef: dotNetRef || null,
            escapeMethod: escapeMethod || null,
            previousFocus: document.activeElement,
        };
        _stack.push(entry);

        lockScroll();

        if (_stack.length === 1) {
            document.addEventListener("keydown", onKeydown, true);
        }

        // Wait a tick for the DOM/Blazor to paint, then move focus.
        setTimeout(function () {
            var target = null;
            if (autofocusSelector) {
                try {
                    target = el.querySelector(autofocusSelector);
                } catch (_) {
                    target = null;
                }
            }
            if (!target) {
                var focusables = getFocusable(el);
                target = focusables[0] || el;
            }
            if (target && typeof target.focus === "function") {
                try {
                    target.focus();
                } catch (_) {
                    /* ignore */
                }
            }
        }, 16);

        return true;
    };

    /**
     * Close a dialog: pop the stack entry, unlock scroll if topmost,
     * restore focus to the previously-focused element.
     *
     * @param {string} elementId Id of the dialog root element previously opened.
     */
    window.glasstockDialog.close = function (elementId) {
        var idx = -1;
        for (var i = _stack.length - 1; i >= 0; i--) {
            if (_stack[i].id === elementId) {
                idx = i;
                break;
            }
        }
        if (idx === -1) return false;
        var entry = _stack.splice(idx, 1)[0];

        if (_stack.length === 0) {
            document.removeEventListener("keydown", onKeydown, true);
        }
        unlockScroll();

        if (
            entry.previousFocus &&
            typeof entry.previousFocus.focus === "function"
        ) {
            try {
                entry.previousFocus.focus();
            } catch (_) {
                /* element gone — ignore */
            }
        }

        return true;
    };

    /**
     * Mobile-drawer scroll-lock + Escape handler + focus trap. Lighter than
     * the full dialog API because the drawer is part of the layout shell.
     *
     * Used by sidebar.js when the off-canvas drawer opens/closes.
     */
    window.glasstockDialog.lockBody = lockScroll;
    window.glasstockDialog.unlockBody = unlockScroll;

    /**
     * Hard reset after circuit glitches / missed close(). Clears dialog stack and
     * body overflow. Prefer normal close(); use only from layout safety nets.
     */
    window.glasstockDialog.resetBodyScrollLock = function () {
        _bodyScrollLockCount = 0;
        _stack.length = 0;
        try {
            document.removeEventListener("keydown", onKeydown, true);
        } catch (_) {
            /* ignore */
        }
        var body = document.body;
        body.style.overflow = "";
        body.style.paddingRight = "";
        delete body.dataset.gsPrevOverflow;
        delete body.dataset.gsPrevPaddingRight;
        var root = document.documentElement;
        root.style.overflow = "";
        root.style.paddingRight = "";
    };

    /**
     * One-shot cleanup after in-app navigation: sidebar modal chrome, dialog
     * refcount/body overflow, and any stuck `inert` on .gs-main (wheel/scroll
     * feels dead until F5 if this attribute survives a missed JS close).
     */
    window.glasstockShell = window.glasstockShell || {};
    window.glasstockShell.afterNavigation = function () {
        try {
            if (
                window.glasstockSidebar &&
                typeof window.glasstockSidebar.close === "function"
            ) {
                window.glasstockSidebar.close();
            }
        } catch (_) {
            /* ignore */
        }
        try {
            if (
                window.glasstockDialog &&
                typeof window.glasstockDialog.resetBodyScrollLock ===
                    "function"
            ) {
                window.glasstockDialog.resetBodyScrollLock();
            }
        } catch (_) {
            /* ignore */
        }
        try {
            document.querySelectorAll(".gs-main").forEach(function (m) {
                m.removeAttribute("inert");
                m.removeAttribute("aria-hidden");
            });
        } catch (_) {
            /* ignore */
        }
    };

    /**
     * True when mobile off-canvas menu is open (scroll lock + inert are intentional).
     */
    function isMobileDrawerOpen() {
        try {
            if (!window.matchMedia("(max-width: 1023.98px)").matches) {
                return false;
            }
            var s = document.getElementById("sidebar");
            return !!(s && s.classList.contains("gs-sidebar--open"));
        } catch (_) {
            return false;
        }
    }

    /**
     * If nothing that should lock scroll is visible, but body/html is locked or
     * .gs-main is still inert, run full shell cleanup. Catches long-session drift
     * without requiring a route change or F5.
     */
    window.glasstockShell.repairScrollIfStale = function () {
        try {
            if (document.querySelector(".gs-confirm-overlay")) return;
            if (document.querySelector(".gs-drawer-root--open")) return;
            if (isMobileDrawerOpen()) return;

            var b = document.body;
            var root = document.documentElement;
            var bodyLocked = b && b.style.overflow === "hidden";
            var htmlLocked = root && root.style.overflow === "hidden";
            var inertMain = document.querySelector(".gs-main[inert]");
            if (bodyLocked || htmlLocked || inertMain) {
                window.glasstockShell.afterNavigation();
            }
        } catch (_) {
            /* ignore */
        }
    };

    var _gsWheelRepairLast = 0;
    function onWheelMaybeRepairStaleScroll() {
        var n = Date.now();
        if (n - _gsWheelRepairLast < 280) return;
        _gsWheelRepairLast = n;
        requestAnimationFrame(function () {
            window.glasstockShell.repairScrollIfStale();
        });
    }

    (function installShellStaleGuards() {
        if (window.glasstockShell._staleGuardsInstalled) return;
        window.glasstockShell._staleGuardsInstalled = true;

        window.addEventListener("pageshow", function (ev) {
            if (!ev.persisted) return;
            try {
                window.glasstockShell.afterNavigation();
            } catch (_) {
                /* ignore */
            }
        });

        document.addEventListener(
            "wheel",
            onWheelMaybeRepairStaleScroll,
            { passive: true, capture: true },
        );

        document.addEventListener("visibilitychange", function () {
            if (document.hidden) return;
            setTimeout(function () {
                window.glasstockShell.repairScrollIfStale();
            }, 80);
        });
    })();
})();
