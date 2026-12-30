/* 表格編輯視窗：一次編輯一個表格，按「完成」才寫回畫布 */
import {
    autoMode, at, canMove, clone, columnLabel, createTable, devices, escapeHtml, fill, headRows, insertColumn, insertRow, isHead, isHidden,
    isLocked, flags, looks, maxSizedColumns, merge, minColumnWidth, minTableWidth, modeOf, move, neededWidth, remove, ownSize, render, replaceContent, setWidths, sizeOf, strip, styleAt, textOfDevice, isShort, styleKeys, styleOf,
    switchWidth, textOf, textToHtml, valueAt, whyNot
} from './tableModel.js';
import { togetherHtml, usageHtml } from './sharedTablePicker.js';
import { ImportError, maxCells, openWorkbook, readClipboard } from './tableImport.js';

const colors = ['#1d2329', '#ffffff', '#c62828', '#e07b00', '#2e7d32', '#0b6bcb', '#2f4858', '#fff3c4'];
const heads = [['top', '標題在上'], ['left', '標題在左'], ['both', '上方和左側']];
const modeNames = { card: '卡片', scroll: '左右捲動', stack: '上下排列' };
const previewWidths = { phone: 360, tablet: 768, full: 1200 };
const deviceNames = { full: '電腦', tablet: '平板', phone: '手機' };
let openEditor = null;

const headIcon = kind => {
    let cells = '';
    for (let r = 0; r < 3; r++) for (let c = 0; c < 3; c++) {
        const on = (kind !== 'left' && !r) || (kind !== 'top' && !c);
        cells += `<rect x="${c * 15 + 1}" y="${r * 10 + 1}" width="13" height="8" fill="currentColor"${on ? '' : ' opacity=".3"'}/>`;
    }
    return `<svg viewBox="0 0 45 30" aria-hidden="true">${cells}</svg>`;
};

const icon = paths => `<svg viewBox="0 0 24 24" aria-hidden="true">${paths}</svg>`;
const tools = [
    ['add-row', '新增一筆', '<path d="M3 4h18v9H3zM3 8.5h18M9 4v9M12 16v6M9 19h6"/>'],
    ['add-column', '新增一欄', '<path d="M4 3v18h9V3zM8.5 3v18M4 9h9M16 12h6M19 9v6"/>'],
    ['merge', '合併儲存格', '<path d="M3 4h18v16H3zM5.5 12H10M8 9.5l2.5 2.5L8 14.5M18.5 12H14M16 9.5L13.5 12l2.5 2.5"/>'],
    ['split', '分割儲存格', '<path d="M3 4h18v16H3zM12 4v3M12 17v3M10 12H6M8 9.5L5.5 12 8 14.5M14 12h4M16 9.5l2.5 2.5-2.5 2.5"/>'],
    null,
    ['link', '連結', '<path d="M10 14a4 4 0 0 0 5.7 0l3.5-3.5a4 4 0 0 0-5.7-5.7L12 6.3M14 10a4 4 0 0 0-5.7 0l-3.5 3.5a4 4 0 0 0 5.7 5.7L12 17.7"/>'],
    ['image', '圖片', '<path d="M3 5h18v14H3zM3 16l5-5 4 4 3-3 6 5"/><circle cx="15.5" cy="9" r="1.2"/>'],
    ['import', '匯入 Excel', '<path d="M14 3H6v18h12V7zM14 3v4h4M9.5 11l5 6M14.5 11l-5 6"/>'],
    ['clear-cells', '清空儲存格', '<path d="M9 20h11M4.5 14.5L14 5l6 6-9 9H8.5zM9.5 9.5l6 6"/>'],
    ['clear', '清空表格', '<path d="M20 11V4H3v15h8M3 9h17M9 4v15M15 15l6 6M21 15l-6 6"/>'],
    null,
    ['undo', '復原', '<path d="M8 5L4 9l4 4M4 9h10a5 5 0 0 1 0 10H9"/>'],
    ['redo', '重做', '<path d="M16 5l4 4-4 4M20 9H10a5 5 0 0 0 0 10h5"/>']
];
const sharedTools = [
    ['save-as', '存成我的表格', '<path d="M20 10V4H3v15h8M3 9h17M9 4v15M17 13v8M14 18l3 3 3-3"/>'],
    ['switch', '換成我的表格', '<path d="M4 8h15M15.5 4.5L19 8l-3.5 3.5M20 16H5M8.5 12.5L5 16l3.5 3.5"/>'],
    ['detach', '改成獨立表格', '<path d="M9.5 14.5l-3 3a3.5 3.5 0 0 1-5-5l3-3M14.5 9.5l3-3a3.5 3.5 0 0 1 5 5l-3 3M8 4v3M4 8h3M16 20v-3M20 16h-3"/>']
];
const iconButton = ([name, label, paths]) =>
    `<button type="button" class="cte-icon" data-do="${name}" data-tip="${label}" aria-label="${label}">${icon(paths)}</button>`;

// 只用 div：後台的樣式會把畫布頁面上所有的 header、footer 隱藏
const shell = `
<div class="cte-window" role="dialog" aria-modal="true" aria-labelledby="cte-title" tabindex="-1">
    <div class="cte-head">
        <h2 id="cte-title">編輯表格</h2>
        ${iconButton(['usage', '使用位置', '<path d="M6 16V11a6 6 0 0 1 12 0v5l1.5 2h-15zM10 21h4"/>']).replace('data-do', 'hidden data-do')}
        ${iconButton(['help', '使用說明', '<circle cx="12" cy="12" r="9"/><path d="M9.5 9.5a2.5 2.5 0 1 1 3.5 2.3c-.7.3-1 .8-1 1.7M12 16.5v.5"/>'])}
        ${iconButton(['cancel', '關閉', '<path d="M6 6l12 12M18 6L6 18"/>'])}
    </div>
    <div class="cte-tools">
        <div class="cte-edit-tools" role="toolbar" aria-label="表格工具">${
            tools.map(item => item ? iconButton(item) : '<i class="cte-line"></i>').join('')}<div class="cte-shared-tools" data-role="shared-tools" hidden><i class="cte-line"></i>${sharedTools.map(iconButton).join('')}</div></div>
        <div class="cte-devices" data-role="devices" role="group" aria-label="裝置">${
            [['full', '<path d="M3 4h18v12H3zM9 20h6M12 16v4"/>'], ['tablet', '<path d="M5 3h14v18H5zM11 18h2"/>'], ['phone', '<path d="M7 3h10v18H7zM11 18h2"/>']].map(([name, paths]) =>
                `<button type="button" class="cte-icon" data-device="${name}" data-tip="${deviceNames[name]}" aria-label="${deviceNames[name]}">${icon(paths)}</button>`).join('')}</div>
        <div class="cte-sizes" data-role="sizes" hidden>
            <label>試不同寬度 <input type="range" min="280" max="1200" step="10" data-role="width"></label>
            <span data-role="width-text"></span>
        </div>
    </div>
    <div class="cte-body">
        <div class="cte-main">
            <div data-role="editing">
                <p class="cte-hint" data-role="device-note" hidden></p>
                <table class="table cte-grid" data-role="grid"></table>
                <button type="button" class="cte-more" data-do="add-row">＋ 新增一筆</button>
            </div>
            <div data-role="preview" hidden>
                <p class="cte-hint" data-role="status" role="status"></p>
                <div data-role="frame-box"><iframe class="cte-frame" title="表格預覽" data-role="frame"></iframe></div>
            </div>
        </div>
        <div class="cte-side" data-role="side" role="region" aria-label="表格設定"></div>
    </div>
    <div class="cte-foot">
        <button type="button" data-do="cancel">取消</button>
        <span class="cte-space"></span>
        <button type="button" class="cte-primary" data-do="save" hidden>儲存</button>
        <button type="button" class="cte-primary" data-do="done">完成</button>
    </div>
</div>`;
const helpHtml = `<h3>使用說明</h3><dl class="cte-help">
    <dt>從 Excel 帶入</dt><dd>在 Excel 複製，回到這裡按 Ctrl + V，或按「匯入 Excel」。</dd>
    <dt>刪除圖片</dt><dd>點圖片，再選「移除圖片」。</dd>
    <dt>合併儲存格</dt><dd>按住滑鼠拖曳選取多格，再按「合併儲存格」。</dd>
    <dt>移動、隱藏、刪除</dt><dd>點最上面的「欄 1」或左邊的列號。拖曳可以換位置。</dd>
    <dt>調整欄寬</dt><dd>拖曳欄與欄之間的線，或點「欄 1」輸入 %。</dd>
    <dt>不同裝置</dt><dd>先按右上方的電腦、平板或手機，寬度、文字與顏色就只影響那個裝置。</dd>
    <dt>換行</dt><dd>Shift + Enter。只按 Enter 會到下一列。</dd></dl>
    <div class="cte-row"><button type="button" class="cte-primary" data-pick="ok">知道了</button></div>`;

/* 視窗關閉後的提醒，顯示在畫面下方。表格只先放進畫布，頁面要另外儲存 */
const clearNotice = () => document.querySelector('.cte-toast.is-page')?.remove();
export function notify(message) {
    clearNotice();
    const element = document.createElement('div');
    element.className = 'cte-toast is-page';
    element.setAttribute('role', 'status');
    element.textContent = message;
    document.body.append(element);
    setTimeout(() => element.remove(), 6000);
}

