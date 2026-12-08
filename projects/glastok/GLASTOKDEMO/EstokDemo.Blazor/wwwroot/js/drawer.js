// ESM module for the Drawer component.
// Lazy-loaded by Drawer.razor on first open via JS interop.
//
// Body scroll lock uses window.glasstockDialog.lockBody / unlockBody so the
// same refcount stack as ConfirmDialog + mobile sidebar — avoids stuck
// overflow when drawer + sidebar/dialog interact or when dispose misses a handle.

const FOCUSABLE_SELECTORS = [
    "a[href]",
    "area[href]",
    "button:not([disabled])",
    'input:not([disabled]):not([type="hidden"])',
    "select:not([disabled])",
    "textarea:not([disabled])",
    "iframe",
    "object",
    "embed",
    '[tabindex]:not([tabindex="-1"])',
    '[contenteditable="true"]',
].join(",");

function lockBody() {
    if (
        typeof window !== "undefined" &&
        window.glasstockDialog &&
        typeof window.glasstockDialog.lockBody === "function"
    ) {
        window.glasstockDialog.lockBody();
    }
}

function unlockBody() {
    if (
        typeof window !== "undefined" &&
        window.glasstockDialog &&
        typeof window.glasstockDialog.unlockBody === "function"
    ) {
        window.glasstockDialog.unlockBody();
    }
}

function focusableInside(panel) {
    return Array.from(panel.querySelectorAll(FOCUSABLE_SELECTORS)).filter(
        (el) =>
            !el.hasAttribute("disabled") &&
            el.getAttribute("aria-hidden") !== "true" &&
            (el.offsetWidth > 0 ||
                el.offsetHeight > 0 ||
                el === document.activeElement),
    );
}

export function open(panel) {
    if (!panel || typeof panel.querySelectorAll !== "function") {
        return { close: () => {} };
    }

    const opener =
        document.activeElement instanceof HTMLElement
            ? document.activeElement
            : null;

    lockBody();

    try {
        // Move focus to the first focusable inside the panel (or the panel itself).
        const initialFocusables = focusableInside(panel);
        const initial = initialFocusables[0] ?? panel;
        try {
            initial.focus({ preventScroll: false });
        } catch {
            /* ignore */
        }

        function handleKeyDown(e) {
            if (e.key !== "Tab") return;
            const focusables = focusableInside(panel);
            if (focusables.length === 0) {
                e.preventDefault();
                try {
                    panel.focus();
                } catch {
                    /* ignore */
                }
                return;
            }
            const first = focusables[0];
            const last = focusables[focusables.length - 1];
            const active = document.activeElement;
            if (e.shiftKey) {
                if (active === first || !panel.contains(active)) {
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

        document.addEventListener("keydown", handleKeyDown, true);

        let closed = false;
        return {
            close() {
                if (closed) return;
                closed = true;
                document.removeEventListener("keydown", handleKeyDown, true);
                unlockBody();
                if (opener && document.body.contains(opener)) {
                    try {
                        opener.focus({ preventScroll: false });
                    } catch {
                        /* ignore */
                    }
                }
            },
        };
    } catch {
        unlockBody();
        return { close: () => {} };
    }
}
