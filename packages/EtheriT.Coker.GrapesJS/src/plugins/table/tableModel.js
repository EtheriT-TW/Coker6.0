/*
 * 表格資料模型：讀取畫布裡的表格、增減列欄、產生前台 HTML。
 *
 * t = {
 *   d    每格的 HTML（[列][欄]，被合併蓋住的格子是空字串）
 *   m    合併範圍 { r, c, h, w }
 *   head 標題位置 top / left / both
 *   look 外觀 line / stripe / plain；custom 沿用舊表格原本的樣式
 *   rwd  寬度不夠時 auto / card / scroll / stack；空字串維持原樣（只有 custom 可用）
 *   when 什麼時候改：空字串是放不下時 / phone / tablet
 *   lb   卡片第一欄的欄名：no 不顯示
 *   cap  表格標題，sum 表格描述；都放在 caption 裡
 *   opts 每欄的常用選項
 *   w    每欄寬度（%，加總 100）；空陣列是自動
 *   tw   表格寬度：空字串是滿版 / auto 依內容 / 50% / 500px；ta 不是滿版時的位置 center / right
 *   dv   平板、手機各自的 { w, tw, ta }；null 代表沒有另外設定（平板和電腦相同，手機滿版、欄寬自動）
 *        寬度不夠、改變顯示方式時，w 與 tw 都不套用
 *   xr xc 隱藏的列、欄
 *   x    文字與顏色，鍵名見 styleKeys；dx 是平板、手機各自改過的，沒有改的沿用較大的裝置
 *   o or ot 舊表格原本的儲存格、列、表格屬性
 * }
 */
export const rootClass = 'coker-table';
export const looks = ['line', 'stripe', 'plain'];
const modes = ['card', 'scroll', 'stack'];
const widthByDevice = { phone: 480, tablet: 820 };
const maxCardFields = 12;
// Table.css 只準備了這麼多欄的寬度
export const maxSizedColumns = 24;
export const minColumnWidth = 5;

// x 的鍵名對應的 CSS 變數：h 標題、c 內容；s 大小、c 顏色、b 背景、w 粗細、a 對齊；bc 線條顏色
export const styleKeys = Object.freeze({
    hs: '--ct-hs', hc: '--ct-hc', hb: '--ct-hb', hw: '--ct-hw', ha: '--ct-ha',
    cs: '--ct-cs', cc: '--ct-cc', cb: '--ct-cb', cw: '--ct-cw', ca: '--ct-ca',
    bc: '--ct-bc'
});

// Table.css 依螢幕寬度選用：平板 991.98px 以下、手機 767.98px 以下
export const devices = ['full', 'tablet', 'phone'];
const sizePrefix = { full: '--ct-', tablet: '--ct-t-', phone: '--ct-p-' };
export const isTableStyle = name => Object.values(styleKeys).includes(name) || /^--ct-(?:[tp]-)?(?:w\d+|tw|tm|tn)$/.test(name) || /^--ct-[tp]-(?:[hc][scbwa]|bc)$/.test(name);
const deviceKey = (key, device) => sizePrefix[device] + key;
export const textOfDevice = (t, device) => device === 'full' ? t.x || {} : t.dx?.[device] || {};
/* 這個裝置實際的文字與顏色 */
export const styleAt = (t, device) => Object.assign({}, ...devices.slice(0, devices.indexOf(device) + 1).map(name => textOfDevice(t, name)));
const margins = { center: '0 auto', right: '0 0 0 auto' };
export const minTableWidth = 20;

export const clone = value => JSON.parse(JSON.stringify(value));
export const escapeHtml = value => String(value ?? '')
    .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
export const textToHtml = value => escapeHtml(value).replace(/\n/g, '<br>');

const textCache = new Map();
export function textOf(html) {
    if (!html) return '';
    if (textCache.has(html)) return textCache.get(html);
    const body = new DOMParser().parseFromString(html, 'text/html').body;
    body.querySelectorAll('br').forEach(br => br.replaceWith('\n'));
    const text = body.textContent.replace(/[^\S\n]+/g, ' ').trim();
    if (textCache.size > 2000) textCache.clear();
    textCache.set(html, text);
    return text;
}
const isRich = html => /<(a|img|picture|video|audio|iframe|button|input|select|table|svg)\b/i.test(html || '');

export function createTable(head = 'top') {
    const d = head === 'left'
        ? [['名稱', ''], ['說明', ''], ['備註', '']]
        : [['名稱', '說明', '備註'], ['', '', ''], ['', '', '']];
    return { d, m: [], head, look: 'line', rwd: 'auto', when: '', lb: '', cap: '', sum: '', opts: d[0].map(() => []), w: [], tw: '', ta: '', dv: { tablet: null, phone: null }, dx: { tablet: {}, phone: {} }, xr: [], xc: [], x: {} };
}

