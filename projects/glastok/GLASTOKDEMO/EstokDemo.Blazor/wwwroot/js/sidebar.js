/**
 * GlaStok Sidebar Management
 * Mobile drawer + desktop collapse + tablet hamburger fix.
 *
 * Mobile drawer is treated as a modal:
 *   - Body scroll is locked while open (delegated to glasstockDialog.lockBody)
 *   - The .gs-main element is marked `inert` so background tabbing is blocked
 *   - Escape closes the drawer
 *   - Focus moves into the drawer on open, returns to the toggle on close
 *   - role="dialog" + aria-modal are set dynamically
 */
window.glasstockSidebar = {
    _isOpen: false,
    _mobileQuery: "(max-width: 1023.98px)",
    _previousFocus: null,
    _escapeHandler: null,
    _mqlListenerInstalled: false,

    _isMobileViewport: function () {
        return window.matchMedia(this._mobileQuery).matches;
    },

    _setDrawerAria: function (sidebar, open) {
        if (!sidebar) return;
        if (open && this._isMobileViewport()) {
            sidebar.setAttribute("role", "dialog");
            sidebar.setAttribute("aria-modal", "true");
            sidebar.setAttribute("aria-label", "Menu");
        } else {
            sidebar.removeAttribute("role");
            sidebar.removeAttribute("aria-modal");
        }
    },

    _setMainInert: function (inert) {
        // Mark every .gs-main sibling as inert while the drawer is open so
        // keyboard tabbing and AT focus do not leak through the backdrop.
        var mains = document.querySelectorAll(".gs-main");
        mains.forEach(function (m) {
            if (inert) {
                m.setAttribute("inert", "");
                m.setAttribute("aria-hidden", "true");
            } else {
                m.removeAttribute("inert");
                m.removeAttribute("aria-hidden");
            }
        });
    },

    _focusFirstInDrawer: function (sidebar) {
        if (!sidebar) return;
        // Defer to the next paint so Blazor has finished applying the open class.
        setTimeout(function () {
            var focusable = sidebar.querySelector(
                "a[href], button:not([disabled]), input:not([disabled]):not([type=hidden]), [tabindex]:not([tabindex='-1'])",
            );
            if (focusable && typeof focusable.focus === "function") {
                try {
                    focusable.focus();
                } catch (_) {
                    /* ignore */
                }
            }
        }, 32);
    },

    _ensureEscapeHandler: function () {
        if (this._escapeHandler) return;
        var self = this;
        this._escapeHandler = function (e) {
            if (
                (e.key === "Escape" || e.key === "Esc") &&
                self._isOpen &&
                self._isMobileViewport()
            ) {
                e.preventDefault();
                self.close();
            }
        };
        document.addEventListener("keydown", this._escapeHandler, true);
    },

    _ensureMqlListener: function () {
        if (this._mqlListenerInstalled) return;
        this._mqlListenerInstalled = true;
        var self = this;
        try {
            var mql = window.matchMedia(this._mobileQuery);
            var handler = function (ev) {
                // Crossing into desktop while drawer was open: clean up.
                if (!ev.matches && self._isOpen) {
                    self.close();
                }
                // Crossing into mobile/tablet: drop any leftover collapsed class.
                if (ev.matches) {
                    var sidebar = document.getElementById("sidebar");
                    if (sidebar) {
                        sidebar.classList.remove("gs-sidebar--collapsed");
                    }
                }
            };
            if (typeof mql.addEventListener === "function") {
                mql.addEventListener("change", handler);
            } else if (typeof mql.addListener === "function") {
                mql.addListener(handler);
            }
        } catch (_) {
            /* matchMedia listener not supported — non-fatal */
        }
    },

    toggle: function (isOpen) {
        var sidebar = document.getElementById("sidebar");
        var backdrop = document.getElementById("sidebar-backdrop");
        if (typeof isOpen === "boolean") {
            this._isOpen = isOpen;
        } else {
            this._isOpen = !this._isOpen;
        }
        if (sidebar && this._isMobileViewport()) {
            sidebar.classList.remove("gs-sidebar--collapsed");
        }
        if (sidebar) sidebar.classList.toggle("gs-sidebar--open", this._isOpen);
        if (backdrop)
            backdrop.classList.toggle(
                "gs-sidebar-backdrop--visible",
                this._isOpen,
            );

        // Open: lock + inert only on mobile. Close: always unlock + clear inert —
        // after resize to desktop, _isMobileViewport() is false but lock may still
        // be held from the mobile drawer session.
        if (this._isOpen) {
            if (this._isMobileViewport()) {
                this._previousFocus = document.activeElement;
                if (
                    window.glasstockDialog &&
                    typeof window.glasstockDialog.lockBody === "function"
                ) {
                    window.glasstockDialog.lockBody();
                }
                this._setDrawerAria(sidebar, true);
                this._setMainInert(true);
                this._ensureEscapeHandler();
                this._ensureMqlListener();
                this._focusFirstInDrawer(sidebar);
            }
        } else {
            if (
                window.glasstockDialog &&
                typeof window.glasstockDialog.unlockBody === "function"
            ) {
                window.glasstockDialog.unlockBody();
            }
            this._setDrawerAria(sidebar, false);
            this._setMainInert(false);
            if (
                this._previousFocus &&
                typeof this._previousFocus.focus === "function"
            ) {
                try {
                    this._previousFocus.focus();
                } catch (_) {
                    /* ignore */
                }
            }
            this._previousFocus = null;
        }
    },

    toggleMobile: function () {
        this.toggle();
    },

    close: function () {
        if (!this._isOpen) {
            // Still ensure DOM is clean even if state was out of sync.
            var s = document.getElementById("sidebar");
            var b = document.getElementById("sidebar-backdrop");
            if (s) s.classList.remove("gs-sidebar--open");
            if (b) b.classList.remove("gs-sidebar-backdrop--visible");
            if (
                window.glasstockDialog &&
                typeof window.glasstockDialog.unlockBody === "function"
            ) {
                window.glasstockDialog.unlockBody();
            }
            this._setMainInert(false);
            return;
        }
        this.toggle(false);
    },

    initMobileToggle: function () {
        var self = this;
        var btn = document.getElementById("menu-toggle");
        var backdrop = document.getElementById("sidebar-backdrop");
        this._ensureMqlListener();
        if (btn) {
            btn.addEventListener("click", function (e) {
                e.stopPropagation();
                self.toggleMobile();
            });
        }
        if (backdrop) {
            backdrop.addEventListener("click", function () {
                self.close();
            });
        }
    },

    toggleCollapse: function () {
        var sidebar = document.getElementById("sidebar");
        if (!sidebar) return false;
        if (this._isMobileViewport()) {
            sidebar.classList.remove("gs-sidebar--collapsed");
            localStorage.setItem("glasstock-sidebar-collapsed", "0");
            return false;
        }
        var collapsed = sidebar.classList.toggle("gs-sidebar--collapsed");
        localStorage.setItem(
            "glasstock-sidebar-collapsed",
            collapsed ? "1" : "0",
        );
        return collapsed;
    },

    initCollapse: function () {
        var sidebar = document.getElementById("sidebar");
        if (!sidebar) return false;
        if (this._isMobileViewport()) {
            sidebar.classList.remove("gs-sidebar--collapsed");
            return false;
        }
        var saved = localStorage.getItem("glasstock-sidebar-collapsed");
        if (saved === "1") {
            sidebar.classList.add("gs-sidebar--collapsed");
            return true;
        }
        return false;
    },

    isCollapsed: function () {
        var sidebar = document.getElementById("sidebar");
        return sidebar
            ? sidebar.classList.contains("gs-sidebar--collapsed")
            : false;
    },
};

