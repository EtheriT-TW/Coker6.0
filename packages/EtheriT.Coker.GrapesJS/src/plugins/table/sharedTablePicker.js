/* 我的表格：選一個放進頁面，也可以在這裡修改、改名、刪除 */
import { escapeHtml } from './tableModel.js';

let closeCurrent = null;
const icon = paths => `<svg viewBox="0 0 24 24" aria-hidden="true">${paths}</svg>`;
const rowTools = [
    ['edit', '編輯', '<path d="M4 20l1-4L16 5l3 3L8 19zM14 7l3 3"/>'],
    ['usage', '使用位置', '<path d="M12 21s-6-6-6-11a6 6 0 0 1 12 0c0 5-6 11-6 11z"/><circle cx="12" cy="10" r="2.2"/>'],
    ['rename', '改名', '<path d="M4 6h16M12 6v13M9 19h6"/>'],
    ['delete', '刪除', '<path d="M5 7h14M9 7V4h6v3M7 7l1 13h8l1-13"/>']
];
export const statusOf = table => !table.isPublished ? '草稿' : table.hasDraft ? '有未發布的修改' : '已發布';

/* 用到這個表格的地方，最多列 8 個 */
export function usageHtml(usage) {
    const rows = usage.slice(0, 8).map(item =>
        item.isHere ? '<li>目前編輯的這一頁</li>'
            : `<li>${escapeHtml(item.type)}「${escapeHtml(item.title || '未命名')}」${item.isPublished ? '' : '（草稿）'}</li>`);
    return `<ul class="cte-usage">${rows.join('')}${usage.length > 8 ? `<li>還有 ${usage.length - 8} 個</li>` : ''}</ul>`;
}

/* 發布前確認。一份表格只有一個發布版本，共用的頁面一定一起更新；isOnPage：從頁面發布，可以先改成獨立表格 */
export const togetherHtml = (tables, { isOnPage = false } = {}) => `<h3>其他頁面會一起更新</h3>${tables.map(({ title, usage }) =>
    `<p>「${escapeHtml(title)}」也用在：</p>${usageHtml(usage)}`).join('')}
    ${isOnPage ? '<p class="cte-hint">只想改這一頁時，請先在表格編輯視窗按「改成獨立表格」。</p>' : ''}
    <div class="cte-row"><button type="button" data-pick="no">取消</button><span class="cte-space"></span>
    <button type="button" class="cte-primary" data-pick="yes">一起更新</button></div>`;

