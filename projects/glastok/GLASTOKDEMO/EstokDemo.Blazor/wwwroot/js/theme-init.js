// İlk boyamadan önce tema (FOUC olmasın). CSP (GÜV-13): satır içi script yerine dosya.
(function () {
    var t = localStorage.getItem('glasstock-theme');
    if (!t) t = window.matchMedia && window.matchMedia('(prefers-color-scheme:light)').matches ? 'light' : 'dark';
    document.documentElement.setAttribute('data-theme', t);
    var m = document.querySelector('meta[name="theme-color"]');
    if (m) m.setAttribute('content', t === 'dark' ? '#1A1A1A' : '#F5F2EE');
})();