/**
 * GlaStok Theme Management
 * Handles dark/light theme switching with localStorage persistence
 */
window.glasstockTheme = {
    /**
     * Initialize theme based on saved preference or system preference
     */
    init: function () {
        const saved = localStorage.getItem("glasstock-theme");
        let theme = "dark"; // default
        if (saved) {
            theme = saved;
        } else if (
            window.matchMedia &&
            window.matchMedia("(prefers-color-scheme: light)").matches
        ) {
            theme = "light";
        }
        document.documentElement.setAttribute("data-theme", theme);

        // Set initial meta theme-color for mobile browsers
        const metaThemeColor = document.querySelector(
            'meta[name="theme-color"]',
        );
        if (metaThemeColor) {
            metaThemeColor.setAttribute(
                "content",
                theme === "dark" ? "#1A1A1A" : "#F5F2EE",
            );
        }
    },

    /**
     * Set and persist theme
     * @param {string} theme - 'dark' or 'light'
     */
    setTheme: function (theme) {
        document.documentElement.setAttribute("data-theme", theme);
        localStorage.setItem("glasstock-theme", theme);

        // Update meta theme-color for mobile browsers
        const metaThemeColor = document.querySelector(
            'meta[name="theme-color"]',
        );
        if (metaThemeColor) {
            metaThemeColor.setAttribute(
                "content",
                theme === "dark" ? "#1A1A1A" : "#F5F2EE",
            );
        }
    },

    /**
     * Check if current theme is dark
     * @returns {boolean}
     */
    isDark: function () {
        const attr = document.documentElement.getAttribute("data-theme");
        if (attr === "dark") return true;
        if (attr === "light") return false;
        // No explicit theme set, check system preference
        return (
            window.matchMedia &&
            window.matchMedia("(prefers-color-scheme: dark)").matches
        );
    },
};

