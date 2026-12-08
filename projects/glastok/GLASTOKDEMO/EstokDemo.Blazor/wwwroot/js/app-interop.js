// Blazor JS interop yardımcıları ve sayfa açılış işleri. CSP (GÜV-13): App.razor'daki satır içi
// script buraya taşındı; Content-Security-Policy satır içi script'e izin vermez.
window.getElementRect = function(el) {
    if (!el) return null;
    var r = el.getBoundingClientRect();
    return { top: r.top, left: r.left, width: r.width, height: r.height, bottom: r.bottom };
};

window.glasstockViewport = (function () {
    var listeners = [];
    function isMobile(px) {
        var width = Number(px) || 768;
        return window.matchMedia('(max-width: ' + (width - 0.02) + 'px)').matches;
    }
    return {
        isMobile: isMobile,
        isDocumentHidden: function () { return document.hidden === true; },
        subscribe: function (dotNetRef, px) {
            var width = Number(px) || 768;
            var mq = window.matchMedia('(max-width: ' + (width - 0.02) + 'px)');
            var handler = function () {
                dotNetRef.invokeMethodAsync('OnViewportChanged', mq.matches);
            };
            mq.addEventListener('change', handler);
            listeners.push({ ref: dotNetRef, mq: mq, handler: handler });
        },
        unsubscribe: function (dotNetRef) {
            listeners = listeners.filter(function (item) {
                if (item.ref === dotNetRef) {
                    item.mq.removeEventListener('change', item.handler);
                    return false;
                }
                return true;
            });
        }
    };
})();

/** Ürün seçici vb.: viewport içinde kal, altta yer yoksa yukarı aç */
window.positionSearchableDropdown = function (el, minWidthPx) {
    if (!el) return null;
    var r = el.getBoundingClientRect();
    var vw = window.innerWidth;
    var vh = window.innerHeight;
    var margin = 8;
    var gap = 6;
    var minW = Math.max(minWidthPx || 400, r.width);
    var w = minW;
    var left = Math.min(Math.max(margin, r.left), Math.max(margin, vw - w - margin));
    var below = vh - r.bottom - margin - gap;
    var above = r.top - margin - gap;
    var cap = Math.min(420, Math.floor(vh * 0.58));
    var openUp = above > below && above >= 128;
    var raw = openUp ? above : below;
    var maxH = Math.min(cap, raw);
    if (maxH < 72) { maxH = raw; }
    var top = null;
    var bottom = null;
    if (openUp) {
        bottom = vh - r.top + gap;
    } else {
        top = r.bottom + gap;
    }
    return {
        left: left,
        width: w,
        top: top,
        bottom: bottom,
        maxHeight: maxH,
        openUpward: openUp
    };
};

window.openPdfBase64 = function (filename, base64) {
    try {
        var binary = atob(base64);
        var len = binary.length;
        var bytes = new Uint8Array(len);
        for (var i = 0; i < len; i++) bytes[i] = binary.charCodeAt(i);
        var blob = new Blob([bytes], { type: 'application/pdf' });
        var blobUrl = URL.createObjectURL(blob);
        var ua = navigator.userAgent || '';
        var isIOS = /iPad|iPhone|iPod/.test(ua);

        if (isIOS) {
            window.location.href = blobUrl;
            setTimeout(function () { URL.revokeObjectURL(blobUrl); }, 120000);
            return;
        }

        var link = document.createElement('a');
        link.href = blobUrl;
        link.download = filename;
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);
        setTimeout(function () { URL.revokeObjectURL(blobUrl); }, 1000);
    } catch (e) {
        var fallback = document.createElement('a');
        fallback.download = filename;
        fallback.href = 'data:application/pdf;base64,' + base64;
        document.body.appendChild(fallback);
        fallback.click();
        document.body.removeChild(fallback);
    }
};

(function () {
    if (window.matchMedia && window.matchMedia('(max-width: 1023.98px)').matches) {
        localStorage.setItem('glasstock-sidebar-collapsed', '0');
        var sidebarEl = document.getElementById('sidebar');
        if (sidebarEl) sidebarEl.classList.remove('gs-sidebar--collapsed');
    }
    if ('serviceWorker' in navigator) {
        navigator.serviceWorker.getRegistrations().then(function (regs) {
            regs.forEach(function (reg) { reg.unregister(); });
        });
    }
})();

// Hata çubuğunu kapatma: satır içi onclick yerine olay delegasyonu (CSP).
document.addEventListener('click', function (event) {
    var button = event.target && event.target.closest ? event.target.closest('.gs-error-ui__dismiss') : null;
    if (button && button.parentElement) {
        button.parentElement.style.display = 'none';
    }
});
