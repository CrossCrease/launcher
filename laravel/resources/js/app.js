// Small pieces of behaviour on top of Livewire. As in UNIT3D, Livewire and the Alpine that comes with it
// are imported here as modules and started once everything below is registered.
import { Livewire, Alpine } from '../../vendor/livewire/livewire/dist/livewire.esm';

// The desktop launcher's avatar colour: 31 * h + c over the ID, 32-bit, hue = |h % 360|.
function hueOf(text) {
    let h = 0;
    for (const c of String(text || '')) h = (Math.imul(h, 31) + c.codePointAt(0)) | 0;
    return Math.abs(h % 360);
}

const typing = (e) => /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName) || e.target.isContentEditable;

{
    // The window: friends panel open or closed (remembered), and keys that work everywhere.
    Alpine.data('shell', () => ({
        friendsOpen: localStorage.getItem('cc.friends') !== '0',
        init() {
            this.$watch('friendsOpen', (v) => localStorage.setItem('cc.friends', v ? '1' : '0'));
        },
        key(e) {
            if (typing(e) || e.ctrlKey || e.metaKey || e.altKey) return;
            if (e.key === '/') {
                const input = document.querySelector('[data-search-input]');
                if (input) { e.preventDefault(); input.focus(); input.select(); }
            } else if (e.key === 'f' || e.key === 'F') {
                this.friendsOpen = !this.friendsOpen;
            }
        },
    }));

    Alpine.data('toasts', () => ({
        items: [],
        push(detail) {
            const d = Array.isArray(detail) ? detail[0] : detail;
            const t = { id: Date.now() + Math.random(), kind: d.kind || 'ok', text: d.text || '' };
            this.items.push(t);
            setTimeout(() => (this.items = this.items.filter((x) => x.id !== t.id)), 4200);
        },
    }));

    // The spotlight cover leans toward the pointer.
    Alpine.data('tilt', () => ({
        move(e) {
            const r = this.$el.getBoundingClientRect();
            const x = (e.clientX - r.left) / r.width - 0.5;
            const y = (e.clientY - r.top) / r.height - 0.5;
            this.$el.style.setProperty('--rx', (-y * 8).toFixed(2) + 'deg');
            this.$el.style.setProperty('--ry', (x * 10).toFixed(2) + 'deg');
            this.$el.style.setProperty('--sx', ((x + 0.5) * 100).toFixed(1) + '%');
        },
        reset() {
            this.$el.style.setProperty('--rx', '0deg');
            this.$el.style.setProperty('--ry', '0deg');
        },
    }));

    // Players online over the last week: the day labels and the busiest hour, in this PC's time.
    Alpine.data('week', (peaks, end, step) => ({
        days: [],
        busiest: '',
        init() {
            const endMs = Date.parse(end) || Date.now();
            const stepMs = (step || 60) * 60000;
            const byHour = new Array(24).fill(0);
            peaks.forEach((v, i) => { byHour[new Date(endMs - (peaks.length - i) * stepMs).getHours()] += v; });
            const most = Math.max(...byHour);
            if (most > 0) {
                this.busiest = 'Busiest around ' + String(byHour.indexOf(most)).padStart(2, '0') + ':00';
            }
            const dayFmt = new Intl.DateTimeFormat('en-GB', { weekday: 'short' });
            for (let d = 6; d >= 0; d--) this.days.push(dayFmt.format(new Date(endMs - d * 86400000)));
        },
    }));

    // Arrow keys move between covers in the collection; Enter or Space selects (the cover is a button).
    Alpine.data('collection', () => ({
        nav(e) {
            if (!['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'Home', 'End'].includes(e.key) || typing(e)) return;
            const cards = [...this.$el.querySelectorAll('[data-card]')];
            if (!cards.length) return;
            let i = cards.indexOf(document.activeElement);
            if (i < 0) i = Math.max(0, cards.findIndex((c) => c.classList.contains('is-selected')));
            const here = cards[i].getBoundingClientRect();
            let next = i;
            if (e.key === 'ArrowLeft') next = i - 1;
            else if (e.key === 'ArrowRight') next = i + 1;
            else if (e.key === 'Home') next = 0;
            else if (e.key === 'End') next = cards.length - 1;
            else {
                // Up and down: the nearest cover in the row above or below.
                const down = e.key === 'ArrowDown';
                let best = -1, bestScore = Infinity;
                cards.forEach((c, j) => {
                    if (j === i) return;
                    const r = c.getBoundingClientRect();
                    const dy = down ? r.top - here.bottom : here.top - r.bottom;
                    if (dy < -2) return;
                    const score = dy * 4 + Math.abs(r.left + r.width / 2 - (here.left + here.width / 2));
                    if (score < bestScore) { bestScore = score; best = j; }
                });
                if (best >= 0) next = best;
            }
            next = Math.max(0, Math.min(cards.length - 1, next));
            e.preventDefault();
            cards[next].focus();
            cards[next].scrollIntoView({ block: 'nearest', behavior: 'smooth' });
        },
    }));

    // The friends list's profile card, beside the row the pointer rests on.
    Alpine.data('hovercard', () => ({
        card: null,
        pos: '',
        timer: null,
        show(el, person) {
            clearTimeout(this.timer);
            const open = () => {
                const r = el.getBoundingClientRect();
                const top = Math.max(12, Math.min(window.innerHeight - 340, r.top - 8));
                this.pos = `top:${Math.round(top)}px; left:${Math.round(r.left - 316)}px`;
                this.card = { ...person, hue: hueOf(person.id || person.name), letter: (person.name || '?').charAt(0).toUpperCase() };
            };
            if (this.card) open(); else this.timer = setTimeout(open, 400);
        },
        keep() { clearTimeout(this.timer); },
        hide() {
            clearTimeout(this.timer);
            this.timer = setTimeout(() => (this.card = null), 160);
        },
    }));

    // Ctrl K: every game, player and page, filtered as you type.
    Alpine.data('palette', (items) => ({
        items,
        shown: false,
        query: '',
        index: 0,
        get results() {
            const q = this.query.trim().toLowerCase();
            if (!q) return this.items.filter((i) => i.kind !== 'Player').slice(0, 30);
            const scored = [];
            for (const item of this.items) {
                const at = item.label.toLowerCase().indexOf(q);
                if (at < 0 && !item.sub.toLowerCase().includes(q)) continue;
                scored.push([at === 0 ? 0 : at > 0 ? 1 : 2, item]);
            }
            scored.sort((a, b) => a[0] - b[0]);
            return scored.slice(0, 40).map((s) => s[1]);
        },
        open() {
            this.shown = true;
            this.query = '';
            this.index = 0;
            this.$nextTick(() => this.$refs.input.focus());
        },
        close() { this.shown = false; },
        move(d) { this.index = Math.max(0, Math.min(this.results.length - 1, this.index + d)); },
        go(i = this.index) {
            const item = this.results[i];
            if (!item) return;
            this.close();
            Livewire.navigate(item.url);
        },
        init() { this.$watch('query', () => (this.index = 0)); },
    }));

    // A table that sorts by any column, in the browser.
    Alpine.data('board', (rows, columns, key) => ({
        rows,
        columns,
        key,
        desc: true,
        get sorted() {
            const k = this.key, sign = this.desc ? -1 : 1;
            return [...this.rows].sort((a, b) => {
                const x = a[k] ?? -Infinity, y = b[k] ?? -Infinity;
                if (typeof x === 'string' || typeof y === 'string') return sign * String(x).localeCompare(String(y));
                return sign * (x - y) || a.player.localeCompare(b.player);
            });
        },
        sortBy(k, lowFirst) {
            if (this.key === k) this.desc = !this.desc;
            else { this.key = k; this.desc = !lowFirst; }
        },
        show(r, c) {
            const v = r[c[0]];
            if (v === null || v === undefined) return '–';
            switch (c[2]) {
                case 'pct': return (Math.round(v * 10) / 10) + '%';
                case 'signed': return v > 0 ? '+' + v : String(v);
                case 'dec': return Number(v).toFixed(2);
                case 'streak': return v > 0 ? 'W' + v : v < 0 ? 'L' + -v : '–';
                default: return typeof v === 'number' ? v.toLocaleString('en-GB') : v;
            }
        },
    }));
}

Livewire.start();