/*
 * shared：編輯「我的表格」。在頁面上時一樣按「完成」，由畫布的儲存、發布一起處理；有 save 時（從清單編輯、新增）直接儲存
 * saveAs：把一般表格存一份到「我的表格」；存好後頁面上的表格就共用這一份，也可以改選已有的表格
 */
export function openTableEditor(editor, source, { onDone, onCancel, shared, saveAs } = {}) {
    openEditor?.();
    clearNotice();

    let t = clone(source);
    const hasOriginal = !!t.o;
    const past = [];
    const future = [];
    let selection = null;
    let dragging = false;
    let typing = null;
    let tab = 'look';
    let textPart = 'h';
    let device = 'full';
    let size = previewWidths.full;
    let menu = null;
    let handle = null;
    let toastTimer = 0;

    const overlay = document.createElement('div');
    overlay.className = 'cte-overlay';
    overlay.innerHTML = shell;
    const $ = role => overlay.querySelector(`[data-role="${role}"]`);
    const button = name => overlay.querySelector(`.cte-edit-tools [data-do="${name}"]`);
    const panel = overlay.querySelector('.cte-window');
    const grid = $('grid');
    const side = $('side');
    const frame = $('frame');
    const previousFocus = document.activeElement;

    /* ---------- 共用 ---------- */
    const push = () => { past.push(clone(t)); if (past.length > 100) past.shift(); future.length = 0; };
    const toast = (message, time = Math.max(2600, message.length * 130)) => {
        overlay.querySelector('.cte-toast')?.remove();
        const element = document.createElement('div');
        element.className = 'cte-toast';
        element.setAttribute('role', 'status');
        element.textContent = message;
        panel.append(element);
        clearTimeout(toastTimer);
        toastTimer = setTimeout(() => element.remove(), time);
    };
    const close = () => {
        openEditor = null;
        clearTimeout(toastTimer);
        editor.off('modal:close', restoreFromAssets);
        document.removeEventListener('selectionchange', rememberRange);
        resize.disconnect();
        overlay.remove();
        previousFocus?.focus?.();
    };
    const ask = (html, onPick) => {
        const box = document.createElement('div');
        box.className = 'cte-ask';
        box.innerHTML = `<div role="alertdialog" aria-modal="true">${html}</div>`;
        box.addEventListener('click', event => {
            const key = event.target.closest('[data-pick]')?.dataset.pick;
            if (key && onPick(key, box) !== false) box.remove();
        });
        panel.append(box);
        box.querySelector('input, select, textarea, .cte-primary, button')?.focus();
    };
    const cancel = () => {
        const discard = () => { close(); onCancel?.(); };
        if (!past.length) return discard();
        ask(`<h3>放棄剛才的修改？</h3><div class="cte-row"><button type="button" data-pick="no">取消</button>
            <button type="button" class="cte-primary" data-pick="yes">放棄</button></div>`,
        key => { if (key === 'yes') discard(); });
    };

    /* ---------- 選取 ---------- */
    const bounds = () => {
        if (!selection) return null;
        let r1 = Math.min(selection.a[0], selection.b[0]);
        let r2 = Math.max(selection.a[0], selection.b[0]);
        let c1 = Math.min(selection.a[1], selection.b[1]);
        let c2 = Math.max(selection.a[1], selection.b[1]);
        for (let changed = true; changed;) {
            changed = false;
            for (const m of t.m) {
                if (m.r > r2 || m.r + m.h <= r1 || m.c > c2 || m.c + m.w <= c1) continue;
                const next = [Math.min(r1, m.r), Math.max(r2, m.r + m.h - 1), Math.min(c1, m.c), Math.max(c2, m.c + m.w - 1)];
                if (String(next) !== String([r1, r2, c1, c2])) { [r1, r2, c1, c2] = next; changed = true; }
            }
        }
        return { r1, r2, c1, c2 };
    };
    const inside = (q, m) => m.r >= q.r1 && m.r <= q.r2 && m.c >= q.c1 && m.c <= q.c2;
    const filledCells = q => t.d.flatMap((row, r) => row.map((html, c) => [r, c, html]))
        .filter(([r, c, html]) => html && inside(q, { r, c }));
    const paint = () => {
        const q = bounds();
        const many = !!q && (q.r1 !== q.r2 || q.c1 !== q.c2);
        grid.querySelectorAll('.cte-cell').forEach(cell => cell.classList.toggle('is-selected', many
            && inside(q, { r: +cell.dataset.r, c: +cell.dataset.c })));
        grid.querySelectorAll('.cte-handle').forEach(handle => handle.classList.toggle('is-active', !!q && (handle.dataset.row
            ? +handle.dataset.row >= q.r1 && +handle.dataset.row <= q.r2
            : +handle.dataset.column >= q.c1 && +handle.dataset.column <= q.c2)));
        const merged = q ? t.m.filter(m => inside(q, m)) : [];
        const whole = merged.some(m => m.r === q.r1 && m.c === q.c1 && m.h === q.r2 - q.r1 + 1 && m.w === q.c2 - q.c1 + 1);
        button('merge').disabled = !many || whole;
        button('split').disabled = !merged.length;
        button('link').disabled = !q || many;
        button('image').disabled = !q || many;
        button('clear-cells').disabled = !q || !filledCells(q).length;
        button('clear').disabled = isBlank() && !t.m.length && !t.cap && !t.sum && JSON.stringify(t.d) === JSON.stringify(blankCells());
        button('undo').disabled = !past.length;
        button('redo').disabled = !future.length;
    };
    const cellBox = (r, c) => {
        const m = at(t, r, c);
        return grid.querySelector(`.cte-cell[data-r="${m ? m.r : r}"][data-c="${m ? m.c : c}"] .cte-input`);
    };
    const focusCell = (r, c) => {
        const element = cellBox(r, c);
        if (!element) return;
        element.focus();
        const range = getSelection();
        range.selectAllChildren(element);
        range.collapseToEnd();
    };

    /* ---------- 編輯格 ---------- */
    const isPale = color => /^#[0-9a-f]{6}$/i.test(color || '') && [1, 3, 5].every(i => parseInt(color.slice(i, i + 2), 16) > 215);
    const allHidden = (kind, start, length = 1) => Array.from({ length }, (_, i) => isHidden(t, kind, start + i)).every(Boolean);
    const drawGrid = () => {
        closeMenu();
        const C = t.d[0].length;
        const H = headRows(t);
        const mark = (kind, i) => isHidden(t, kind, i) ? '<em>前台隱藏</em>' : '';
        const headCell = (r, c) => t.look === 'custom' ? t.o[r][c].n === 'th' : isHead(t, r, c);
        const canSize = c => t.look !== 'custom' && C <= maxSizedColumns && c < C - 1;
        grid.innerHTML = `<colgroup>${'<col>'.repeat(C + 1)}</colgroup><tbody><tr><td class="cte-corner"></td>${t.d[0].map((_, c) =>
            `<td><button type="button" class="cte-handle" draggable="true" data-column="${c}" aria-label="第 ${c + 1} 欄選項">⋮ 欄 ${c + 1}<small></small>${mark('c', c)}</button>${canSize(c) ? `<span class="cte-resize" data-resize="${c}"></span>` : ''}</td>`).join('')}</tr>${
            t.d.map((row, r) => `<tr${r >= H && (r - H) % 2 ? ' class="is-alt"' : ''}><td class="cte-corner"><button type="button" class="cte-handle" draggable="true" data-row="${r}" aria-label="第 ${r + 1} 列選項">⋮ ${r + 1}${mark('r', r)}</button></td>${
                Array.from({ length: C }, (_, c) => {
                    const m = at(t, r, c);
                    if (m && (m.r !== r || m.c !== c)) return '';
                    const classes = ['cte-cell', headCell(r, c) ? 'is-head' : '', t.look !== 'custom' && isShort(t, r, c) ? 'is-short' : '',
                        allHidden('r', r, m?.h) || allHidden('c', c, m?.w) ? 'is-hidden' : ''].filter(Boolean).join(' ');
                    return `<td class="${classes}" data-r="${r}" data-c="${c}"${m ? ` rowspan="${m.h}" colspan="${m.w}"` : ''}>` +
                        `<div class="cte-input${row[c] ? '' : ' is-blank'}" contenteditable="true" role="textbox" aria-multiline="true" aria-label="第 ${r + 1} 列第 ${c + 1} 欄">${row[c]}</div></td>`;
                }).join('')}</tr>`).join('')}</tbody>`;
        grid.dataset.look = t.look;
        // 前台沒有直線或線條太淺時，編輯格仍畫虛線，看得出每一格的範圍
        grid.classList.toggle('is-guided', ['stripe', 'plain'].includes(t.look) || isPale(styleAt(t, device).bc));
        grid.removeAttribute('style');
        Object.entries(styleOf({ ...t, x: styleAt(t, device), dx: null })).forEach(([name, value]) => grid.style.setProperty(name, value));
        drawSide();
        paint();
    };
    /* ---------- 欄寬 ---------- */
    const cornerWidth = 62;
    const now = () => sizeOf(t, device);
    const isSized = () => t.look !== 'custom' && now().w.length > 0;
    const roomWidth = () => Math.min($('editing').clientWidth - cornerWidth, device === 'full' ? Infinity : previewWidths[device]);
    // 這個裝置放不下時會改成卡片等排法，寬度設定不會用到
    const switched = () => {
        const shown = strip(t);
        const mode = device !== 'full' && t.look !== 'custom' && modeOf(shown);
        return mode && previewWidths[device] < switchWidth(shown) ? modeNames[mode] : '';
    };
    // 照前台的比例顯示；0 是依內容
    const gridWidth = () => {
        const room = roomWidth();
        if (room <= 0) return 0;
        const { tw, w } = now();
        if (t.look === 'custom' || (tw === 'auto' && !isSized())) return 0;
        const width = !tw ? room : tw === 'auto' ? Math.min(room, neededWidth(t))
            : tw.endsWith('px') ? Math.min(room, parseFloat(tw))
            : Math.max(room * parseFloat(tw) / 100, Math.min(room, neededWidth(t)));
        return isSized() ? Math.max(width, (device === 'full' ? 70 : 30) / Math.min(...w) * 100) : width;
    };
    const sizeGrid = () => {
        const on = isSized();
        const total = gridWidth();
        const { tw, ta, w } = now();
        grid.classList.toggle('is-small', device !== 'full');
        grid.classList.toggle('is-sized', on);
        grid.classList.toggle('is-wide', total > 0);
        grid.style.width = total ? `${total + cornerWidth}px` : '';
        const space = roomWidth() + cornerWidth - grid.offsetWidth;
        grid.style.marginLeft = t.look !== 'custom' && tw && ta && space > 0
            ? `${ta === 'center' ? space / 2 : space}px` : '';
        [...grid.querySelectorAll('col')].forEach((col, i) => {
            col.style.width = !on ? (total && !i ? `${cornerWidth}px` : '') : i ? `${total * w[i - 1] / 100}px` : `${cornerWidth}px`;
        });
        grid.querySelectorAll('[data-column] small').forEach((element, c) => { element.textContent = on ? ` ${Math.round(w[c])}%` : ''; });
    };
    // 從自動改成指定時，先照目前看到的比例
    const currentWidths = () => isSized() ? [...now().w]
        : [...grid.querySelectorAll('[data-column]')].map(element => element.closest('td').offsetWidth);
    const askWidth = column => {
        const next = { w: [] };
        setWidths(next, currentWidths());
        ask(`<h3>欄 ${column + 1} 的寬度</h3>
            <label class="cte-percent"><input type="number" class="cte-text" min="${minColumnWidth}" max="90" step="1" value="${Math.round(next.w[column])}" aria-label="寬度"> %</label>
            <p class="cte-hint">其他欄會依比例調整。</p>
            <div class="cte-row"><button type="button" data-pick="no">取消</button>
            <button type="button" class="cte-primary" data-pick="yes">儲存</button></div>`,
        (key, box) => {
            if (key === 'no') return;
            const value = +box.querySelector('input').value;
            const others = t.d[0].length - 1;
            const most = Math.min(90, 100 - others * minColumnWidth);
            if (!(value >= minColumnWidth && value <= most)) { toast(`請輸入 ${minColumnWidth} 到 ${most}`); return false; }
            // 太窄的欄固定在下限，其餘依比例分配
            const small = new Set();
            const share = c => {
                const free = next.w.reduce((sum, width, i) => i === column || small.has(i) ? sum : sum + width, 0);
                return next.w[c] / free * (100 - value - small.size * minColumnWidth);
            };
            for (let found = true; found;) {
                found = false;
                next.w.forEach((_, c) => {
                    if (c !== column && !small.has(c) && share(c) < minColumnWidth) { small.add(c); found = true; }
                });
            }
            change(() => setWidths(ownSize(t, device), next.w.map((_, c) => c === column ? value : small.has(c) ? minColumnWidth : share(c))));
        });
    };
    let sizing = null;
    grid.addEventListener('pointerdown', event => {
        const c = event.target.dataset?.resize;
        if (c == null || event.button) return;
        event.preventDefault();
        closeMenu();
        sizing = { c: +c, x: event.clientX, from: null };
        // 滑鼠拖出視窗外也能繼續、也收得到放開
        overlay.setPointerCapture?.(event.pointerId);
    });
    overlay.addEventListener('pointermove', event => {
        if (!sizing) return;
        if (!event.buttons) return endSizing();
        const moved = event.clientX - sizing.x;
        const { c } = sizing;
        if (!sizing.from) {
            if (Math.abs(moved) < 3) return;
            const widths = currentWidths();
            push();
            sizing.size = ownSize(t, device);
            setWidths(sizing.size, widths);
            sizing.from = [...sizing.size.w];
            sizing.total = gridWidth();
            overlay.classList.add('is-sizing');
        }
        const pair = sizing.from[c] + sizing.from[c + 1];
        const low = Math.min(minColumnWidth, pair / 2);
        const left = Math.max(low, Math.min(pair - low, Math.round(sizing.from[c] + moved / sizing.total * 100)));
        sizing.size.w[c] = Math.round(left * 10) / 10;
        sizing.size.w[c + 1] = Math.round((pair - left) * 10) / 10;
        sizeGrid();
    });
    const endSizing = () => {
        if (!sizing) return;
        const { from } = sizing;
        sizing = null;
        overlay.classList.remove('is-sizing');
        if (from) { drawSide(); paint(); }
    };
    overlay.addEventListener('pointerup', endSizing);
    overlay.addEventListener('pointercancel', endSizing);

    const change = action => { push(); action(); selection = null; drawGrid(); };
    const setHidden = (kind, i) => {
        const unit = kind === 'r' ? '列' : '欄';
        if (isLocked(t, kind, i)) return toast('標題不能隱藏');
        const list = flags(t, kind);
        const others = list.filter((_, j) => j !== i && !isHidden(t, kind, j) && (kind === 'c' || j >= headRows(t)));
        if (!list[i] && !others.length) return toast(`至少要留一${unit}`);
        change(() => { flags(t, kind)[i] = list[i] ? 0 : 1; });
    };
    const moveTo = (kind, from, to) => {
        if (from === to || to < 0 || to >= (kind === 'r' ? t.d.length : t.d[0].length)) return;
        if (!canMove(t, kind, from, to)) return toast('有合併的儲存格，請先分割再移動');
        change(() => move(t, kind, from, to));
    };
    const addRow = () => {
        change(() => insertRow(t, t.d.length));
        focusCell(t.d.length - 1, 0);
    };

    /* ---------- 設定 ---------- */
    const choices = (name, list, current, extra = () => '') => `<div class="cte-choices" data-count="${list.length}">${list.map(([value, label, icon]) =>
        `<button type="button" data-set="${name}" data-value="${value}" aria-pressed="${current === value}"${extra(value)}>${icon || ''}${label}</button>`).join('')}</div>`;
    const colorRow = (name, label) => {
        const value = styleAt(t, device)[name] || '';
        const isOwn = !!textOfDevice(t, device)[name];
        const own = value && !colors.includes(value);
        return `<div class="cte-label"><h4>${label}</h4><button type="button" data-style="${name}" data-value="" aria-pressed="${!isOwn}">${device === 'full' ? '預設' : `和${largerName()}相同`}</button></div>
            <div class="cte-colors">${colors.map(color => `<button type="button" data-style="${name}" data-value="${color}" data-color="${color}" aria-label="${label} ${color}" aria-pressed="${value === color}"></button>`).join('')}
            <input type="color" data-color-input="${name}" class="${own ? 'is-on' : ''}" value="${own ? value : '#888888'}" aria-label="自選${label}" title="自選顏色"></div>`;
    };
    const styleChoices = (name, list) => `<div class="cte-choices" data-count="${list.length}" data-row="1">${list.map(([value, label]) =>
        `<button type="button" data-style="${name}" data-value="${value}" aria-pressed="${(styleAt(t, device)[name] || defaults[name]) === (value || defaults[name])}">${label}</button>`).join('')}</div>`;
    // 沒有另外設定時沿用較大的裝置
    const larger = () => devices[devices.indexOf(device) - 1];
    const largerName = () => deviceNames[larger()];
    const ownStyle = () => device === 'full' ? t.x : t.dx[device];
    const defaults = { hs: '1rem', cs: '1rem', hw: '700', cw: '400', ha: 'left', ca: 'left' };
    const sizePanel = () => {
        const { tw, ta, w } = now();
        const own = ['', 'auto'].includes(tw) ? null : [String(parseFloat(tw)), tw.endsWith('px') ? 'px' : '%'];
        return `<h3>表格總寬度</h3>${choices('tw', [['', '滿版'], ['auto', '依內容'], ['custom', '自訂']], own ? 'custom' : tw)}${
            own ? `<div class="cte-percent"><input type="number" class="cte-text" data-width-input="1" step="1" value="${own[0]}" aria-label="表格總寬度">
                <span class="cte-unit">${['%', 'px'].map(unit => `<button type="button" data-unit="${unit}" aria-pressed="${own[1] === unit}">${unit}</button>`).join('')}</span></div>` : ''}${
            tw ? `<h4>位置</h4>${choices('ta', [['', '靠左'], ['center', '置中'], ['right', '靠右']], ta)}` : ''}${
            t.d[0].length > 1 && t.d[0].length <= maxSizedColumns ? `<h3>欄寬</h3>${choices('widths', [['auto', '自動'], ['even', '平均']],
                !w.length ? 'auto' : Math.max(...w) - Math.min(...w) < .5 ? 'even' : '')}
            <p class="cte-hint">拖曳欄與欄之間的線可以調整。</p>` : ''}`;
    };
    const devicePanel = () => {
        const name = deviceNames[device];
        const other = switched();
        if (t.look === 'custom') return '<p class="cte-note">「自訂」沿用原本的寬度。要分裝置設定，請先切回電腦，選其他外觀。</p>';
        if (other) return `<p class="cte-note"><b>${name}會改成${other}</b>寬度固定滿版，不用另外設定。效果請看「寬度不夠時」。</p>${colorRow('bc', '線條顏色')}`;
        return `<p class="cte-note">${t.dv[device] ? `只影響${name}。` : device === 'tablet' ? '目前和電腦相同，修改後只影響平板。' : '目前是手機的預設值，修改後只影響手機。'}</p>
            ${sizePanel()}
            ${t.dv[device] ? `<p class="cte-reset"><button type="button" data-do="reset-size">${device === 'tablet' ? '寬度改回和電腦相同' : '寬度恢復預設'}</button></p>` : ''}
            ${colorRow('bc', '線條顏色')}
            <p class="cte-hint">外觀、標題位置和文字內容，所有裝置都相同。</p>`;
    };
    const lookPanel = () => {
        if (device !== 'full') return devicePanel();
        const list = [['line', '框線'], ['stripe', '斑馬紋'], ['plain', '簡潔']];
        if (hasOriginal) list.unshift(['custom', '自訂']);
        return `<h3>外觀</h3>${choices('look', list, t.look)}
            ${t.look === 'custom' ? '<p class="cte-note">沿用原本的樣式。選其他外觀會換成新樣式。</p>'
            : `${sizePanel()}
                <h3>標題位置</h3>${choices('head', heads.map(([value, label]) => [value, label, headIcon(value)]), t.head)}${colorRow('bc', '線條顏色')}`}
            <h3>表格標題</h3><input type="text" class="cte-text" data-caption="cap" aria-label="表格標題" maxlength="200" value="${escapeHtml(textOf(t.cap))}" placeholder="例如：各地區運費">
            <h3>表格描述</h3><textarea rows="3" data-caption="sum" aria-label="表格描述" maxlength="500" placeholder="例如：依地區列出常溫和冷藏的運費">${escapeHtml(textOf(t.sum))}</textarea>
            <p class="cte-hint">顯示在表格上方，也會讀給使用報讀軟體的人聽。內容複雜或有合併時建議填寫描述。</p>`;
    };
    const textPanel = () => {
        if (t.look === 'custom') return '<p class="cte-note">「自訂」沿用原本的文字與顏色。要在這裡調整，請先到「版面」選其他外觀。</p>';
        const k = textPart;
        return `${device === 'full' ? '' : `<p class="cte-note">修改後只影響${deviceNames[device]}。</p><br>`}${`<div class="cte-choices" data-count="2">${[['h', '標題'], ['c', '內容']].map(([value, label]) =>
            `<button type="button" data-part="${value}" aria-pressed="${k === value}">${label}</button>`).join('')}</div>`}
            <h4>文字大小</h4>${styleChoices(k + 's', [['.875rem', '小'], ['', '一般'], ['1.125rem', '大'], ['1.375rem', '特大']])}
            ${colorRow(k + 'c', '文字顏色')}${colorRow(k + 'b', '背景顏色')}
            <h4>粗細</h4>${styleChoices(k + 'w', k === 'h' ? [['', '粗體'], ['400', '一般']] : [['', '一般'], ['700', '粗體']])}
            <h4>對齊</h4>${styleChoices(k + 'a', [['', '靠左'], ['center', '置中'], ['right', '靠右']])}
            <p class="cte-reset"><button type="button" data-do="reset-style">${device === 'full' ? '恢復預設' : `改回和${largerName()}相同`}</button></p>`;
    };
    const narrowPanel = () => {
        const shown = strip(t);
        const reasons = {};
        for (const mode of ['card', 'stack']) {
            const reason = whyNot(shown, mode);
            if (reason) (reasons[reason] ??= []).push(modeNames[mode]);
        }
        const list = [['auto', '自動'], ['card', '卡片'], ['scroll', '左右捲動'], ['stack', '上下排列']];
        if (t.look === 'custom') list.unshift(['', '維持原樣']);
        const mode = modeOf(shown);
        const needed = neededWidth(shown);
        const fits = needed <= previewWidths.phone;
        // 手機也放得下時永遠不會改變，選了也看不到效果
        const never = !!mode && !t.when && fits;
        // 手機放得下就不需要捲動，選了也沒有變化
        if (fits && !never) (reasons['手機放得下，不需要捲動'] = [modeNames.scroll]);
        const usable = ['card', 'stack'].filter(value => !whyNot(shown, value)).map(value => modeNames[value]);
        const blocked = value => (never && modeNames[value]) || (fits && value === 'scroll') || whyNot(shown, value);
        const canTurn = !never && t.head === 'top' && usable.length < 2 && autoMode({ ...shown, head: 'left' }) !== 'scroll';
        // 只有指定會用到欄名的排法時才需要選
        const hasLabel = !never && mode === t.rwd && t.head !== 'left' && ['card', 'stack'].includes(mode) && textOf(valueAt(shown, 0, 0));
        const note = never ? (usable.length ? `想改成${usable.join('或')}，請把上面改成「手機」。` : '')
            : t.rwd === 'auto' ? `自動選用：${modeNames[autoMode(shown)]}。`
            : t.rwd && whyNot(shown, t.rwd) ? `目前改用${modeNames[mode]}。` : '';
        return `${mode ? `<h3>什麼時候改</h3>${choices('when', [['', '放不下時'], ['phone', '手機'], ['tablet', '平板和手機']], t.when)}
            ${t.when ? '' : `<p class="cte-hint">${never ? `這個表格只需要 ${needed} px，手機也放得下，不會改變。` : `寬度小於 ${needed} px 時會改變。`}</p>`}` : ''}
            <h3>改成怎麼顯示</h3>${choices('rwd', list, t.rwd, value => blocked(value) ? ' disabled' : '')}
            ${note ? `<p class="cte-hint">${note}</p>` : ''}
            ${never ? '' : Object.entries(reasons).map(([reason, names]) => `<p class="cte-note"><b>不能用${names.join('、')}</b>${escapeHtml(reason)}。</p>`).join('')}
            ${canTurn ? '<p class="cte-turn"><button type="button" data-set="head" data-value="left">標題其實在左邊，改成標題在左</button></p>' : ''}
            ${hasLabel ? `<h3>第一欄的欄名</h3>${choices('lb', [['', '顯示'], ['no', '不顯示']], t.lb)}` : ''}`;
    };
    const drawSide = () => {
        const active = side.contains(document.activeElement) ? { ...document.activeElement.dataset } : null;
        const top = side.scrollTop;
        side.innerHTML = `<div class="cte-tabs">${[['look', '版面'], ['text', '文字與顏色'], ['narrow', '寬度不夠時']].map(([value, label]) =>
            `<button type="button" data-tab="${value}" aria-pressed="${tab === value}">${label}</button>`).join('')}</div>${
            tab === 'look' ? lookPanel() : tab === 'text' ? textPanel() : narrowPanel()}`;
        side.querySelectorAll('[data-color]').forEach(element => { element.style.backgroundColor = element.dataset.color; });
        side.scrollTop = top;
        if (active && Object.keys(active).length) {
            [...side.querySelectorAll('button, input, textarea')].find(element =>
                Object.entries(active).every(([key, value]) => element.dataset[key] === value))?.focus();
        }
        drawPreview();
    };

    /* ---------- 預覽：用畫布的樣式，看到的和前台一樣 ---------- */
    let frameReady = false;
    const prepareFrame = () => {
        if (frameReady) return;
        frameReady = true;
        const target = frame.contentDocument;
        const canvas = editor.Canvas?.getDocument?.();
        canvas?.querySelectorAll('link[rel~="stylesheet"], style').forEach(node => target.head.append(target.importNode(node, true)));
        const own = target.createElement('style');
        own.textContent = 'html,body{height:auto!important;min-height:0!important;overflow:visible!important}body{margin:0!important;padding:12px!important;background:#fff}';
        target.head.append(own);
        // gjs-dashed 是畫布顯示框線用的，會把每個 div 撐高，前台沒有
        target.body.className = canvas?.body?.className || '';
        target.body.classList.remove('gjs-dashed');
        const observer = new (frame.contentWindow.ResizeObserver || ResizeObserver)(() => fitFrame());
        observer.observe(target.body);
        target.addEventListener('click', event => { if (event.target.closest?.('a, button')) event.preventDefault(); });
    };
    const fitFrame = () => {
        const height = Math.min(4000, Math.max(80, frame.contentDocument.body.scrollHeight)) + 4;
        const scale = Math.min(1, $('preview').clientWidth / frame.offsetWidth);
        frame.style.height = `${height}px`;
        frame.style.transform = scale < 1 ? `scale(${scale})` : '';
        $('frame-box').style.height = `${height * scale}px`;
    };
    const drawPreview = () => {
        const on = tab === 'narrow';
        $('editing').hidden = on;
        $('preview').hidden = !on;
        overlay.querySelector('.cte-edit-tools').hidden = on;
        $('sizes').hidden = !on;
        overlay.querySelectorAll('[data-device]').forEach(element => element.setAttribute('aria-pressed', String(element.dataset.device === device)));
        const other = switched();
        $('device-note').hidden = device === 'full';
        $('device-note').textContent = `${deviceNames[device]}寬度 ${previewWidths[device]} px${other ? `，會改成${other}` : ''}`;
        // 編輯格剛才隱藏時量不到寬度，顯示後要重算
        if (!on) return sizeGrid();
        closeMenu();
        prepareFrame();
        const width = size;
        $('width').value = width;
        $('width-text').textContent = `${width} px`;
        // 用真正的寬度排版再縮小，前台依螢幕寬度的設定才會正確
        frame.style.width = `${width + 28}px`;
        fitFrame();
        const shown = strip(t);
        const mode = modeOf(shown);
        const narrow = !!mode && width < switchWidth(shown);
        $('status').textContent = narrow ? '寬度不夠，已改變顯示方式' : mode ? '寬度足夠，正常顯示' : '維持原樣';
        const output = render(t);
        const root = frame.contentDocument.createElement('div');
        if (output.wrapped) {
            root.className = output.classes.join(' ');
            Object.entries(output.attributes).forEach(([name, value]) => root.setAttribute(name, value));
            Object.entries(output.style).forEach(([name, value]) => root.style.setProperty(name, value));
            root.removeAttribute('data-ct-hidden');
            root.classList.toggle('is-narrow', narrow);
        }
        root.innerHTML = output.html;
        root.querySelectorAll('.backstageType').forEach(node => node.remove());
        frame.contentDocument.body.replaceChildren(root);
    };

    /* ---------- 選單 ---------- */
    function closeMenu() {
        menu?.element.remove();
        menu = null;
    }
    const showMenu = (anchor, items, onPick, isCell = false) => {
        closeMenu();
        const element = document.createElement('div');
        element.className = 'cte-menu';
        element.innerHTML = items;
        panel.append(element);
        const box = anchor.getBoundingClientRect();
        const area = panel.getBoundingClientRect();
        // 選單不能超出視窗：下面放不下就往上展開，都放不下時選比較寬的一邊並捲動
        const below = Math.min(area.bottom, innerHeight) - box.bottom - 11;
        const above = box.top - Math.max(area.top, 0) - 11;
        const up = element.offsetHeight > below && above > below;
        element.style.maxHeight = `${Math.min(360, Math.max(80, up ? above : below))}px`;
        element.style.left = `${Math.max(4, Math.min(box.left - area.left, area.width - element.offsetWidth - 8))}px`;
        element.style.top = `${(up ? box.top - element.offsetHeight - 3 : box.bottom + 3) - area.top}px`;
        element.addEventListener('pointerdown', event => event.preventDefault());
        element.addEventListener('click', event => {
            const key = event.target.closest('[data-pick]')?.dataset.pick;
            if (key != null) onPick(key);
        });
        element.addEventListener('keydown', event => {
            const list = [...element.querySelectorAll('button')];
            const i = list.indexOf(document.activeElement);
            if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
                event.preventDefault();
                list[(i + (event.key === 'ArrowDown' ? 1 : -1) + list.length) % list.length].focus();
            } else if (event.key === 'Escape') {
                event.preventDefault();
                event.stopPropagation();
                closeMenu();
                anchor.focus();
            }
        });
        menu = { element, isCell };
    };
    const usedValues = column => [...new Set(t.d
        .map((row, r) => t.look !== 'custom' && isHead(t, r, column) || r < headRows(t) ? '' : textOf(row[column]))
        .filter(value => value && value.length <= 60))];
    const showOptions = (element, [r, c], query) => {
        const common = t.opts[c].filter(value => value.includes(query));
        const current = textOf(t.d[r][c]);
        const used = isHead(t, r, c) ? [] : usedValues(c)
            .filter(value => !t.opts[c].includes(value) && value.includes(query) && value !== current).slice(0, 8);
        const values = [...common, ...used];
        if (!values.length || (values.length === 1 && values[0] === query)) return closeMenu();
        const item = (value, i) => `<button type="button" data-pick="${i}">${escapeHtml(value)}</button>`;
        showMenu(element, `${common.length ? `<small>常用選項</small>${common.map(item).join('')}` : ''}${
            used.length ? `<small>這欄填過的</small>${used.map((value, i) => item(value, i + common.length)).join('')}` : ''}
            <button type="button" class="cte-menu-set" data-pick="set">設定常用選項…</button>`, key => {
            if (key === 'set') return editOptions(c);
            if (typing !== `${r},${c}`) push();
            t.d[r][c] = textToHtml(values[key]);
            drawGrid();
            focusCell(r, c);
            closeMenu();
        }, true);
    };
    const editOptions = column => {
        closeMenu();
        const lines = box => [...new Set(box.querySelector('textarea').value.split('\n').map(line => line.trim()).filter(Boolean))];
        ask(`<h3>「${escapeHtml(columnLabel(t, column) || `欄 ${column + 1}`)}」的常用選項</h3>
            <textarea rows="6" aria-label="常用選項，一行一個">${escapeHtml(t.opts[column].join('\n'))}</textarea>
            <p class="cte-hint">一行一個。填表時可以選，也可以自己輸入。</p>
            <div class="cte-row"><button type="button" data-pick="used">帶入這欄填過的</button><span class="cte-space"></span>
            <button type="button" data-pick="no">取消</button><button type="button" class="cte-primary" data-pick="yes">儲存</button></div>`,
        (key, box) => {
            if (key === 'used') {
                box.querySelector('textarea').value = [...new Set([...lines(box), ...usedValues(column)])].join('\n');
                return false;
            }
            if (key === 'yes') { push(); t.opts[column] = lines(box); drawGrid(); }
        });
    };
    const handleMenu = element => {
        const kind = element.dataset.row != null ? 'r' : 'c';
        const i = +(element.dataset.row ?? element.dataset.column);
        const unit = kind === 'r' ? '列' : '欄';
        const [before, after] = kind === 'r' ? ['上', '下'] : ['左', '右'];
        showMenu(element, [
            ['hide', isHidden(t, kind, i) ? '恢復顯示' : `隱藏這一${unit}`],
            ...(kind === 'c' ? [['options', '設定常用選項']] : []),
            ...(kind === 'c' && t.look !== 'custom' && t.d[0].length > 1 && t.d[0].length <= maxSizedColumns ? [['width', '設定欄寬']] : []),
            ['back', `往${before}移`], ['forward', `往${after}移`],
            ['before', `在${before}${kind === 'r' ? '方' : '邊'}新增`], ['after', `在${after}${kind === 'r' ? '方' : '邊'}新增`],
            ...(kind === 'r' ? [['copy', '複製這一列']] : []), ['delete', `刪除這一${unit}`]
        ].map(([key, label]) => `<button type="button" data-pick="${key}">${label}</button>`).join(''), key => {
            closeMenu();
            if (key === 'hide') return setHidden(kind, i);
            if (key === 'options') return editOptions(i);
            if (key === 'width') return askWidth(i);
            if (key === 'back' || key === 'forward') return moveTo(kind, i, i + (key === 'back' ? -1 : 1));
            if (key === 'delete') {
                const list = flags(t, kind);
                if (list.length < 2) return toast(`至少要保留一${unit}`);
                if (list.every((_, j) => j === i || isHidden(t, kind, j))) return toast('其他的都已隱藏，請先恢復顯示');
                return change(() => remove(t, kind, i));
            }
            const target = key === 'before' ? i : i + 1;
            change(() => {
                if (kind === 'c') return insertColumn(t, target);
                insertRow(t, target, key === 'copy' ? t.d[0].map((_, c) => valueAt(t, i, c)) : undefined);
                // 在合併範圍中間複製時，內容已由合併的格子顯示
                if (key === 'copy') t.d[target].forEach((_, c) => {
                    const m = at(t, target, c);
                    if (m && m.r !== target) t.d[target][c] = '';
                });
            });
            if (kind === 'r') focusCell(target, 0);
        });
    };

    /* ---------- 連結與圖片 ---------- */
    let lastRange = null;
    const rememberRange = () => {
        const current = getSelection();
        const node = current?.rangeCount ? current.getRangeAt(0).commonAncestorContainer : null;
        const box = (node?.nodeType === 1 ? node : node?.parentElement)?.closest?.('.cte-input');
        if (box && grid.contains(box)) lastRange = { box, range: current.getRangeAt(0).cloneRange() };
    };
    const targetBox = () => {
        const element = selection && cellBox(...selection.a);
        if (!element) return null;
        element.focus();
        const current = getSelection();
        if (lastRange?.box === element) {
            current.removeAllRanges();
            current.addRange(lastRange.range);
        } else {
            current.selectAllChildren(element);
            current.collapseToEnd();
        }
        return element;
    };
    const editLink = () => {
        const element = targetBox();
        if (!element) return;
        const range = getSelection().getRangeAt(0).cloneRange();
        const start = range.startContainer.nodeType === 1 ? range.startContainer : range.startContainer.parentElement;
        const existing = start.closest('a') || (range.collapsed && element.querySelectorAll('a').length === 1 ? element.querySelector('a') : null);
        ask(`<h3>連結</h3>
            <label class="cte-field">文字<input type="text" class="cte-text" data-field="text" value="${escapeHtml(existing ? existing.textContent : range.toString())}"></label>
            <label class="cte-field">網址<input type="text" class="cte-text" data-field="href" inputmode="url" placeholder="https:// 或 /頁面" value="${escapeHtml(existing?.getAttribute('href') || '')}"></label>
            <label class="cte-check"><input type="checkbox" data-field="blank"${existing?.target === '_blank' ? ' checked' : ''}> 開新視窗</label>
            <div class="cte-row">${existing ? '<button type="button" data-pick="off">移除連結</button><span class="cte-space"></span>' : ''}
            <button type="button" data-pick="no">取消</button><button type="button" class="cte-primary" data-pick="yes">儲存</button></div>`,
        (key, box) => {
            if (key === 'no') return;
            push();
            if (key === 'off') {
                existing.replaceWith(...existing.childNodes);
            } else {
                const href = box.querySelector('[data-field="href"]').value.trim();
                const text = box.querySelector('[data-field="text"]').value.trim() || href;
                if (!href || /^\s*(javascript|data|vbscript):/i.test(href)) {
                    past.pop();
                    toast('請輸入正確的網址');
                    return false;
                }
                const link = existing || document.createElement('a');
                if (!existing) {
                    range.deleteContents();
                    range.insertNode(link);
                }
                if (link.textContent !== text) link.textContent = text;
                link.setAttribute('href', href);
                // 頁面連結的設定只適用原本的網址
                if (existing) ['data-link-value', 'data-link-type'].forEach(name => link.removeAttribute(name));
                if (box.querySelector('[data-field="blank"]').checked) {
                    link.setAttribute('target', '_blank');
                    link.setAttribute('rel', 'noopener noreferrer');
                } else {
                    link.removeAttribute('target');
                    link.removeAttribute('rel');
                }
            }
            const [r, c] = selection.a;
            t.d[r][c] = readInput(element);
            drawGrid();
            focusCell(r, c);
            closeMenu();
        });
    };
    function restoreFromAssets() { overlay.hidden = false; }
    const addImage = () => {
        if (!targetBox()) return;
        const [r, c] = selection.a;
        const range = getSelection().getRangeAt(0).cloneRange();
        const element = cellBox(r, c);
        // 圖片視窗在編輯器裡，先讓出畫面，關閉後再回來
        overlay.hidden = true;
        editor.AssetManager.open({
            types: ['image'],
            select(asset, complete) {
                const url = typeof asset === 'string' ? asset : asset.getSrc?.() || asset.get('src');
                if (!url || !complete) return;
                const image = document.createElement('img');
                image.setAttribute('src', url);
                image.setAttribute('alt', '');
                push();
                range.deleteContents();
                range.insertNode(image);
                t.d[r][c] = readInput(element);
                editor.AssetManager.close();
                restoreFromAssets();
                drawGrid();
                focusCell(r, c);
                closeMenu();
            }
        });
    };

    /* 點圖片會整張選起來，可以更換、移除，或直接按 Delete */
    const imageMenu = image => {
        const element = image.closest('.cte-input');
        const [r, c] = positionOf(image);
        const node = image.closest('picture') || image;
        const range = document.createRange();
        range.selectNode(node);
        element.focus();
        getSelection().removeAllRanges();
        getSelection().addRange(range);
        rememberRange();
        showMenu(image, '<button type="button" data-pick="change">更換圖片</button><button type="button" data-pick="remove">移除圖片</button>', key => {
            closeMenu();
            if (key === 'change') return addImage();
            push();
            const link = node.closest('a');
            node.remove();
            if (link && element.contains(link) && !link.textContent.trim() && !link.children.length) link.remove();
            t.d[r][c] = readInput(element);
            drawGrid();
            focusCell(r, c);
            closeMenu();
        }, true);
    };

    /* ---------- 從 Excel 帶入 ---------- */
    const isBlank = () => t.d.every(row => row.every(html => !html));
    const isFilled = () => t.d.slice(1).some(row => row.some(html => html));
    const blankCells = () => createTable(t.head).d.map(row => row.map(() => ''));
    const clearCells = () => {
        const q = selection && bounds();
        const cells = q ? filledCells(q) : [];
        if (!cells.length) return;
        const kept = selection;
        closeMenu();
        change(() => cells.forEach(([r, c]) => { t.d[r][c] = ''; }));
        if (String(kept.a) === String(kept.b)) return focusCell(...kept.a);
        selection = kept;
        panel.focus({ preventScroll: true });
        paint();
    };
    const clearTable = () => {
        // 回到新表格的列數和欄數，只留下樣式
        change(() => {
            replaceContent(t, { d: blankCells(), m: [] });
            t.opts = t.d[0].map(() => []);
            t.cap = t.sum = '';
        });
        focusCell(0, 0);
        toast('已清空，可以輸入文字，或按 Ctrl + V 貼上 Excel 的內容');
    };
    const pasteTable = (data, [r, c]) => {
        const put = action => {
            change(action);
            focusCell(r, c);
            toast(splitNote(data) || `已貼上 ${data.d.length} 列 ${data.d[0].length} 欄`);
        };
        const all = () => { [r, c] = [0, 0]; put(() => replaceContent(t, data)); };
        const here = () => put(() => fill(t, data, r, c));
        const isNew = JSON.stringify(t.d) === JSON.stringify(createTable(t.head).d);
        // 沒有內容可以保留時直接換掉；只貼一列或一欄時就貼在選到的位置
        if (isBlank() || isNew || (!r && !isFilled())) return all();
        if (!isFilled() || data.d.length === 1 || data.d[0].length === 1) return here();
        ask(`<h3>貼上 ${data.d.length} 列 ${data.d[0].length} 欄</h3><p>要貼在哪裡？</p>
            <div class="cte-row"><button type="button" data-pick="no">取消</button>
            <button type="button" data-pick="here">從選到的儲存格開始</button>
            <button type="button" class="cte-primary" data-pick="all">取代整個表格</button></div>`,
        key => { if (key === 'all') all(); else if (key === 'here') here(); });
    };
    const splitNote = data => t.look === 'custom' && data.m.length ? '「自訂」外觀不能合併，合併的儲存格已拆開' : '';
    const importFile = () => {
        const input = document.createElement('input');
        input.type = 'file';
        input.accept = '.xlsx,.xlsm';
        input.addEventListener('change', () => { if (input.files[0]) readFile(input.files[0]); });
        input.click();
    };
    const readFile = async file => {
        const guard = async action => {
            try {
                return await action();
            } catch (error) {
                if (!(error instanceof ImportError)) console.error(error);
                if (overlay.isConnected) toast(error instanceof ImportError ? error.message : '讀不到這個檔案，請在 Excel 另存成 .xlsx 再試一次');
                return null;
            }
        };
        const book = await guard(() => openWorkbook(file));
        if (!book || !overlay.isConnected) return;
        const load = async sheet => {
            const data = await guard(() => book.read(sheet));
            if (!data || !overlay.isConnected) return false;
            change(() => replaceContent(t, data));
            toast(data.uncalculated ? '有些公式沒有計算結果，請用 Excel 開啟並存檔後再匯入'
                : splitNote(data) || (data.skipped ? '已匯入，Excel 裡隱藏的列和欄沒有帶入' : '已匯入'));
            return true;
        };
        const filled = isFilled();
        if (book.sheets.length === 1 && !filled) return load(book.sheets[0]);
        ask(`<h3>匯入 Excel</h3>${book.sheets.length > 1 ? `<label class="cte-field">工作表<select>${
            book.sheets.map((sheet, i) => `<option value="${i}">${escapeHtml(sheet.name)}</option>`).join('')}</select></label>` : ''}
            ${filled ? '<p class="cte-hint">會取代目前表格的內容。</p>' : ''}
            <div class="cte-row"><button type="button" data-pick="no">取消</button>
            <button type="button" class="cte-primary" data-pick="yes">匯入</button></div>`,
        (key, box) => {
            if (key === 'no') return;
            load(book.sheets[box.querySelector('select')?.value ?? 0]).then(ok => { if (ok) box.remove(); });
            return false;
        });
    };

    /* ---------- 事件 ---------- */
    const readInput = element => element.innerHTML
        .replace(/<div><br\s*\/?><\/div>/gi, '<br>').replace(/(?:<br\s*\/?>|&nbsp;|\s)+$/i, '');
    const positionOf = target => {
        const cell = target?.closest?.('.cte-cell');
        return cell && [+cell.dataset.r, +cell.dataset.c];
    };
    grid.addEventListener('pointerdown', event => {
        const position = positionOf(event.target);
        if (!position) return;
        if (event.shiftKey && selection) {
            event.preventDefault();
            selection.b = position;
            closeMenu();
            panel.focus({ preventScroll: true });
        } else {
            selection = { a: position, b: position };
            dragging = event.pointerType !== 'touch';
        }
        paint();
    });
    // 滑鼠移到格子上標示所在的列與欄；移到列、欄的名稱上標示整列、整欄
    const hover = target => {
        const cell = target?.closest?.('.cte-cell');
        const handle = target?.closest?.('.cte-handle');
        const r = cell ? +cell.dataset.r : -1;
        const c = cell ? +cell.dataset.c : -1;
        grid.querySelectorAll('.cte-handle').forEach(item => item.classList.toggle('is-near', !!cell && (item.dataset.row
            ? +item.dataset.row >= r && +item.dataset.row < r + cell.rowSpan
            : +item.dataset.column >= c && +item.dataset.column < c + cell.colSpan)));
        grid.querySelectorAll('.cte-cell').forEach(item => {
            const from = +(handle?.dataset.row ? item.dataset.r : item.dataset.c);
            const i = +(handle?.dataset.row ?? handle?.dataset.column);
            item.classList.toggle('is-near', !!handle && i >= from && i < from + (handle.dataset.row ? item.rowSpan : item.colSpan));
        });
    };
    grid.addEventListener('pointerleave', () => hover(null));
    grid.addEventListener('pointerover', event => {
        if (event.pointerType !== 'touch') hover(event.target);
        const position = dragging && event.buttons && positionOf(event.target);
        if (!position || String(position) === String(selection.b)) return;
        selection.b = position;
        closeMenu();
        getSelection().removeAllRanges();
        panel.focus({ preventScroll: true });
        paint();
    });
    // 放開滑鼠才開選單，拖曳選取時不會被選單擋住
    overlay.addEventListener('pointerup', () => {
        const active = document.activeElement;
        const wasDragging = dragging;
        dragging = false;
        if (wasDragging && selection && String(selection.a) === String(selection.b) && active?.matches('.cte-input')) {
            showOptions(active, selection.a, '');
        }
    });
    grid.addEventListener('focusin', event => {
        if (!event.target.matches('.cte-input')) return;
        typing = null;
        if (dragging) return closeMenu();
        const position = positionOf(event.target);
        selection = { a: position, b: position };
        paint();
        showOptions(event.target, position, '');
    });
    grid.addEventListener('input', event => {
        const position = positionOf(event.target);
        if (!position) return;
        event.target.classList.toggle('is-blank', !readInput(event.target));
        if (typing !== String(position)) { push(); typing = String(position); paint(); }
        t.d[position[0]][position[1]] = readInput(event.target);
        showOptions(event.target, position, event.target.innerText.trim());
    });
    grid.addEventListener('focusout', () => {
        rememberRange();
        setTimeout(() => {
            if (menu?.isCell && !document.activeElement?.closest('.cte-input, .cte-menu')) closeMenu();
        });
    });
    document.addEventListener('selectionchange', rememberRange);
    grid.addEventListener('keydown', event => {
        const position = positionOf(event.target);
        if (!position || event.isComposing) return;
        const m = at(t, ...position);
        if (event.key === 'Enter' && !event.shiftKey) {
            event.preventDefault();
            const next = position[0] + (m ? m.h : 1);
            if (next < t.d.length) focusCell(next, position[1]); else addRow();
        } else if (event.key === 'Escape' && menu) {
            event.preventDefault();
            event.stopPropagation();
            closeMenu();
        } else if (event.key === 'ArrowDown' && menu?.isCell) {
            event.preventDefault();
            menu.element.querySelector('button')?.focus();
        }
    });
    grid.addEventListener('paste', event => {
        const position = positionOf(event.target);
        if (!position) return;
        event.preventDefault();
        const data = readClipboard(event.clipboardData);
        if (!data) return document.execCommand('insertText', false, event.clipboardData.getData('text/plain').replace(/\r/g, '').replace(/\n$/, ''));
        if (data.d.length * data.d[0].length > maxCells) return toast(`一次最多貼上 ${maxCells} 格`);
        pasteTable(data, position);
    });
    // 沒有點在儲存格裡也能貼上表格
    panel.addEventListener('paste', event => {
        if (event.defaultPrevented || overlay.querySelector('.cte-ask') || event.target.closest('input, textarea, select, [contenteditable="true"]')) return;
        const data = readClipboard(event.clipboardData);
        if (!data) return;
        event.preventDefault();
        if (data.d.length * data.d[0].length > maxCells) return toast(`一次最多貼上 ${maxCells} 格`);
        const q = selection && bounds();
        pasteTable(data, q ? [q.r1, q.c1] : [0, 0]);
    });
    grid.addEventListener('click', event => {
        if (event.target.closest('a')) event.preventDefault();
        if (event.target.matches('.cte-input img')) return imageMenu(event.target);
        const element = event.target.closest('.cte-handle');
        if (element) handleMenu(element);
    });
    // 選取多格時沒有游標，按 Delete 清空選到的格子
    panel.addEventListener('keydown', event => {
        if (event.target !== panel || !['Delete', 'Backspace'].includes(event.key)) return;
        event.preventDefault();
        clearCells();
    });
    const dropIndex = event => {
        const element = event.target.closest('.cte-handle');
        const own = element && (handle[0] === 'r' ? element.dataset.row : element.dataset.column);
        const position = positionOf(event.target);
        return own != null ? +own : position ? position[handle[0] === 'r' ? 0 : 1] : null;
    };
    const clearDrop = () => grid.querySelectorAll('.is-over').forEach(element => element.classList.remove('is-over'));
    grid.addEventListener('dragstart', event => {
        const element = event.target.closest?.('.cte-handle');
        if (!element) return event.preventDefault();
        closeMenu();
        handle = element.dataset.row != null ? ['r', +element.dataset.row] : ['c', +element.dataset.column];
        event.dataTransfer.setData('text/plain', '');
        event.dataTransfer.effectAllowed = 'move';
    });
    grid.addEventListener('dragover', event => {
        const i = handle && dropIndex(event);
        if (i == null) return;
        event.preventDefault();
        clearDrop();
        grid.querySelector(`[data-${handle[0] === 'r' ? 'row' : 'column'}="${i}"]`)?.classList.add('is-over');
    });
    grid.addEventListener('drop', event => {
        event.preventDefault();
        const i = handle && dropIndex(event);
        if (i != null) moveTo(handle[0], handle[1], i);
    });
    grid.addEventListener('dragend', () => { handle = null; clearDrop(); });

    side.addEventListener('click', event => {
        const element = event.target.closest('button');
        if (!element) return;
        const data = element.dataset;
        if (data.tab || data.part) {
            if (data.tab) tab = data.tab; else textPart = data.part;
            side.scrollTop = 0;
            return drawSide();
        }
        if (data.style) {
            push();
            const own = ownStyle();
            const inherited = device === 'full' ? undefined : styleAt(t, larger())[data.style];
            const value = data.value || (inherited && defaults[data.style]);
            if (value && value !== inherited) own[data.style] = value; else delete own[data.style];
            return drawGrid();
        }
        if (data.do === 'reset-style') {
            push();
            Object.keys(styleKeys).filter(key => key !== 'bc' && key[0] === textPart).forEach(key => delete ownStyle()[key]);
            return drawGrid();
        }
        if (data.do === 'reset-size') return change(() => { t.dv[device] = null; });
        if (data.unit) {
            const size = now();
            if (!size.tw.endsWith(data.unit)) { push(); ownSize(t, device).tw = data.unit === 'px' ? (device === 'phone' ? '300px' : '500px') : '60%'; drawGrid(); }
            return;
        }
        if (data.set === 'tw' || data.set === 'ta') {
            push();
            const size = ownSize(t, device);
            size[data.set] = data.set === 'tw' && data.value === 'custom' ? (/\d/.test(size.tw) ? size.tw : '60%') : data.value;
            return drawGrid();
        }
        if (data.set === 'widths') return change(() => setWidths(ownSize(t, device), data.value === 'even' ? t.d[0].map(() => 1) : []));
        if (data.set) {
            if (data.set === 'look' && data.value === 'custom' && t.m.length > source.m.length) {
                return toast('「自訂」外觀不能合併，請先分割儲存格');
            }
            push();
            t[data.set] = data.value;
            // 換掉自訂外觀後，「維持原樣」不再適用
            if (data.set === 'look' && looks.includes(t.look) && !t.rwd) t.rwd = 'auto';
            if (data.set === 'look' && t.look === 'custom') { t.rwd = source.rwd; t.head = source.head; }
            drawGrid();
        }
    });
    side.addEventListener('change', event => {
        const name = event.target.dataset.colorInput;
        if (name) { push(); ownStyle()[name] = event.target.value; drawGrid(); }
        if (event.target.dataset.widthInput) {
            const value = Math.round(+event.target.value);
            const unit = now().tw.endsWith('px') ? 'px' : '%';
            const [low, high] = unit === 'px' ? [100, 2000] : [minTableWidth, 100];
            if (!(value >= low && value <= high)) toast(`請輸入 ${low} 到 ${high}`);
            else { push(); ownSize(t, device).tw = `${value}${unit}` === '100%' ? '' : `${value}${unit}`; }
            drawGrid();
        }
        if (event.target.dataset.caption) { push(); readCaption(event.target); paint(); }
    });

    // 沒有改文字時保留原本的 HTML
    const readCaption = element => {
        const key = element.dataset.caption;
        const value = element.value.trim();
        if (textOf(t[key]) !== value) t[key] = textToHtml(value);
    };
    let busy = false;
    /* 存檔中不能重複按；失敗時視窗留著，內容不會不見 */
    const send = async task => {
        if (busy) return;
        busy = true;
        panel.setAttribute('aria-busy', 'true');
        const slow = setTimeout(() => toast('處理中…', 60000), 300);
        try {
            await task();
            if (overlay.querySelector('.cte-toast')?.textContent === '處理中…') overlay.querySelector('.cte-toast').remove();
            return true;
        } catch (error) {
            toast(error.message);
            return false;
        } finally {
            clearTimeout(slow);
            busy = false;
            panel.removeAttribute('aria-busy');
        }
    };
    const finishTyping = () => side.querySelectorAll('[data-caption]').forEach(readCaption);
    const nameField = value => `<label class="cte-field">表格名稱<input type="text" maxlength="100" data-role="name" value="${escapeHtml(value)}"></label>`;
    /* 使用位置在背景讀取，不擋住視窗開啟；儲存時才需要等它 */
    /* 一般表格可以存成、換成我的表格；共用的表格在別的地方也有用時，才可以改成獨立的 */
    const showSharedTools = canDetach => {
        $('shared-tools').hidden = !saveAs && !canDetach;
        $('shared-tools').querySelectorAll('[data-do]').forEach(button => { button.hidden = button.dataset.do === 'detach' ? !canDetach : !saveAs; });
    };
    let usage = [];
    let usageTask = null;
    const loadUsage = () => usageTask ??= shared.loadUsage().then(list => {
        usage = list;
        const count = list.filter(item => !item.isHere).length;
        const bell = overlay.querySelector('.cte-head [data-do="usage"]');
        bell.hidden = !count;
        bell.dataset.count = count;
        bell.dataset.tip = `還有 ${count} 個地方在用`;
        bell.setAttribute('aria-label', bell.dataset.tip);
        showSharedTools(!!shared.detach && (count > 0 || shared.isRepeated));
    }).catch(error => { usageTask = null; throw error; });
    /* 直接編輯清單裡的表格：不在頁面上，所以在這裡儲存 */
    const saveShared = async () => {
        finishTyping();
        const save = (title, publish) => send(async () => { await shared.save(t, { title, publish }); close(); });
        if (!shared.title) {
            return ask(`<h3>存到我的表格</h3>${nameField(textOf(t.cap || ''))}
                <div class="cte-row"><button type="button" data-pick="no">取消</button>
                <button type="button" class="cte-primary" data-pick="yes">儲存</button></div>`,
            (key, box) => {
                if (key !== 'yes') return true;
                const input = box.querySelector('[data-role="name"]');
                if (!input.value.trim()) { input.focus(); toast('請輸入表格名稱'); return false; }
                save(input.value.trim(), true);
                return false;
            });
        }
        if (!await send(loadUsage)) return;
        const used = usage.filter(item => item.isPublished);
        if (!used.length) return save(shared.title, true);
        ask(togetherHtml([{ title: shared.title, usage: used }]), (key, box) => {
            if (key === 'no') return true;
            save(shared.title, true).then(ok => { if (!ok) box.remove(); });
            return false;
        });
    };
    const saveAsShared = () => {
        if (t.look === 'custom') return toast('請先在「外觀」選一個樣式，再存成我的表格');
        finishTyping();
        ask(`<h3>存成我的表格</h3>${nameField(textOf(t.cap || ''))}
            <div class="cte-row"><button type="button" data-pick="no">取消</button><button type="button" class="cte-primary" data-pick="yes">儲存</button></div>`,
        (key, box) => {
            if (key !== 'yes') return true;
            const input = box.querySelector('[data-role="name"]');
            const title = input.value.trim();
            if (!title) { input.focus(); toast('請輸入表格名稱'); return false; }
            send(async () => {
                const key = await saveAs.save(t, title);
                box.remove();
                if (!saveAs.link) return toast('已存到我的表格');
                close();
                saveAs.link(key);
            });
            return false;
        });
    };
    const actions = {
        'save-as': saveAsShared,
        switch: () => { finishTyping(); closeMenu(); saveAs.choose(close); },
        detach: () => { finishTyping(); const result = t; close(); shared.detach(result); },
        save: saveShared,
        usage: () => ask(`<h3>使用位置</h3>${usageHtml(usage)}
            <div class="cte-row"><button type="button" class="cte-primary" data-pick="ok">知道了</button></div>`, () => {}),
        help: () => { closeMenu(); ask(helpHtml, () => {}); },
        'add-row': addRow,
        'add-column': () => { change(() => insertColumn(t, t.d[0].length)); focusCell(0, t.d[0].length - 1); },
        merge: () => {
            if (t.look === 'custom') return toast('「自訂」外觀不能合併，請先選其他外觀');
            const q = bounds();
            change(() => merge(t, q));
            selection = { a: [q.r1, q.c1], b: [q.r1, q.c1] };
            paint();
        },
        split: () => { const q = bounds(); change(() => { t.m = t.m.filter(m => !inside(q, m)); }); },
        link: editLink,
        image: addImage,
        import: importFile,
        'clear-cells': clearCells,
        clear: clearTable,
        undo: () => { future.push(clone(t)); t = past.pop(); selection = null; drawGrid(); },
        redo: () => { past.push(clone(t)); t = future.pop(); selection = null; drawGrid(); },
        cancel,
        done: () => {
            // 標題欄位還在輸入時，先收下內容
            finishTyping();
            const result = t;
            close();
            onDone?.(result, past.length > 0);
        }
    };
    overlay.addEventListener('mousedown', event => {
        // 按工具列時保留儲存格裡的游標；設定欄位還在輸入時要先收下內容
        if (!event.target.closest('.cte-edit-tools')) return;
        if (side.contains(document.activeElement)) document.activeElement.blur();
        event.preventDefault();
    });
    overlay.addEventListener('click', event => {
        const name = event.target.closest('[data-do]')?.dataset.do;
        if (name && actions[name] && !busy) actions[name]();
        const picked = event.target.closest('[data-device]')?.dataset.device;
        if (picked) { device = picked; size = previewWidths[picked]; drawGrid(); }
    });
    overlay.addEventListener('pointerdown', event => {
        if (menu && !event.target.closest('.cte-menu, .cte-input, .cte-handle')) closeMenu();
    });
    $('width').addEventListener('input', event => { size = +event.target.value; drawPreview(); });
    overlay.querySelector('.cte-main').addEventListener('scroll', closeMenu);

    // 不讓畫布的快速鍵（刪除、復原、複製）收到視窗裡的操作
    ['keydown', 'keyup', 'keypress', 'copy', 'cut', 'paste'].forEach(name => overlay.addEventListener(name, event => event.stopPropagation()));
    overlay.addEventListener('keydown', event => {
        const box = overlay.querySelector('.cte-ask');
        if (event.key === 'Escape' && !event.isComposing) {
            event.preventDefault();
            if (busy) return;
            if (box) box.remove(); else if (menu) closeMenu(); else cancel();
        }
        if (event.key === 'Tab') {
            const list = [...(box || panel).querySelectorAll('button:not(:disabled), input, select, textarea, [contenteditable="true"]')]
                .filter(element => element.offsetParent);
            const edge = event.shiftKey ? list[0] : list.at(-1);
            if (document.activeElement === edge || !(box || panel).contains(document.activeElement)) {
                event.preventDefault();
                (event.shiftKey ? list.at(-1) : list[0])?.focus();
            }
        }
    });
    editor.on('modal:close', restoreFromAssets);
    const resize = new ResizeObserver(() => { if (tab === 'narrow') drawPreview(); else sizeGrid(); });

    const footButton = name => overlay.querySelector(`.cte-foot [data-do="${name}"]`);
    showSharedTools(false);
    if (shared) {
        const showTitle = () => { overlay.querySelector('#cte-title').textContent = shared.title ? `我的表格：${shared.title}` : '新增我的表格'; };
        showTitle();
        footButton('done').hidden = !!shared.save;
        footButton('save').hidden = !shared.save;
        if (shared.title) loadUsage().catch(() => {});
        // 視窗先用畫布上的內容開啟；別人剛好改過時才換成最新的
        shared.latest?.then(latest => {
            if (!latest || !overlay.isConnected) return;
            if (latest.isGone) { close(); onCancel?.(); return notify('這個表格已被刪除'); }
            if (shared.isPending || past.length || busy || overlay.querySelector('.cte-ask')) return toast('別人剛改過這個表格，儲存會蓋掉對方的修改');
            t = clone(latest.model);
            shared.title = latest.title;
            showTitle();
            selection = null;
            drawGrid();
            toast('已換成最新的內容');
        }).catch(() => {});
    }

    document.body.append(overlay);
    resize.observe(panel);
    openEditor = close;
    drawGrid();
    panel.focus();
    // 先選好一格並顯示游標，一看就知道可以輸入；觸控裝置會跳出鍵盤，所以不做
    if (matchMedia('(hover: hover)').matches) {
        const blank = t.d.flat().every(html => !textOf(html));
        const c = blank || t.head === 'top' || t.d[0].length < 2 ? 0 : 1;
        const r = blank ? 0 : Math.min(headRows(t), t.d.length - 1);
        focusCell(r, c);
        closeMenu();
    }
}
