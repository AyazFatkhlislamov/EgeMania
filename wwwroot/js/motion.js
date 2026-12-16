(function () {
    const root = document.documentElement;
    const get = (k, d) => { try { const v = localStorage.getItem(k); return v === null ? d : v; } catch (e) { return d; } };
    const set = (k, v) => { try { localStorage.setItem(k, v); } catch (e) { } };
    const reduce = window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches;

    // ---------- Снег ----------
    const cv = document.getElementById('snow');
    const ctx = cv && cv.getContext ? cv.getContext('2d') : null;
    let flakes = [], raf = 0, W = 0, H = 0;

    const snowOn = () => get('egemania-snow', '1') === '1' && get('egemania-motion', '1') !== '0' && !reduce;

    function newFlake(anywhere) {
        return {
            x: Math.random() * W,
            y: anywhere ? Math.random() * H : -10,
            r: 1 + Math.random() * 2.6,
            vy: .35 + Math.random() * .9,
            vx: (Math.random() - .5) * .3,
            ph: Math.random() * Math.PI * 2
        };
    }
    function resize() {
        if (!cv) return;
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        W = window.innerWidth; H = window.innerHeight;
        cv.width = W * dpr; cv.height = H * dpr;
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        const n = Math.min(110, Math.round(W / 14));
        while (flakes.length < n) flakes.push(newFlake(true));
        flakes.length = n;
    }
    function frame() {
        ctx.clearRect(0, 0, W, H);
        const light = root.getAttribute('data-theme') === 'light';
        ctx.fillStyle = light ? 'rgba(110,145,200,.6)' : 'rgba(255,255,255,.85)';
        for (const f of flakes) {
            f.ph += .01;
            f.y += f.vy;
            f.x += f.vx + Math.sin(f.ph) * .35;
            if (f.y > H + 10 || f.x < -10 || f.x > W + 10) Object.assign(f, newFlake(false));
            ctx.beginPath();
            ctx.arc(f.x, f.y, f.r, 0, Math.PI * 2);
            ctx.fill();
        }
        raf = requestAnimationFrame(frame);
    }
    function applySnow() {
        if (!cv || !ctx) return;
        const on = snowOn();
        root.setAttribute('data-snow', on ? 'on' : 'off');
        cancelAnimationFrame(raf); raf = 0;
        if (on && !document.hidden) { resize(); raf = requestAnimationFrame(frame); }
        else ctx.clearRect(0, 0, W, H);
    }
    window.addEventListener('resize', () => { if (raf) resize(); });
    document.addEventListener('visibilitychange', applySnow);

    // ---------- Переключатели в настройках ----------
    document.querySelectorAll('[data-snow-toggle]').forEach(t => {
        t.checked = get('egemania-snow', '1') === '1';
        t.addEventListener('change', () => { set('egemania-snow', t.checked ? '1' : '0'); applySnow(); });
    });
    document.querySelectorAll('[data-motion-toggle]').forEach(t => {
        t.checked = get('egemania-motion', '1') !== '0';
        t.addEventListener('change', () => {
            set('egemania-motion', t.checked ? '1' : '0');
            if (t.checked) root.removeAttribute('data-motion'); else root.setAttribute('data-motion', 'off');
            applySnow();
        });
    });
    applySnow();

    // ---------- Плавный уход со страницы ----------
    document.addEventListener('click', e => {
        if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
        if (root.getAttribute('data-motion') === 'off') return;
        const a = e.target.closest && e.target.closest('a[href]');
        if (!a || a.target === '_blank' || a.hasAttribute('download') || a.hasAttribute('data-open')) return;
        const u = new URL(a.href, location.href);
        if (u.origin !== location.origin) return;
        if (u.pathname === location.pathname && u.search === location.search) return; // якоря и «та же страница»
        e.preventDefault();
        document.body.classList.add('leaving');
        setTimeout(() => { location.href = a.href; }, 200);
    });
    window.addEventListener('pageshow', e => { if (e.persisted) document.body.classList.remove('leaving'); });

    // ---------- Анимация попаданий в бою ----------
    const prevFetch = window.fetch.bind(window);
    window.fetch = async function (...args) {
        const r = await prevFetch(...args);
        try {
            const url = String(args[0] && args[0].url ? args[0].url : args[0]);
            if (url.indexOf('/Battle/Answer') !== -1) {
                r.clone().json().then(d => {
                    const el = d.correct ? document.querySelector('.b-boss') : document.querySelector('.b-head');
                    if (!el) return;
                    const cls = d.correct ? 'hit' : 'hurt';
                    el.classList.remove(cls); void el.offsetWidth; el.classList.add(cls);
                }).catch(() => { });
            }
        } catch (e) { }
        return r;
    };

    // ---------- Линия пути: перерисовка после анимации появления узлов ----------
    const redraw = () => { try { if (typeof drawTrail === 'function') drawTrail(); } catch (e) { } };
    window.addEventListener('load', () => setTimeout(redraw, 900));
    document.addEventListener('animationend', e => {
        if (e.target.classList && e.target.classList.contains('pn-row')) redraw();
    }, true);

    // ---------- Модалка достижения: убираем «Прогресс: undefined» ----------
    // (обработчик academy.js вешается раньше и отрабатывает первым, наш идёт следом)
    document.querySelectorAll('.medal').forEach(b => b.addEventListener('click', () => {
        const t = document.getElementById('achText');
        if (t) t.textContent = t.textContent.replace(/\n?Прогресс: undefined/, '');
    }));

    // ---------- Закладка серии ----------
    const sb = document.getElementById('streakBtn'), sheet = document.getElementById('streakSheet');
    if (sb && sheet) {
        sb.addEventListener('click', () => setTimeout(() => {
            sb.setAttribute('aria-expanded', sheet.classList.contains('open') ? 'true' : 'false');
        }, 0));
        if (sb.dataset.lost === '1') {
            let seen = false;
            try { seen = sessionStorage.getItem('egemania-lost-seen') === '1'; } catch (e) { }
            if (!seen) {
                try { sessionStorage.setItem('egemania-lost-seen', '1'); } catch (e) { }
                setTimeout(() => sb.click(), 1000);
            }
        }
    }
})();