/* ---------- 查詢 ---------- */
export const at = (t, r, c) => t.m.find(m => r >= m.r && r < m.r + m.h && c >= m.c && c < m.c + m.w);
export const valueAt = (t, r, c) => {
    const m = at(t, r, c);
    return m ? t.d[m.r][m.c] : t.d[r][c];
};
export const headRows = t => t.head === 'left'
    ? 0
    : Math.min(t.d.length, Math.max(1, ...t.m.filter(m => m.r === 0).map(m => m.h)));
export const isHead = (t, r, c) => r < headRows(t) || (t.head !== 'top' && c === 0);
const labelAt = (t, c) => [...new Set(
    Array.from({ length: headRows(t) }, (_, r) => textOf(valueAt(t, r, c))).filter(Boolean)
)].join(' ').replace(/\s+/g, ' ');
export const columnLabel = labelAt;

export function flags(t, kind) {
    const length = kind === 'r' ? t.d.length : t.d[0].length;
    const list = (t['x' + kind] ??= []);
    while (list.length < length) list.push(0);
    return list;
}
export const isLocked = (t, kind, i) => kind === 'r' ? i < headRows(t) : t.head !== 'top' && i === 0;
export const isHidden = (t, kind, i) => !!flags(t, kind)[i] && !isLocked(t, kind, i);
export const hiddenSummary = t => [['r', '列'], ['c', '欄']]
    .map(([kind, unit]) => [flags(t, kind).filter((_, i) => isHidden(t, kind, i)).length, unit])
    .filter(([count]) => count).map(([count, unit]) => `${count} ${unit}`).join('、');

/* ---------- 欄寬 ---------- */
export const sizeOf = (t, device) => device === 'full' ? t
    : t.dv[device] || (device === 'tablet' ? t : { w: [], tw: '', ta: '' });
/* 要修改平板或手機時，先從目前的樣子複製一份 */
export function ownSize(t, device) {
    if (device === 'full') return t;
    const { w, tw, ta } = sizeOf(t, device);
    return (t.dv[device] ??= { w: [...w], tw, ta });
}
const sizesOf = t => [t, t.dv?.tablet, t.dv?.phone].filter(size => size?.w?.length);
function writeSize(style, device, size, t) {
    const prefix = sizePrefix[device];
    const set = (name, value) => { style[prefix + name] = value; };
    // 平板沒有寫的項目會沿用電腦，所以改回預設值時也要寫出來
    const all = device === 'tablet';
    if (size.w.length) size.w.forEach((value, c) => set(`w${c + 1}`, `${value}%`));
    else if (all) t.w.forEach((_, c) => set(`w${c + 1}`, 'auto'));
    if (size.tw || all) set('tw', size.tw || '100%');
    // 用 % 縮小時先保留放得下內容的寬度，真的不夠才改變顯示方式
    if (size.tw.endsWith('%')) set('tn', `${neededWidth(t)}px`);
    else if (all) set('tn', '0px');
    if (size.tw && margins[size.ta]) set('tm', margins[size.ta]);
    else if (all) set('tm', '0');
}
function readSize(style, device, count) {
    const read = name => String(style[sizePrefix[device] + name] || '').trim().replace(/\s+/g, ' ');
    const size = { w: [], tw: '', ta: '' };
    const width = read('tw');
    if (width !== '100%' && /^(auto|[\d.]+(%|px))$/.test(width)) size.tw = width;
    size.ta = Object.keys(margins).find(name => margins[name] === read('tm')) || '';
    const widths = Array.from({ length: count }, (_, c) => parseFloat(read(`w${c + 1}`)) || 0);
    if (widths.every(Boolean)) setWidths(size, widths);
    return size;
}
export function setWidths(t, list) {
    const total = list.reduce((sum, value) => sum + value, 0);
    if (list.length < 2 || list.length > maxSizedColumns || !(total > 0)) { t.w = []; return; }
    t.w = list.map(value => Math.round(value / total * 1000) / 10);
    const last = t.w.indexOf(Math.max(...t.w));
    t.w[last] = Math.round((t.w[last] + 100 - t.w.reduce((sum, value) => sum + value, 0)) * 10) / 10;
}

