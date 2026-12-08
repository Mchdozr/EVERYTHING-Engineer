// Hızlı erişilebilirlik denetimi (axe yerine bağımlılıksız, temel kurallar):
//  - etiketsiz form kontrolleri (yalnızca placeholder ile "etiketlenenler" ayrıca listelenir)
//  - alt özniteliği olmayan görseller
//  - erişilebilir adı olmayan buton/bağlantı/combobox
//  - <html lang>, sayfa başlığı

export async function a11yAudit(page) {
    return page.evaluate(() => {
        const visible = (el) => {
            const r = el.getBoundingClientRect();
            if (r.width === 0 && r.height === 0) return false;
            const cs = getComputedStyle(el);
            return cs.visibility !== 'hidden' && cs.display !== 'none';
        };
        const describe = (el) => {
            const id = el.id ? `#${el.id}` : '';
            const cls = (typeof el.className === 'string' && el.className.trim())
                ? `.${el.className.trim().split(/\s+/).slice(0, 2).join('.')}` : '';
            const type = el.getAttribute('type') ? `[type=${el.getAttribute('type')}]` : '';
            const ph = el.getAttribute('placeholder') ? ` placeholder="${el.getAttribute('placeholder').slice(0, 40)}"` : '';
            return `${el.tagName.toLowerCase()}${id}${cls}${type}${ph}`;
        };
        // aria-hidden alt ağaçları hariç görünür metin
        const textOf = (el) => {
            let out = '';
            for (const n of el.childNodes) {
                if (n.nodeType === Node.TEXT_NODE) out += n.textContent;
                else if (n.nodeType === Node.ELEMENT_NODE) {
                    if (n.getAttribute('aria-hidden') === 'true') continue;
                    if (n.tagName === 'IMG') out += n.getAttribute('alt') || '';
                    else if (n.tagName === 'svg' || n.tagName === 'SVG') {
                        const t = n.querySelector('title');
                        out += t ? t.textContent : '';
                    } else out += textOf(n);
                }
            }
            return out.replace(/\s+/g, ' ').trim();
        };
        const labelledBy = (el) => (el.getAttribute('aria-labelledby') || '').split(/\s+/).filter(Boolean)
            .map((id) => document.getElementById(id)).filter(Boolean).map((n) => n.textContent.trim()).join(' ').trim();
        const nameOfControl = (el) => {
            const lb = labelledBy(el);
            if (lb) return { name: lb, via: 'aria-labelledby' };
            const al = (el.getAttribute('aria-label') || '').trim();
            if (al) return { name: al, via: 'aria-label' };
            if (el.id) {
                const lab = document.querySelector(`label[for="${CSS.escape(el.id)}"]`);
                if (lab && lab.textContent.trim()) return { name: lab.textContent.trim(), via: 'label[for]' };
            }
            const wrap = el.closest('label');
            if (wrap && textOf(wrap)) return { name: textOf(wrap), via: 'wrapping label' };
            const title = (el.getAttribute('title') || '').trim();
            if (title) return { name: title, via: 'title' };
            const ph = (el.getAttribute('placeholder') || '').trim();
            if (ph) return { name: ph, via: 'placeholder-only' };
            return { name: '', via: 'none' };
        };
        const nameOfButton = (el) => {
            const lb = labelledBy(el);
            if (lb) return lb;
            const al = (el.getAttribute('aria-label') || '').trim();
            if (al) return al;
            const t = textOf(el);
            if (t) return t;
            return (el.getAttribute('title') || '').trim();
        };

        const controls = [...document.querySelectorAll('input, select, textarea')]
            .filter((el) => !['hidden', 'submit', 'button', 'reset', 'image'].includes((el.getAttribute('type') || '').toLowerCase()))
            .filter(visible);
        const unlabeledControls = [];
        const placeholderOnly = [];
        for (const c of controls) {
            const n = nameOfControl(c);
            if (n.via === 'none') unlabeledControls.push(describe(c));
            else if (n.via === 'placeholder-only') placeholderOnly.push(describe(c));
        }
        const combos = [...document.querySelectorAll('[role="combobox"]')].filter(visible)
            .filter((el) => !['INPUT', 'SELECT'].includes(el.tagName));
        const unnamedComboboxes = combos.filter((c) => !labelledBy(c) && !(c.getAttribute('aria-label') || '').trim())
            .map((c) => `${describe(c)} (görünen metin: "${textOf(c).slice(0, 40)}")`);
        const imagesWithoutAlt = [...document.querySelectorAll('img')].filter((i) => !i.hasAttribute('alt'))
            .map((i) => `img src=${(i.getAttribute('src') || '').slice(0, 60)}`);
        const clickables = [...document.querySelectorAll('button, a[href], [role="button"]')].filter(visible);
        const unnamedButtons = clickables.filter((b) => !nameOfButton(b)).map((b) => describe(b));
        const titleOnlyButtons = clickables.filter((b) => !textOf(b) && !(b.getAttribute('aria-label') || '').trim()
            && !labelledBy(b) && (b.getAttribute('title') || '').trim()).map((b) => `${describe(b)} title="${b.getAttribute('title')}"`);
        return {
            lang: document.documentElement.getAttribute('lang'),
            title: document.title,
            counts: { controls: controls.length, clickables: clickables.length, comboboxes: combos.length, images: document.images.length },
            unlabeledControls,
            placeholderOnlyControls: placeholderOnly,
            unnamedComboboxes,
            imagesWithoutAlt,
            unnamedButtons,
            titleOnlyButtons,
        };
    });
}
