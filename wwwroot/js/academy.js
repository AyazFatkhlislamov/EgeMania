// ===== ЕГЭ-мания: academy.js (подключается ПОСЛЕ site.js) =====

// ---------- Тема (по умолчанию тёмная; хранится в localStorage) ----------
(function () {
    const KEY = 'egemania-theme';
    const cur = () => { try { return localStorage.getItem(KEY) === 'light' ? 'light' : 'dark'; } catch { return 'dark'; } };
    const apply = t => t === 'light'
        ? document.documentElement.setAttribute('data-theme', 'light')
        : document.documentElement.removeAttribute('data-theme');
    apply(cur());
    document.querySelectorAll('[data-theme-toggle]').forEach(c => {
        c.checked = cur() === 'light';
        c.addEventListener('change', () => {
            const t = c.checked ? 'light' : 'dark';
            try { localStorage.setItem(KEY, t); } catch { }
            apply(t);
        });
    });
})();

// ---------- Тосты достижений: перехват ответов JSON с полем newAchievements ----------
(function () {
    const orig = window.fetch.bind(window);
    window.fetch = async (...args) => {
        const r = await orig(...args);
        try {
            if ((r.headers.get('content-type') || '').includes('json')) {
                r.clone().json().then(d => {
                    (d && d.newAchievements || []).forEach((a, i) => {
                        const title = typeof a === 'string' ? a : (a.title || '');
                        if (title) setTimeout(() => toast('Достижение: ' + title), i * 700);
                    });
                }).catch(() => { });
            }
        } catch { }
        return r;
    };
})();

// ---------- Модалки ----------
document.addEventListener('click', e => {
    const o = e.target.closest('[data-open]');
    if (o) { e.preventDefault(); document.getElementById(o.dataset.open)?.classList.add('open'); return; }
    if (e.target.closest('[data-close]') || e.target.classList.contains('modal'))
        e.target.closest('.modal')?.classList.remove('open');
});
document.addEventListener('keydown', e => {
    if (e.key === 'Escape') document.querySelectorAll('.modal.open').forEach(m => m.classList.remove('open'));
});

// ---------- Защита словом (удалить аккаунт и т.п.) ----------
document.querySelectorAll('[data-word-scope]').forEach(scope => {
    const inp = scope.querySelector('[data-word-input]'), btn = scope.querySelector('[data-word-btn]');
    if (!inp || !btn) return;
    const need = (inp.dataset.word || '').toLowerCase();
    const upd = () => { btn.disabled = inp.value.trim().toLowerCase() !== need; };
    inp.addEventListener('input', upd); upd();
});

// ---------- Зал: «Отказаться» через модалку со словом «подтвердить» ----------
(function () {
    const modal = document.getElementById('confirmModal');
    if (!modal) return;
    const inp = modal.querySelector('#confirmInput'), go = modal.querySelector('#confirmGo');
    let form = null;
    const upd = () => { go.disabled = inp.value.trim().toLowerCase() !== 'подтвердить'; };
    inp.addEventListener('input', upd);
    document.querySelectorAll('.js-unselect').forEach(b => b.addEventListener('click', e => {
        e.preventDefault();
        form = b.closest('form');
        inp.value = ''; upd();
        modal.classList.add('open');
        setTimeout(() => inp.focus(), 50);
    }));
    inp.addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); if (!go.disabled) go.click(); } });
    go.addEventListener('click', () => {
        if (!form || go.disabled) return;
        const h = form.querySelector('[name=confirm]');
        if (h) h.value = 'подтвердить';
        form.submit();
    });
})();

// ---------- «← Назад» ----------
document.querySelectorAll('[data-back]').forEach(a => a.addEventListener('click', e => {
    if (history.length > 1 && document.referrer.startsWith(location.origin)) { e.preventDefault(); history.back(); }
}));

// ---------- Закладка серии дней ----------
(function () {
    const btn = document.getElementById('streakBtn'), sh = document.getElementById('streakSheet');
    if (!btn || !sh) return;
    const hdr = document.querySelector('header.top');
    function layout() {
        const top = (hdr ? hdr.getBoundingClientRect().bottom : 56) - 2;
        const days = +btn.dataset.days || 0;
        const rows = Math.ceil(days / 15);
        const max = window.innerHeight - top - 16;                 // острые концы не уходят за экран
        const h = Math.min(window.innerHeight * 0.6 + rows * 28, max);
        const r = btn.getBoundingClientRect();
        const left = Math.max(8, Math.min(window.innerWidth - 208, r.left + r.width / 2 - 100));
        sh.style.top = top + 'px'; sh.style.left = left + 'px';
        sh.style.setProperty('--sh', Math.max(220, h) + 'px');
    }
    function setOpen(v) {
        if (v) layout();
        sh.classList.toggle('open', v);
        sh.setAttribute('aria-hidden', v ? 'false' : 'true');
    }
    btn.addEventListener('click', e => { e.stopPropagation(); setOpen(!sh.classList.contains('open')); });
    document.addEventListener('click', e => { if (!sh.contains(e.target)) setOpen(false); });
    document.addEventListener('keydown', e => { if (e.key === 'Escape') setOpen(false); });
    window.addEventListener('resize', () => { if (sh.classList.contains('open')) layout(); });
})();