/* ---------- 增減與移動 ---------- */
// 舊表格新增的格子沿用旁邊格子的樣式；id 不能重複，改記在 from，套用時再複製樣式。
const copyCell = cell => {
    if (!cell) return cell;
    const { id, ...a } = cell.a;
    delete a.rowspan;
    delete a.colspan;
    return { n: cell.n, a, from: id || cell.from };
};
export function insertRow(t, i, row) {
    flags(t, 'r').splice(i, 0, 0);
    if (t.o) {
        const near = i > 0 ? i - 1 : 0;
        t.o.splice(i, 0, t.o[near].map(copyCell));
        const { id, ...a } = t.or[near].a;
        t.or.splice(i, 0, { ...t.or[near], a });
    }
    t.m.forEach(m => { if (m.r >= i) m.r++; else if (m.r + m.h > i) m.h++; });
    t.d.splice(i, 0, row || t.d[0].map(() => ''));
}
export function insertColumn(t, i) {
    flags(t, 'c').splice(i, 0, 0);
    t.o?.forEach(row => row.splice(i, 0, copyCell(row[i > 0 ? i - 1 : 0])));
    t.m.forEach(m => { if (m.c >= i) m.c++; else if (m.c + m.w > i) m.w++; });
    t.d.forEach(row => row.splice(i, 0, ''));
    t.opts.splice(i, 0, []);
    sizesOf(t).forEach(size => setWidths(size, size.w.toSpliced(i, 0, 100 / size.w.length)));
}
export function remove(t, kind, i) {
    flags(t, kind).splice(i, 1);
    const [p, z] = kind === 'r' ? ['r', 'h'] : ['c', 'w'];
    // 合併的內容存在左上角，刪掉第一列（欄）時移到下一格
    t.m.forEach(m => {
        if (m[p] !== i || m[z] < 2) return;
        if (kind === 'r') t.d[i + 1][m.c] = t.d[m.r][m.c];
        else t.d[m.r][i + 1] = t.d[m.r][m.c];
        if (t.o) {
            if (kind === 'r') t.o[i + 1][m.c] = t.o[m.r][m.c];
            else t.o[m.r][i + 1] = t.o[m.r][m.c];
        }
    });
    t.m.forEach(m => { if (m[p] > i) m[p]--; else if (m[p] + m[z] > i) m[z]--; });
    t.m = t.m.filter(m => m.h > 0 && m.w > 0 && (m.h > 1 || m.w > 1));
    if (kind === 'r') {
        t.d.splice(i, 1);
        t.o?.splice(i, 1);
        t.or?.splice(i, 1);
    } else {
        t.d.forEach(row => row.splice(i, 1));
        t.o?.forEach(row => row.splice(i, 1));
        t.opts.splice(i, 1);
        sizesOf(t).forEach(size => setWidths(size, size.w.toSpliced(i, 1)));
    }
}
export function canMove(t, kind, from, to) {
    const [p, z] = kind === 'r' ? ['r', 'h'] : ['c', 'w'];
    const low = Math.min(from, to);
    const high = Math.max(from, to);
    return !t.m.some(m => m[z] > 1 && m[p] <= high && m[p] + m[z] > low);
}
export function move(t, kind, from, to) {
    const p = kind;
    const shift = list => list.splice(to, 0, list.splice(from, 1)[0]);
    shift(flags(t, kind));
    if (kind === 'r') {
        shift(t.d);
        if (t.o) { shift(t.o); shift(t.or); }
    } else {
        t.d.forEach(shift);
        t.o?.forEach(shift);
        shift(t.opts);
        sizesOf(t).forEach(size => shift(size.w));
    }
    t.m.forEach(m => {
        if (m[p] === from) m[p] = to;
        else if (from < to && m[p] > from && m[p] <= to) m[p]--;
        else if (from > to && m[p] >= to && m[p] < from) m[p]++;
    });
}
export function merge(t, q) {
    const values = [];
    t.m = t.m.filter(m => !(m.r >= q.r1 && m.r <= q.r2 && m.c >= q.c1 && m.c <= q.c2));
    for (let r = q.r1; r <= q.r2; r++) {
        for (let c = q.c1; c <= q.c2; c++) {
            if (t.d[r][c]) values.push(t.d[r][c]);
            t.d[r][c] = '';
        }
    }
    t.d[q.r1][q.c1] = values.join(' ');
    t.m.push({ r: q.r1, c: q.c1, h: q.r2 - q.r1 + 1, w: q.c2 - q.c1 + 1 });
}

/* 從 (r0, c0) 開始填入 { d, m }，格子不夠時自動增加；「自訂」外觀不能合併，只填內容 */
export function fill(t, data, r0, c0) {
    const R = data.d.length;
    const C = data.d[0].length;
    while (t.d.length < r0 + R) insertRow(t, t.d.length);
    while (t.d[0].length < c0 + C) insertColumn(t, t.d[0].length);
    t.m = t.m.filter(m => m.r + m.h <= r0 || m.r >= r0 + R || m.c + m.w <= c0 || m.c >= c0 + C);
    data.d.forEach((row, i) => row.forEach((html, j) => { t.d[r0 + i][c0 + j] = html; }));
    if (t.look !== 'custom') t.m.push(...data.m.map(m => ({ ...m, r: m.r + r0, c: m.c + c0 })));
}
/* 整個換成 { d, m }；外觀不變，欄名相同的欄保留常用選項 */
export function replaceContent(t, data) {
    let { d, m } = data;
    // 最上面整列合併的通常是表格名稱，不是欄名
    if (d.length > 1 && d[0].length > 1 && m.some(item => item.r === 0 && item.h === 1 && item.w === d[0].length) && textOf(d[0][0])) {
        t.cap = escapeHtml(textOf(d[0][0]));
        d = d.slice(1);
        m = m.filter(item => item.r > 0).map(item => ({ ...item, r: item.r - 1 }));
    }
    if (t.d[0].length !== d[0].length) sizesOf(t).forEach(size => { size.w = []; });
    const options = new Map(t.d[0].map((_, c) => [labelAt(t, c), t.opts[c]]));
    t.m = [];
    while (t.d.length > d.length) remove(t, 'r', t.d.length - 1);
    while (t.d[0].length > d[0].length) remove(t, 'c', t.d[0].length - 1);
    fill(t, { d, m }, 0, 0);
    t.xr = [];
    t.xc = [];
    t.opts = t.d[0].map((_, c) => [...(options.get(labelAt(t, c)) || [])]);
}

