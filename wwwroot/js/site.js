const csrf = document.querySelector('meta[name=csrf]')?.content || '';
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
// Только безопасные теги формул: <sup>, <sub>, <br>
const safeHtml = s => esc(s).replace(/&lt;(\/?)(sup|sub)&gt;/g, '<$1$2>').replace(/&lt;br\s*\/?&gt;/g, '<br>');

async function post(url, data) {
    const r = await fetch(url, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': csrf },
        body: JSON.stringify(data || {})
    });
    if (!r.ok) throw new Error(r.status);
    return r.json();
}

function toast(msg, bad) {
    const t = document.createElement('div');
    t.className = 'toast' + (bad ? ' bad' : '');
    t.textContent = msg;
    document.getElementById('toasts').append(t);
    setTimeout(() => t.remove(), 4500);
}
document.querySelectorAll('.toast').forEach(t => setTimeout(() => t.remove(), 5500));

// ---------- Общая отрисовка задания ----------
function qHtml(q) {
    let h = `<span class="tag" data-qid="${q.id}">Задание ЕГЭ №${q.egeNo}</span><p class="qtext">${esc(q.text)}</p>`;
    if (q.type === 'choice')
        h += q.options.map((o, i) => `<label class="opt"><input type="radio" name="ans" value="${'ABCD'[i]}"><span>${esc(o)}</span></label>`).join('');
    else
        h += `<input class="inp light" name="ans" placeholder="Введи ответ" autocomplete="off">`;
    return h;
}
function readAns(root) {
    const r = root.querySelector('input[name=ans]:checked');
    if (r) return r.value;
    const t = root.querySelector('input.inp[name=ans]');
    return t ? t.value.trim() : '';
}
function fbHtml(r) {
    return `<div class="fb ${r.correct ? 'ok' : 'bad'}"><b>${r.correct ? 'Верно' : 'Ошибка'}</b>` +
        (r.correct ? '' : ` · правильный ответ: ${esc(r.correctAnswer)}`) +
        `<div class="expl"><b>Разбор решения</b><p>${esc(r.explanation)}</p></div></div>`;
}
const heartsHtml = n => [0, 1, 2].map(i => `<svg class="ic heart${i < n ? '' : ' off'}"><use href="#i-heart"/></svg>`).join('');

// ---------- Книги: анимация открытия ----------
document.querySelectorAll('.js-open').forEach(a => a.addEventListener('click', e => {
    e.preventDefault();
    a.closest('.bk').classList.add('opening');
    setTimeout(() => location.href = a.href, 350);
}));

// ---------- Линия тернистого пути ----------
function drawTrail() {
    const t = document.querySelector('.trail');
    if (!t) return;
    const b = t.getBoundingClientRect();
    const p = [...t.querySelectorAll('.pn')].map(e => {
        const r = e.getBoundingClientRect();
        return [r.left - b.left + r.width / 2, r.top - b.top + r.height / 2];
    });
    let d = '';
    p.forEach(([x, y], i) => {
        if (!i) { d = `M${x} ${y}`; return; }
        const [px, py] = p[i - 1], m = (py + y) / 2;
        d += ` C${px} ${m},${x} ${m},${x} ${y}`;
    });
    t.querySelector('.trail-line').innerHTML = `<path d="${d}"/>`;
}
drawTrail();
window.addEventListener('resize', drawTrail);

// ---------- Закладка ----------
const bm = document.getElementById('bm');
if (bm) bm.onclick = async () => {
    try {
        const r = await post('/Lesson/Bookmark', { nodeId: +bm.dataset.node });
        bm.classList.toggle('on', r.bookmarked);
        toast(r.bookmarked ? 'Конспект добавлен в закладки' : 'Закладка убрана');
    } catch { toast('Не удалось сохранить закладку', true); }
};