// ---------- Профиль: модалка достижения ----------
(function () {
    const m = document.getElementById('achModal');
    if (!m) return;
    document.querySelectorAll('.medal').forEach(b => b.addEventListener('click', () => {
        const st = b.dataset.state;
        m.querySelector('#achTitle').textContent = b.dataset.title;
        let txt = '';
        if (st === 'earned') txt = `${b.dataset.desc}\nНаграда: +${b.dataset.xp} XP`;
        else if (st === 'open') txt = `Что нужно сделать: ${b.dataset.desc}\nНаграда: +${b.dataset.xp} XP`;
        else txt = 'Способ получения этого достижения держится в тайне Верховными магами.';
        m.querySelector('#achText').textContent = txt;
        m.querySelector('#achState').textContent = st === 'earned' ? 'Получено' : st === 'open' ? 'Не получено' : 'Тайна Академии';
        m.classList.add('open');
    }));
})();

// ---------- Формулы вида 2^(x − 3), log_a x → <sup>/<sub> ----------
document.querySelectorAll('.formula').forEach(f => {
    if (f.children.length || !/[\^_]/.test(f.textContent)) return;
    let h = esc(f.textContent);
    h = h.replace(/\^\(([^)]+)\)/g, '<sup>$1</sup>').replace(/\^(-?[\wа-яА-Я.]+)/g, '<sup>$1</sup>')
        .replace(/_\(([^)]+)\)/g, '<sub>$1</sub>').replace(/_([A-Za-zА-Яа-я0-9]+)/g, '<sub>$1</sub>');
    f.innerHTML = h;
});

// ---------- Зал испытаний ----------
(function () {
    const box = document.getElementById('trialBox');
    if (!box) return;
    const data = JSON.parse(document.getElementById('trialData').textContent);
    const qs = data.questions;
    let i = 0;

    function show() {
        box.innerHTML = `<div class="steps"><div class="bar"><i style="width:${i / qs.length * 100}%"></i></div>` +
            `<span class="cap">Задание ${i + 1} из ${qs.length}</span></div>${qHtml(qs[i])}` +
            `<button class="btn btn-gold wide" id="chk">Проверить</button><div id="fb"></div>`;
        box.querySelector('#chk').onclick = check;
    }
    async function check() {
        const a = readAns(box);
        if (!a) return;
        const btn = box.querySelector('#chk');
        btn.disabled = true;
        try {
            const r = await post('/Lesson/Answer', { questionId: qs[i].id, answer: a, nodeId: null, source: 'trial' });
            box.querySelectorAll('input').forEach(x => x.disabled = true);
            box.querySelector('#fb').innerHTML = fbHtml(r);
            btn.textContent = i + 1 < qs.length ? 'Далее' : 'Завершить испытание';
            btn.onclick = () => { i++; i < qs.length ? show() : finish(); };
        } catch { toast('Не удалось проверить ответ', true); }
        btn.disabled = false;
    }
    async function finish() {
        try {
            const r = await post('/Academy/TrialFinish');
            const again = `/Academy/Trials?count=${data.count}${data.subjectId ? '&subjectId=' + data.subjectId : ''}&start=true`;
            box.innerHTML = `<h2>${r.won ? 'Испытание пройдено' : 'Испытание не засчитано'}</h2>` +
                `<p>Верно ${r.correct} из ${r.total} (${r.percent}%). Для победы нужно ${data.pass}%.</p>` +
                (r.flawless && r.bonusXp ? `<p class="gold"><b>Без единой ошибки: +${r.bonusXp} XP</b></p>` : '') +
                `<div class="row"><a class="btn btn-gold" href="${again}">Новое испытание</a>` +
                `<a class="btn btn-line" href="/Academy/Trials">Другие настройки</a>` +
                (r.correct < r.total ? `<a class="btn btn-line" href="/Academy/Mistakes">Работа над ошибками</a>` : '') + `</div>`;
        } catch { toast('Не удалось сохранить итог испытания', true); }
    }
    show();
})();