/* 拿掉隱藏的列、欄；q 記住原本的位置 */
export function strip(source) {
    const t = clone(source);
    const q = { r: t.d.map((_, i) => i), c: t.d[0].map((_, i) => i) };
    for (const kind of ['r', 'c']) {
        for (const i of q[kind].filter(i => isHidden(source, kind, i)).reverse()) {
            if (q[kind].length < 2) break;
            remove(t, kind, i);
            q[kind].splice(i, 1);
        }
    }
    t.xr = [];
    t.xc = [];
    t.q = q;
    return t;
}

/* ---------- 寬度不夠時 ---------- */
const fullRow = (t, r) => t.m.find(m => m.w === t.d[0].length && r >= m.r && r < m.r + m.h);

/*
 * 每一列在卡片裡的角色。第一欄上下合併時整組做成一張卡片，共用的內容只出現一次；
 * 前台只輸出一份表格，卡片完全由這些 class／data-* 與 CSS 排出來。
 */
function layoutRows(t, mode) {
    const R = t.d.length;
    const C = t.d[0].length;
    const rows = Array.from({ length: R }, () => ({ cls: [], cells: {}, carry: [] }));
    let lost = false;
    const same = (a, b, c) => at(t, a, c) && at(t, a, c) === at(t, b, c);
    const carry = (row, r, c) => {
        const html = valueAt(t, r, c);
        if (isRich(html)) lost = true;
        const text = textOf(html);
        if (text) row.carry.push(`${labelAt(t, c)}：${text}`);
    };

    for (let r = headRows(t); r < R;) {
        const section = fullRow(t, r);
        if (section) {
            for (let i = r; i < section.r + section.h; i++) rows[i].cls.push('ct-sec');
            r = section.r + section.h;
            continue;
        }
        const first = at(t, r, 0);
        const count = first && first.w === 1 ? first.r + first.h - r : 1;
        const list = Array.from({ length: count }, (_, i) => r + i);
        const cols = Array.from({ length: C - 1 }, (_, i) => i + 1);
        const common = count > 1 ? cols.filter(c => list.every(i => same(r, i, c))) : [];
        const [key, ...rest] = cols.filter(c => !common.includes(c));
        const pair = mode === 'card' && count > 1 && rest.length === 1;
        const steps = [];

        for (const i of list) {
            const last = steps.at(-1);
            if (last && rest.length && key != null && !at(t, i, key)
                && !isRich(t.d[i][key]) && rest.every(c => same(last.r, i, c))) {
                const text = textOf(t.d[i][key]);
                if (text) last.also.push(text);
                rows[i].cls.push('ct-skip');
            } else {
                steps.push({ r: i, also: [] });
            }
        }
        rows[r].cls.push('ct-start');
        rows[steps.at(-1).r].cls.push('ct-end');
        steps.forEach((step, index) => {
            const row = rows[step.r];
            if (index) row.cls.push('ct-next');
            for (const c of cols) {
                const m = at(t, step.r, c);
                const isCommon = common.includes(c);
                if (m && m.r < step.r) {
                    if (!isCommon || step.r === r) carry(row, step.r, c);
                    continue;
                }
                const cell = { cls: isCommon ? ['ct-common'] : [], label: labelAt(t, c) };
                if (pair && !isCommon) {
                    cell.cls.push(c === key ? 'ct-key' : 'ct-val');
                    if (index || t.lb === 'no') cell.label = '';
                }
                if (c === key && step.also.length) cell.also = '、' + step.also.join('、');
                row.cells[c] = cell;
            }
        });
        rows[r].cells[0] = { cls: ['ct-title'], label: t.lb === 'no' ? '' : labelAt(t, 0) };
        r += count;
    }
    return { rows, lost };
}