// ---------- Тест, экзамен, испытания, работа над ошибками ----------
(function initQuiz() {
    const box = document.getElementById('quiz');
    if (!box) return;
    const qs = JSON.parse(document.getElementById('quizData').textContent);
    const { node, source, pass } = box.dataset;
    let i = 0, right = 0;
    if (!qs.length) return;

    function show() {
        box.innerHTML = `<div class="steps"><div class="bar"><i style="width:${i / qs.length * 100}%"></i></div>` +
            `<span class="cap">Шаг ${i + 1} из ${qs.length}</span></div>${qHtml(qs[i])}` +
            `<button class="btn btn-gold wide" id="chk">Проверить</button><div id="fb"></div>`;
        box.querySelector('#chk').onclick = check;
    }

    async function check() {
        const a = readAns(box);
        if (!a) return;
        const btn = box.querySelector('#chk');
        btn.disabled = true;
        try {
            const r = await post('/Lesson/Answer', { questionId: qs[i].id, answer: a, nodeId: node ? +node : null, source });
            if (r.correct) right++;
            box.querySelectorAll('input').forEach(x => x.disabled = true);
            box.querySelector('#fb').innerHTML = fbHtml(r);
            btn.textContent = i + 1 < qs.length ? 'Далее' : 'Завершить';
            btn.onclick = () => { i++; i < qs.length ? show() : finish(); };
        } catch { toast('Не удалось проверить ответ', true); }
        btn.disabled = false;
    }

    async function finish() {
        if (!node) {
            box.innerHTML = `<h2>Готово</h2><p>Верно ${right} из ${qs.length}.</p>` +
                `<a class="btn btn-gold" href="${location.href}">${source === 'trial' ? 'Ещё испытание' : 'Обновить список'}</a>`;
            return;
        }
        try {
            const r = await post('/Lesson/Finish/' + node);
            box.innerHTML = `<h2>${r.passed ? 'Этап пройден!' : 'Пока не получилось'}</h2>` +
                `<p>Верно ${r.correct} из ${r.total} (${r.score}%). ` +
                (r.passed ? (r.xp ? `Награда: +${r.xp} XP.` : '') : `Для зачёта нужно ${pass}%. Ошибки сохранены в разделе «Ошибки».`) + `</p>` +
                `<div class="row">${r.passed ? '' : `<a class="btn btn-line" href="${r.retryUrl}">Попробовать снова</a>`}` +
                `<a class="btn btn-gold" href="${r.pathUrl}">Вернуться к пути</a></div>`;
        } catch { toast('Не удалось сохранить прогресс', true); }
    }

    show();
})();

// ---------- Бой с колдуном ----------
(function initBattle() {
    const el = document.getElementById('battle');
    if (!el) return;
    const init = JSON.parse(document.getElementById('battleData').textContent);
    let q = init.question, wait = false, busy = false;
    const qbox = el.querySelector('#bq'), fb = el.querySelector('#bfb'), btn = el.querySelector('#bbtn'),
        hint = el.querySelector('#bhint'), paper = el.querySelector('#bpaper');

    function upd(s) {
        document.querySelectorAll('.hearts').forEach(h => h.innerHTML = heartsHtml(s.hearts));
        el.querySelector('#bcombo').textContent = `Комбо: ${s.combo} / 3`;
        el.querySelector('#bline').textContent = s.line;
        const seg = s.bossMaxHp / 3, lost = s.bossMaxHp - s.bossHp;
        el.querySelector('#bhp').innerHTML = [0, 1, 2].map(k => {
            const left = 1 - Math.min(1, Math.max(0, (lost - k * seg) / seg));
            return `<div><span><i style="width:${left * 100}%"></i></span><small class="${s.phase === k + 1 ? 'on' : ''}">Фаза ${k + 1}</small></div>`;
        }).join('');
        el.querySelectorAll('[data-art]').forEach(b => b.disabled = s.used[b.dataset.art]);
    }

    function showQ() {
        wait = false;
        qbox.innerHTML = qHtml(q);
        fb.innerHTML = '';
        hint.innerHTML = '';
        btn.textContent = 'Ответить';
        btn.onclick = answer;
    }

    async function answer() {
        const a = readAns(qbox);
        if (!a || busy) return;
        busy = true; btn.disabled = true;
        try {
            const r = await post('/Battle/Answer', { answer: a });
            wait = true;
            upd(r);
            qbox.querySelectorAll('input').forEach(x => x.disabled = true);
            fb.innerHTML = fbHtml(r) + (r.comboStrike ? '<p><b>Магическое комбо! Усиленный удар по колдуну.</b></p>' : '');
            if (!r.correct) { paper.classList.remove('shake'); void paper.offsetWidth; paper.classList.add('shake'); }
            if (r.finished) {
                btn.textContent = 'Завершить бой';
                btn.onclick = () => location.href = r.resultUrl;
            } else {
                btn.textContent = 'Следующая атака';
                btn.onclick = () => { q = r.question; showQ(); };
            }
        } catch { toast('Связь с Академией потеряна', true); }
        busy = false; btn.disabled = false;
    }

    el.querySelectorAll('[data-art]').forEach(b => b.onclick = async () => {
        if (wait || busy) return;
        busy = true;
        try {
            const r = await post('/Battle/Artifact', { type: b.dataset.art });
            upd(r);
            toast(r.message, b.dataset.art === 'mushroom' && !r.hint);
            if (r.finished) { location.href = r.resultUrl; return; }
            if (r.question && r.question.id !== q.id) { q = r.question; showQ(); }
            if (r.hint) hint.innerHTML = `<div class="hintbox">${safeHtml(r.hint)}</div>`;
        } catch { toast('Артефакт не сработал', true); }
        busy = false;
    });

    upd(init);
    showQ();
})();