// Initialize theme on DOM ready
if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", function () {
        window.glasstockTheme.init();
    });
} else {
    window.glasstockTheme.init();
}

/**
 * GlaStok Language Management
 */
window.glasstockLang = {
    get: function () {
        return localStorage.getItem("glasstock-lang") || "tr";
    },
    set: function (lang) {
        localStorage.setItem("glasstock-lang", lang);
    },
};

/**
 * GlaStok Sortable - Drag & Drop for menu settings
 */
window.glasstockSortable = {
    _dotNetRef: null,
    _dragEl: null,
    _list: null,
    _handlers: {},

    init: function (dotNetRef) {
        this._dotNetRef = dotNetRef;
        this._list = document.querySelector(".settings-menu-list");
        if (!this._list) return;

        this._handlers.dragstart = this._onDragStart.bind(this);
        this._handlers.dragover = this._onDragOver.bind(this);
        this._handlers.dragend = this._onDragEnd.bind(this);
        this._handlers.drop = this._onDrop.bind(this);

        this._list.addEventListener("dragstart", this._handlers.dragstart);
        this._list.addEventListener("dragover", this._handlers.dragover);
        this._list.addEventListener("dragend", this._handlers.dragend);
        this._list.addEventListener("drop", this._handlers.drop);
    },

    _getItem: function (el) {
        return el ? el.closest(".settings-menu-item") : null;
    },

    _onDragStart: function (e) {
        var item = this._getItem(e.target);
        if (!item) return;
        this._dragEl = item;
        item.classList.add("settings-menu-item--dragging");
        e.dataTransfer.effectAllowed = "move";
        e.dataTransfer.setData("text/plain", "");
    },

    _onDragOver: function (e) {
        e.preventDefault();
        e.dataTransfer.dropEffect = "move";
        var target = this._getItem(e.target);
        if (!target || target === this._dragEl || !this._list) return;

        var items = Array.from(this._list.children);
        var dragIdx = items.indexOf(this._dragEl);
        var targetIdx = items.indexOf(target);
        if (dragIdx === -1 || targetIdx === -1) return;

        if (dragIdx < targetIdx) {
            this._list.insertBefore(this._dragEl, target.nextSibling);
        } else {
            this._list.insertBefore(this._dragEl, target);
        }
    },

    _onDrop: function (e) {
        e.preventDefault();
    },

    _onDragEnd: function (e) {
        if (this._dragEl) {
            this._dragEl.classList.remove("settings-menu-item--dragging");
        }
        this._dragEl = null;

        if (!this._list || !this._dotNetRef) return;
        var order = Array.from(this._list.children)
            .map(function (el) {
                return el.getAttribute("data-id");
            })
            .filter(Boolean);

        this._dotNetRef.invokeMethodAsync("OnJsReorder", order);
    },

    destroy: function () {
        if (this._list) {
            this._list.removeEventListener(
                "dragstart",
                this._handlers.dragstart,
            );
            this._list.removeEventListener("dragover", this._handlers.dragover);
            this._list.removeEventListener("dragend", this._handlers.dragend);
            this._list.removeEventListener("drop", this._handlers.drop);
        }
        this._dotNetRef = null;
        this._dragEl = null;
        this._list = null;
    },
};

/**
 * GlaStok Utility Functions
 * General utility functions for file operations, etc.
 */
window.glasstockUtils = {
    /**
     * Download content as a CSV file
     * @param {string} content - The CSV content
     * @param {string} filename - The filename for download
     */
    downloadCsv: function (content, filename) {
        var safeName = String(filename || "")
            .replace(/[\\/:*?"<>|\u0000-\u001F]/g, "_")
            .replace(/^\.+/, "_")
            .substring(0, 200);
        if (!safeName) safeName = "download.csv";

        // Add BOM for Excel UTF-8 compatibility
        var bom = "\uFEFF";
        var blob = new Blob([bom + content], {
            type: "text/csv;charset=utf-8;",
        });
        var link = document.createElement("a");
        var url = URL.createObjectURL(blob);

        link.setAttribute("href", url);
        link.setAttribute("download", safeName);
        link.style.visibility = "hidden";

        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);

        // Clean up the URL object
        setTimeout(function () {
            URL.revokeObjectURL(url);
        }, 100);
    },
};