/* 不能用卡片或上下排列的原因；空字串代表可以用。傳入已拿掉隱藏內容的表格 */
export function whyNot(t, mode) {
    if (!['card', 'stack'].includes(mode)) return '';
    const H = headRows(t);
    const C = t.d[0].length;
    const number = (kind, i) => (t.q?.[kind][i] ?? i) + 1;
    const partial = t.m.find(m => m.r >= H && m.w > 1 && m.w < C);

    if (t.d.length <= H) return '還沒有內容';
    if (C < 2) return '只有一欄';
    if (t.m.some(m => m.r < H && m.r + m.h > H)) return '標題和內容合併在一起';
    if (partial) return `第 ${number('r', partial.r)} 列有左右合併的內容，拆開後會分不清屬於哪一欄`;

    if (t.head === 'left') {
        if (mode === 'stack') return C > 2 ? '內容超過一欄，上下排列會分不出是哪一欄' : '';
        if (C === 2) return '只有一欄內容，做成卡片和原本的表格一樣';
        if (t.m.length) return '標題在左，而且有合併的儲存格';
        if (C - 1 > maxCardFields) return `內容超過 ${maxCardFields} 欄`;
        const empty = t.d.findIndex((row, r) => r > 0 && !textOf(row[0]));
        return empty > 0 ? `第 ${number('r', empty)} 列沒有標題` : '';
    }

    const seen = new Map();
    for (let c = 1; c < C; c++) {
        const label = labelAt(t, c);
        if (!label) return `第 ${number('c', c)} 欄沒有標題`;
        if (seen.has(label)) return `第 ${number('c', seen.get(label))} 欄和第 ${number('c', c)} 欄的標題相同`;
        seen.set(label, c);
    }
    return layoutRows(t, mode).lost ? '上下合併的儲存格裡有圖片或連結' : '';
}
export function autoMode(t) {
    const fields = t.head === 'left' ? t.d.length : t.d[0].length;
    const order = t.head === 'both' || fields > 8
        ? []
        : t.head === 'left' && t.d[0].length < 3 ? ['stack', 'card'] : ['card'];
    return order.find(mode => !whyNot(t, mode)) || 'scroll';
}
export const modeOf = t => t.rwd === '' ? '' : t.rwd === 'auto' ? autoMode(t) : whyNot(t, t.rwd) ? autoMode(t) : t.rwd;

/* 需要的寬度：依每欄最長的文字估算，中文字較寬 */
const lineWidth = html => Math.max(...textOf(html).split('\n')
    .map(line => [...line].reduce((sum, char) => sum + (char > '\u2e80' ? 16 : 9), 0)));
// 標題和第一欄的短文字不折行，避免「商品編號」只剩最後一個字掉到下一行
export const isShort = (t, r, c) => {
    const width = lineWidth(t.d[r][c]);
    return (isHead(t, r, c) || c === 0) && width > 0 && width <= 144 && !isRich(t.d[r][c]);
};
export function neededWidth(t) {
    const width = (html, scale) =>
        Math.max(/<(img|video|iframe|picture)\b/i.test(html) ? 100 : 0, lineWidth(html)) * scale;
    const needs = t.d[0].map((_, c) => {
        const longest = Math.max(...t.d.map((row, r) => at(t, r, c)?.w > 1
            ? 0
            : width(row[c], parseFloat(t.x?.[isHead(t, r, c) ? 'hs' : 'cs']) || 1)));
        return Math.min(190, Math.max(72, 24 + longest));
    });
    return Math.round(needs.reduce((sum, value) => sum + value, 0));
}
export const switchWidth = t => widthByDevice[t.when] || neededWidth(t);

/* ---------- 輸出 ---------- */
const attributesOf = attributes => Object.entries(attributes)
    .filter(([, value]) => value !== undefined && value !== null && value !== false)
    .map(([name, value]) => ` ${name}="${escapeHtml(value === true ? '' : value)}"`).join('');

const isDark = hex => {
    const n = parseInt(hex.slice(1), 16);
    return .299 * (n >> 16) + .587 * (n >> 8 & 255) + .114 * (n & 255) < 150;
};
const readable = background => isDark(background) ? '#ffffff' : '#1d2329';
export function styleOf(t) {
    const style = {};
    if (t.look === 'custom') return style;
    for (const device of devices) {
        const own = textOfDevice(t, device);
        for (const [key, value] of Object.entries(own)) style[deviceKey(key, device)] = value;
        // 只改背景時，文字自動選看得清楚的顏色
        const all = styleAt(t, device);
        for (const k of ['h', 'c']) if (own[k + 'b'] && !all[k + 'c']) style[deviceKey(k + 'c', device)] = readable(own[k + 'b']);
    }
    writeSize(style, 'full', t, t);
    if (t.dv?.tablet) writeSize(style, 'tablet', t.dv.tablet, t);
    if (t.dv?.phone) writeSize(style, 'phone', t.dv.phone, t);
    return style;
}

// 描述直接寫在 caption 裡：看得到，報讀軟體也讀得到；table 的 summary 屬性在 HTML5 已停用
const captionHtml = t => t.cap || t.sum
    ? `<caption>${t.cap || ''}${t.sum ? `<span class="ct-desc">${t.sum}</span>` : ''}</caption>` : '';

