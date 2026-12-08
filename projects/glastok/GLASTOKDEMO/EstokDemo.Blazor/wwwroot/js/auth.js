/**
 * GlaStok oturum yardımcıları (GÜV-13, BFF).
 * Token'lar tarayıcıda TUTULMAZ: Blazor sunucusundaki oturumda durur. Tarayıcı yalnızca şifreli,
 * HttpOnly bir oturum çerezi taşır (JS okuyamaz). Bu dosya yalnızca çerezi alma/silme isteklerini
 * yapar; XSS olsa bile çalınacak token yoktur.
 */
(function () {
    // Önceki sürümün sessionStorage'a yazdığı token'lar (güncellemeden önce açık kalan sekmeler).
    try {
        ["glasstock-auth-token", "glasstock-refresh-token", "glasstock-user"].forEach(function (key) {
            sessionStorage.removeItem(key);
        });
    } catch (e) {
        /* depolama kapalı olabilir */
    }
})();

window.glasstockAuth = {
    _bffHeaders: { "X-Glastok-Bff": "1" },

    _safeLoginRedirect: function (url) {
        var target = url;
        if (!target || typeof target !== "string" || !target.startsWith("/") || target.startsWith("//")) {
            target = "/";
        }
        return target;
    },

    navigateAfterLogin: function (url) {
        window.location.replace(this._safeLoginRedirect(url));
    },

    /**
     * Girişten sonra devrenin verdiği tek kullanımlık bileti oturum çereziyle değiştirir ve tam sayfa
     * yönlendirir. Çerez alınamazsa false döner (giriş sayfası hata gösterir).
     */
    completeLogin: async function (ticket, redirectUrl) {
        try {
            var response = await fetch("/bff/complete-login", {
                method: "POST",
                credentials: "same-origin",
                headers: Object.assign({ "Content-Type": "application/json" }, this._bffHeaders),
                body: JSON.stringify({ ticket: ticket })
            });
            if (!response.ok) return false;
        } catch (e) {
            return false;
        }
        window.location.replace(this._safeLoginRedirect(redirectUrl));
        return true;
    },

    /**
     * Oturum çerezini siler (sunucu tarafı oturum ve refresh token devre çıkışında zaten kapatılır).
     */
    logout: async function () {
        try {
            await fetch("/bff/logout", {
                method: "POST",
                credentials: "same-origin",
                headers: this._bffHeaders
            });
        } catch (e) {
            /* oturum sunucuda yok; çerez sonraki istekte reddedilip silinir */
        }
    }
};

window.glasstockDownloads = {
    // GÜV-13: kimlik oturum çerezinden (sunucu, API'ye oturumun access token'ı ile gider).
    downloadAuthorizedStream: async function (url, filename, mimeType) {
        mimeType = mimeType || "text/csv";
        var ext = ".";
        var dot = String(filename || "").lastIndexOf(".");
        ext = dot >= 0 ? String(filename).substring(dot) : (mimeType.indexOf("pdf") >= 0 ? ".pdf" : ".csv");
        var accept = {};
        accept[mimeType] = [ext];

        var fileHandle = null;
        if ("showSaveFilePicker" in window) {
            try {
                fileHandle = await window.showSaveFilePicker({
                    suggestedName: filename,
                    types: [{ description: mimeType.indexOf("pdf") >= 0 ? "PDF" : "CSV", accept: accept }]
                });
            } catch (error) {
                if (error && error.name === "AbortError") return;
                fileHandle = null;
            }
        }

        var abortController = new AbortController();
        var writable = null;
        var reader = null;
        try {
            if (fileHandle) {
                try {
                    writable = await fileHandle.createWritable();
                } catch (error) {
                    if (error && error.name === "AbortError") return;
                    fileHandle = null;
                    writable = null;
                }
            }

            var response = await fetch(url, {
                credentials: "same-origin",
                signal: abortController.signal
            });
            if (!response.ok || !response.body) {
                throw new Error("Dosya indirilemedi (HTTP " + response.status + ").");
            }

            if (writable) {
                await response.body.pipeTo(writable, { signal: abortController.signal });
                writable = null;
                return;
            }

            var maxFallbackBytes = 25 * 1024 * 1024;
            var contentLength = Number(response.headers.get("content-length") || "0");
            if (contentLength > maxFallbackBytes) {
                throw new Error("Tarayıcı streaming kaydı desteklemiyor; 25 MB üzeri indirme engellendi.");
            }

            reader = response.body.getReader();
            var chunks = [];
            var total = 0;
            while (true) {
                var part = await reader.read();
                if (part.done) break;
                total += part.value.byteLength;
                if (total > maxFallbackBytes) {
                    throw new Error("Tarayıcı streaming kaydı desteklemiyor; 25 MB sınırı aşıldı.");
                }
                chunks.push(part.value);
            }

            var blobUrl = URL.createObjectURL(new Blob(chunks, { type: mimeType }));
            var link = document.createElement("a");
            link.href = blobUrl;
            link.download = filename;
            document.body.appendChild(link);
            link.click();
            document.body.removeChild(link);
            setTimeout(function () { URL.revokeObjectURL(blobUrl); }, 1000);
        } catch (error) {
            abortController.abort();
            if (reader) {
                try { await reader.cancel(error); } catch (_) { /* already closed */ }
            }
            if (writable) {
                try { await writable.abort(error); } catch (_) { /* already closed */ }
            }
            throw error;
        }
    }
};

window.downloadFile = function (filename, base64) {
    var safeName = String(filename || "")
        .replace(/[\\/:*?"<>|\u0000-\u001F]/g, "_")
        .replace(/^\.+/, "_")
        .substring(0, 200);
    if (!safeName) safeName = "download.pdf";

    try {
        var binary = atob(base64);
        var len = binary.length;
        var bytes = new Uint8Array(len);
        for (var i = 0; i < len; i++) {
            bytes[i] = binary.charCodeAt(i);
        }

        var blob = new Blob([bytes], { type: "application/pdf" });
        var url = URL.createObjectURL(blob);
        var link = document.createElement("a");
        var ua = navigator.userAgent || "";
        var isIOS = /iPad|iPhone|iPod/.test(ua);

        if (isIOS) {
            window.location.href = url;
            setTimeout(function () {
                URL.revokeObjectURL(url);
            }, 120000);
            return;
        }

        link.href = url;
        link.download = safeName;
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);
        setTimeout(function () {
            URL.revokeObjectURL(url);
        }, 1000);
    } catch (e) {
        var fallback = document.createElement("a");
        fallback.download = safeName;
        fallback.href = "data:application/pdf;base64," + base64;
        document.body.appendChild(fallback);
        fallback.click();
        document.body.removeChild(fallback);
    }
};