export function openTablePicker({ api, canLink, selected = '', onPick, onEdit, onCreate, onCancel, onChanged }) {
    closeCurrent?.();
    const previousFocus = document.activeElement;
    const overlay = document.createElement('div');
    overlay.className = 'cte-overlay';
    overlay.innerHTML = `
<div class="cte-window cte-picker" role="dialog" aria-modal="true" aria-labelledby="cte-picker-title" tabindex="-1">
    <div class="cte-head"><h2 id="cte-picker-title">我的表格</h2>
        <button type="button" class="cte-icon" data-do="cancel" data-tip="關閉" aria-label="關閉">${icon('<path d="M6 6l12 12M18 6L6 18"/>')}</button></div>
    <div class="cte-picker-body" data-role="list"><p class="cte-hint" role="status">讀取中…</p></div>
    <div class="cte-ways" data-role="ways" hidden></div>
    <div class="cte-foot">
        <button type="button" data-do="create">＋ 新增表格</button>
        <span class="cte-space"></span>
        <button type="button" data-do="cancel">取消</button>
        <button type="button" class="cte-primary" data-do="pick" disabled>放入</button>
    </div>
</div>`;
    const panel = overlay.querySelector('.cte-window');
    const list = overlay.querySelector('[data-role="list"]');
    const ways = overlay.querySelector('[data-role="ways"]');
    const pickButton = overlay.querySelector('[data-do="pick"]');
    // 從編輯視窗打開時只選擇，不再開另一個編輯視窗
    overlay.querySelector('[data-do="create"]').hidden = !onCreate;
    const tools = rowTools.filter(([name]) => name !== 'edit' || onEdit);
    let tables = [];
    let way = canLink ? 'link' : 'copy';
    let busy = false;

    const close = () => { closeCurrent = null; overlay.remove(); previousFocus?.focus?.(); };
    const toast = message => {
        overlay.querySelector('.cte-toast')?.remove();
        const element = document.createElement('div');
        element.className = 'cte-toast';
        element.setAttribute('role', 'alert');
        element.textContent = message;
        panel.append(element);
        setTimeout(() => element.remove(), Math.max(2600, message.length * 130));
    };
    /* 一次只做一件事；失敗時留在原畫面並說明原因 */
    const run = async task => {
        if (busy) return;
        busy = true;
        panel.setAttribute('aria-busy', 'true');
        try { return await task(); } catch (error) { toast(error.message); } finally { busy = false; panel.removeAttribute('aria-busy'); }
    };
    const ask = (html, onAnswer) => {
        const box = document.createElement('div');
        box.className = 'cte-ask';
        box.innerHTML = `<div role="alertdialog" aria-modal="true">${html}</div>`;
        box.addEventListener('click', event => {
            const key = event.target.closest('[data-pick]')?.dataset.pick;
            if (key === 'yes') onAnswer(box); else if (key) box.remove();
        });
        panel.append(box);
        box.querySelector('input, .cte-primary, button')?.focus();
    };
    const current = () => tables.find(table => table.key === selected);

    const draw = () => {
        const table = current();
        list.innerHTML = tables.length ? tables.map(item => `
<div class="cte-item${item.key === selected ? ' is-on' : ''}" data-key="${escapeHtml(item.key)}">
    <button type="button" class="cte-item-name" data-do="select" aria-pressed="${item.key === selected}">
        <span>${escapeHtml(item.title)}</span><small${item.isPublished && !item.hasDraft ? '' : ' class="is-draft"'}>${statusOf(item)}</small></button>
    ${tools.map(([name, label, paths]) =>
        `<button type="button" class="cte-icon" data-do="${name}" data-tip="${label}" aria-label="${label}：${escapeHtml(item.title)}">${icon(paths)}</button>`).join('')}
</div>`).join('') : '<p class="cte-hint">還沒有表格。按「新增表格」，或在編輯表格時按「存成我的表格」。</p>';
        pickButton.disabled = !table;
        ways.hidden = !table || !canLink;
        if (ways.hidden) return;
        const usable = table.isPublished;
        const chosen = usable ? way : 'copy';
        ways.innerHTML = [['link', '共用這個表格', '改一次，每一頁都會更新'], ['copy', '複製一份', '放入後各改各的']].map(([name, label, note]) =>
            `<button type="button" data-way="${name}" aria-pressed="${name === chosen}"${name === 'link' && !usable ? ' disabled' : ''}>
                <b>${label}</b><small>${note}</small></button>`).join('')
            + (usable ? '' : '<p class="cte-hint">發布後才能共用。 <button type="button" data-do="publish">現在發布</button></p>');
    };
    const reload = async () => {
        tables = await api.list();
        if (!current()) selected = '';
        draw();
    };

    const actions = {
        cancel: () => { close(); onCancel?.(); },
        select: key => { selected = key; draw(); list.querySelector('.is-on .cte-item-name')?.focus(); },
        create: () => { close(); onCreate(); },
        edit: key => { close(); onEdit(key); },
        pick: () => run(async () => {
            const table = current();
            const kind = canLink && table.isPublished ? way : 'copy';
            const detail = await api.get(table.key, { fresh: true });
            if (!detail) { await reload(); throw new Error('這個表格已被刪除。'); }
            close();
            onPick(detail, kind);
        }),
        publish: () => run(async () => {
            const table = current();
            const detail = await api.get(table.key, { fresh: true });
            await api.save({ key: table.key, title: detail.title, html: detail.html, css: detail.css, publish: true });
            way = 'link';
            onChanged?.(table.key);
            await reload();
        }),
        usage: key => run(async () => {
            const usage = await api.usage(key);
            ask(`<h3>使用位置</h3>${usage.length ? usageHtml(usage) : '<p>還沒有頁面使用這個表格。</p>'}
                <div class="cte-row"><button type="button" class="cte-primary" data-pick="no">知道了</button></div>`, () => {});
        }),
        rename: key => {
            const table = tables.find(item => item.key === key);
            ask(`<h3>改名</h3><label class="cte-field">表格名稱<input type="text" maxlength="100" value="${escapeHtml(table.title)}"></label>
                <div class="cte-row"><button type="button" data-pick="no">取消</button><button type="button" class="cte-primary" data-pick="yes">儲存</button></div>`,
            box => run(async () => {
                await api.rename(key, box.querySelector('input').value.trim());
                box.remove();
                onChanged?.(key);
                await reload();
            }));
        },
        delete: key => run(async () => {
            const table = tables.find(item => item.key === key);
            const usage = await api.usage(key);
            // 還有頁面在用就不能刪，直接告訴使用者是哪些頁面
            if (usage.length) return ask(`<h3>還有頁面在使用，不能刪除</h3>${usageHtml(usage)}<p>請先從這些頁面移除「${escapeHtml(table.title)}」。</p>
                <div class="cte-row"><button type="button" class="cte-primary" data-pick="no">知道了</button></div>`, () => {});
            ask(`<h3>刪除「${escapeHtml(table.title)}」？</h3>
                <div class="cte-row"><button type="button" data-pick="no">取消</button><button type="button" class="cte-primary" data-pick="yes">刪除</button></div>`,
            box => run(async () => { await api.remove(key); box.remove(); await reload(); }));
        })
    };

    overlay.addEventListener('click', event => {
        const chosen = event.target.closest('[data-way]')?.dataset.way;
        if (chosen) { way = chosen; draw(); ways.querySelector(`[data-way="${way}"]`)?.focus(); return; }
        const name = event.target.closest('[data-do]')?.dataset.do;
        if (name && !busy) actions[name](event.target.closest('[data-key]')?.dataset.key);
    });
    list.addEventListener('dblclick', event => {
        if (event.target.closest('.cte-item-name') && current()) actions.pick();
    });
    // 不讓畫布的快速鍵收到視窗裡的操作
    ['keydown', 'keyup', 'keypress', 'copy', 'cut', 'paste'].forEach(name => overlay.addEventListener(name, event => event.stopPropagation()));
    overlay.addEventListener('keydown', event => {
        const box = overlay.querySelector('.cte-ask');
        if (event.key === 'Escape' && !event.isComposing) {
            event.preventDefault();
            if (box) box.remove(); else actions.cancel();
        }
        if (event.key === 'Enter' && !event.isComposing && box && event.target.tagName === 'INPUT') {
            event.preventDefault();
            box.querySelector('[data-pick="yes"]').click();
        }
        if (event.key === 'Tab') {
            const items = [...(box || panel).querySelectorAll('button:not(:disabled), input')].filter(element => element.offsetParent);
            const edge = event.shiftKey ? items[0] : items.at(-1);
            if (document.activeElement === edge || !(box || panel).contains(document.activeElement)) {
                event.preventDefault();
                (event.shiftKey ? items.at(-1) : items[0])?.focus();
            }
        }
    });

    document.body.append(overlay);
    closeCurrent = close;
    panel.focus();
    reload().catch(error => {
        list.innerHTML = `<p class="cte-hint" role="alert">${escapeHtml(error.message)}</p>`;
    });
}