function tableHtml(t, mode, wrapped) {
    const custom = t.look === 'custom';
    const layout = ['card', 'stack'].includes(mode) && t.head !== 'left' ? layoutRows(t, mode).rows : null;
    const H = headRows(t);
    const R = t.d.length;
    const C = t.d[0].length;
    const rowTag = (r, inner) => {
        const original = custom ? { ...t.or[r].a } : {};
        const row = layout?.[r];
        const cls = [original.class, ...(row?.cls || []), !custom && r >= H && (r - H) % 2 ? 'ct-alt' : '']
            .filter(Boolean).join(' ');
        return `<tr${attributesOf({ ...original, class: cls || null, 'data-carry': row?.carry.join('\n') || null })}>${inner}</tr>`;
    };
    const cellTag = (r, c) => {
        const m = at(t, r, c);
        if (m && (m.r !== r || m.c !== c)) return '';
        const head = isHead(t, r, c);
        const source = custom ? t.o[r][c] : null;
        const tag = source ? source.n : head ? 'th' : 'td';
        const attributes = { ...(source?.a || {}) };
        const cls = [attributes.class];
        let label = null;
        let also = null;
        if (!custom && isShort(t, r, c)) cls.push('ct-nw');
        delete attributes.rowspan;
        delete attributes.colspan;
        if (source?.from && !attributes.id) attributes['data-ct-from'] = source.from;
        if (m?.h > 1) attributes.rowspan = m.h;
        if (m?.w > 1) attributes.colspan = m.w;
        if (tag === 'th' && !attributes.scope) attributes.scope = r < H ? 'col' : 'row';

        const info = layout?.[r].cells[c];
        if (info) {
            cls.push(...info.cls);
            label = info.label;
            also = info.also;
        } else if (mode === 'card' && t.head === 'left' && c > 0) {
            // 一欄一張卡片：CSS 依欄位順序重排，所以每格都要帶列標題
            if (r === 0) cls.push('ct-start');
            if (r === R - 1) cls.push('ct-end');
            label = textOf(t.d[r][0]);
        }
        const inner = wrapped
            ? `<div${attributesOf({ class: 'ct-v', 'data-also': also })}>${t.d[r][c]}</div>`
            : t.d[r][c];
        return `<${tag}${attributesOf({ ...attributes, class: cls.filter(Boolean).join(' ') || null, 'data-label': label || null })}>${inner}</${tag}>`;
    };

    const sections = [];
    for (let r = 0; r < R; r++) {
        const own = custom ? t.or[r] : { s: r < H ? 'thead' : 'tbody', k: r < H ? 0 : 1, sa: {} };
        const last = sections.at(-1);
        const html = rowTag(r, Array.from({ length: C }, (_, c) => cellTag(r, c)).join(''));
        if (last && last.k === own.k) last.html += html;
        else sections.push({ s: own.s, k: own.k, sa: own.sa, html });
    }
    const attributes = custom ? { ...t.ot.a } : { class: 'table' };
    const columns = custom && t.ot.cols && t.ot.count === C ? t.ot.cols
        : !custom && sizesOf(t).length ? `<colgroup>${'<col>'.repeat(C)}</colgroup>` : '';
    return `<table${attributesOf(attributes)}>${captionHtml(t)}${columns}${
        sections.map(part => `<${part.s}${attributesOf(part.sa || {})}>${part.html}</${part.s}>`).join('')}</table>`;
}

/*
 * 編輯用資料放在 .backstageType：前台不顯示，發布與前台清洗都會整段移除。
 * 隱藏的格子保留成真正的 HTML，圖片與檔案才查得到使用紀錄。
 */
function backstageHtml(t) {
    const hidden = !!hiddenSummary(t);
    const options = t.opts.some(list => list.length);
    if (!hidden && !options) return '';
    const data = { v: 1, opts: t.opts };
    let table = '';
    if (hidden) {
        Object.assign(data, { xr: flags(t, 'r'), xc: flags(t, 'c'), m: t.m, w: ['full', 'tablet', 'phone'].map(device => sizeOf(t, device).w) });
        const shown = strip(t).q;
        table = `<table class="table"><tbody>${t.d.map((row, r) => `<tr>${row.map((html, c) => {
            const m = at(t, r, c);
            const covered = m && (m.r !== r || m.c !== c);
            // 合併範圍只要還有一格看得到，內容就在前台表格裡
            const visible = m
                ? shown.r.some(i => i >= m.r && i < m.r + m.h) && shown.c.some(i => i >= m.c && i < m.c + m.w)
                : shown.r.includes(r) && shown.c.includes(c);
            if (covered || visible) return '<td></td>';
            const source = t.look === 'custom' ? t.o[r][c] : null;
            return `<td${attributesOf({ ...(source?.a || {}), 'data-ct-tag': source?.n })}>${html}</td>`;
        }).join('')}</tr>`).join('')}</tbody></table>`;
    }
    // 內容可能被重複解碼，屬性值不能出現引號或角括號
    return `<div class="backstageType" hidden data-ct-editor="${encodeURIComponent(JSON.stringify(data)).replace(/'/g, '%27')}">${table}</div>`;
}

export function render(t) {
    const shown = strip(t);
    const mode = modeOf(shown);
    const backstage = backstageHtml(t);
    if (t.look === 'custom' && !mode && !backstage) {
        return { wrapped: false, html: tableHtml(shown, '', false) };
    }
    return {
        wrapped: true,
        classes: [rootClass, `${rootClass}--${t.look}`, ...(mode ? [`${rootClass}--${mode}`] : []),
            ...(mode === 'card' && t.head === 'left' ? [`${rootClass}--flip`] : [])],
        attributes: {
            'data-ct-head': t.head,
            'data-ct-rwd': t.rwd || 'none',
            ...(t.when ? { 'data-ct-when': t.when } : {}),
            ...(t.lb ? { 'data-ct-label': t.lb } : {}),
            ...(mode ? { 'data-ct-width': String(switchWidth(shown)) } : {}),
            ...(hiddenSummary(t) ? { 'data-ct-hidden': hiddenSummary(t) } : {})
        },
        style: styleOf(shown),
        html: tableHtml(shown, mode, true) + backstage
    };
}

/* ---------- 讀取 ---------- */
function cleanCell(cell) {
    const copy = cell.cloneNode(true);
    copy.querySelectorAll('script, style').forEach(node => node.remove());
    copy.querySelectorAll('*').forEach(node => [...node.attributes].forEach(({ name, value }) => {
        if (/^on/i.test(name) || (/^(href|src)$/i.test(name) && /^\s*javascript:/i.test(value))) node.removeAttribute(name);
    }));
    const only = copy.children.length === 1 && copy.firstElementChild;
    const inner = only && only.classList.contains('ct-v')
        && [...copy.childNodes].every(node => node === only || !node.textContent.trim()) ? only : copy;
    return inner.innerHTML.replace(/^\s+|\s+$/g, '').replace(/^(?:&nbsp;|<br\s*\/?>)$/i, '');
}
const layoutClass = /^ct-(?:sec|start|end|next|skip|alt|title|common|key|val|nw)$/;
const layoutAttributes = ['data-label', 'data-carry', 'data-ct-from', 'data-ct-tag'];
function readAttributes(element) {
    const attributes = {};
    for (const { name, value } of element.attributes) {
        if (/^on/i.test(name) || layoutAttributes.includes(name)) continue;
        attributes[name] = value;
    }
    if (attributes.class) {
        attributes.class = attributes.class.split(/\s+/).filter(name => name && !layoutClass.test(name)).join(' ');
        if (!attributes.class) delete attributes.class;
    }
    return attributes;
}

export function parseTable(root, style = {}) {
    const wrapper = root.classList.contains(rootClass) ? root : null;
    const table = wrapper ? wrapper.querySelector(':scope > table') : root;
    if (!table?.rows.length) return null;

    const rows = [...table.rows];
    const grid = rows.map(() => []);
    const cells = rows.map(() => []);
    const m = [];
    let columns = 0;
    rows.forEach((row, r) => {
        let c = 0;
        for (const cell of row.cells) {
            while (grid[r][c] !== undefined) c++;
            const w = Math.max(1, cell.colSpan || 1);
            const h = Math.min(rows.length - r, Math.max(1, cell.rowSpan || 1));
            const info = { n: cell.tagName.toLowerCase(), a: readAttributes(cell) };
            for (let i = 0; i < h; i++) for (let j = 0; j < w; j++) {
                grid[r + i][c + j] = i || j ? '' : cleanCell(cell);
                cells[r + i][c + j] = i || j ? { n: info.n, a: copyCell(info).a } : info;
            }
            if (w > 1 || h > 1) m.push({ r, c, h, w });
            c += w;
            columns = Math.max(columns, c);
        }
    });
    if (!columns) return null;
    // 有些列少了幾格，補成一樣的欄數
    grid.forEach((row, r) => {
        for (let c = 0; c < columns; c++) {
            row[c] ??= '';
            cells[r][c] ??= { n: 'td', a: {} };
        }
    });

    const topHead = !!table.tHead?.rows.length || (cells[0].every(cell => cell.n === 'th') && columns > 1);
    const leftHead = rows.length > 1 && cells.slice(topHead ? 1 : 0).every(row => row[0].n === 'th');
    // 舊表格常常沒有標示標題：第一列有空格、第一欄每格都有字，就是標題在左
    const guessLeft = !topHead && !leftHead && rows.length > 1 && columns > 1
        && cells.every(row => row.every(cell => cell.n === 'td'))
        && grid[0].slice(1).some((html, c) => !html && !m.some(item => item.r === 0 && c + 1 >= item.c && c + 1 < item.c + item.w))
        && grid.every(row => textOf(row[0]) && !isRich(row[0]));
    const head = topHead && leftHead ? 'both' : leftHead || guessLeft ? 'left' : 'top';
    const caption = table.caption?.cloneNode(true);
    const description = caption?.querySelector(':scope > .ct-desc');
    description?.remove();
    const cap = caption ? cleanCell(caption) : '';
    const sum = description ? cleanCell(description) : '';
    const look = wrapper ? looks.find(name => wrapper.classList.contains(`${rootClass}--${name}`)) || 'custom' : 'custom';
    const rwd = wrapper?.getAttribute('data-ct-rwd');
    const t = {
        d: grid, m, cap, sum, look,
        head: wrapper?.getAttribute('data-ct-head') || head,
        rwd: rwd === 'auto' || modes.includes(rwd) ? rwd : look === 'custom' ? '' : 'auto',
        when: widthByDevice[wrapper?.getAttribute('data-ct-when')] ? wrapper.getAttribute('data-ct-when') : '',
        lb: wrapper?.getAttribute('data-ct-label') === 'no' ? 'no' : '',
        opts: grid[0].map(() => []), dv: { tablet: null, phone: null }, dx: { tablet: {}, phone: {} }, xr: [], xc: [], x: {}
    };
    Object.assign(t, readSize(style, 'full', t.d[0].length));
    ['tablet', 'phone'].forEach(device => {
        if (Object.keys(style).some(name => name.startsWith(sizePrefix[device]) && /-(?:w\d+|tw|tm|tn)$/.test(name))) t.dv[device] = readSize(style, device, t.d[0].length);
    });
    for (const device of devices) {
        const own = {};
        for (const key of Object.keys(styleKeys)) {
            const value = String(style[deviceKey(key, device)] || '').trim();
            if (value) own[key] = value;
        }
        // 自動選的文字顏色不算客戶指定的顏色
        for (const k of ['h', 'c']) if (own[k + 'b'] && own[k + 'c'] === readable(own[k + 'b'])) delete own[k + 'c'];
        if (device === 'full') t.x = own; else t.dx[device] = own;
    }
    if (look === 'custom') {
        let sectionKey = 0;
        let section = null;
        t.o = cells;
        t.or = rows.map(row => {
            if (row.parentElement !== section) { section = row.parentElement; sectionKey++; }
            return {
                a: readAttributes(row),
                s: section === table ? 'tbody' : section.tagName.toLowerCase(),
                sa: section === table ? {} : readAttributes(section),
                k: sectionKey
            };
        });
        t.ot = {
            a: readAttributes(table),
            cols: [...table.children].filter(node => /^col(group)?$/i.test(node.tagName)).map(node => node.outerHTML).join(''),
            count: columns
        };
    }
    return restoreHidden(t, wrapper?.querySelector(':scope > .backstageType[data-ct-editor]'));
}

/* 把隱藏的列、欄放回原位；前台表格若在別處被改過大小，就以前台表格為準 */
function restoreHidden(t, element) {
    if (!element) return t;
    let data;
    try {
        data = JSON.parse(decodeURIComponent(element.getAttribute('data-ct-editor') || ''));
    } catch {
        return t;
    }
    const options = count => Array.from({ length: count }, (_, c) =>
        (Array.isArray(data.opts?.[c]) ? data.opts[c] : []).filter(value => typeof value === 'string'));
    const store = element.querySelector('table');
    if (!store || !Array.isArray(data.xr) || !Array.isArray(data.xc) || !Array.isArray(data.m)) {
        t.opts = options(t.d[0].length);
        return t;
    }
    const R = data.xr.length;
    const C = data.xc.length;
    const blank = (r, c) => ({ n: r < headRows(t) && t.o ? t.o[0][0].n : 'td', a: {} });
    const copy = clone(t);
    sizesOf(copy).forEach(size => { size.w = []; });
    const full = {
        ...copy, opts: options(C), xr: data.xr, xc: data.xc, m: data.m,
        d: Array.from({ length: R }, () => Array(C).fill(''))
    };
    const shown = strip(full).q;
    [full, full.dv.tablet, full.dv.phone].forEach((size, i) => {
        const list = data.w?.[i];
        if (size && Array.isArray(list) && list.length === C && list.every(value => value > 0)) setWidths(size, list);
    });
    if (store.rows.length !== R || shown.r.length !== t.d.length || shown.c.length !== t.d[0].length) return t;

    if (t.o) {
        full.o = full.d.map((row, r) => row.map((_, c) => blank(r, c)));
        full.or = full.d.map((_, r) => {
            const i = shown.r.indexOf(r);
            const near = Math.max(0, shown.r.findLastIndex(value => value <= r));
            return i >= 0 ? t.or[i] : { ...t.or[near], a: copyCell({ a: t.or[near].a }).a };
        });
    }
    [...store.rows].forEach((row, r) => [...row.cells].forEach((cell, c) => {
        if (c >= C) return;
        full.d[r][c] = cleanCell(cell);
        if (t.o) full.o[r][c] = { n: cell.getAttribute('data-ct-tag') || 'td', a: readAttributes(cell) };
    }));
    shown.r.forEach((r, i) => shown.c.forEach((c, j) => {
        const live = at(t, i, j);
        if (live && (live.r !== i || live.c !== j)) return;
        // 合併的左上角可能剛好被隱藏，內容要放回原本的左上角
        const origin = full.m.find(m => r >= m.r && r < m.r + m.h && c >= m.c && c < m.c + m.w) || { r, c };
        full.d[origin.r][origin.c] = t.d[i][j];
        if (t.o) full.o[origin.r][origin.c] = t.o[i][j];
    }));
    return full;
}
