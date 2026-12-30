/*
 * 我的表格：多個頁面共用的表格
 * - 共用：頁面只存 <div data-coker-block="table" data-coker-table="Key">，前台由伺服器填入已發布的內容
 * - 畫布顯示的是最新內容（包含草稿），只用來看，不會存進頁面
 * - 複製一份：放入後就是一般的表格，和我的表格沒有關係
 */
import { createTable, parseTable, render } from './tableModel.js';
import { notify, openTableEditor } from './tableEditor.js';
import { createSharedTableApi } from './sharedTableApi.js';
import { openTablePicker, togetherHtml } from './sharedTablePicker.js';

export const sharedTableType = '我的表格';
export const keyAttribute = 'data-coker-table';
const pendingName = 'shared-table-pending';
const editCommandId = 'coker:shared-table:edit';
const newAttribute = 'data-ct-new';
const canvasStyleId = 'etherit-coker-shared-table-canvas-styles';
const canvasCss = `
[${keyAttribute}] { min-height: 1rem !important; padding: 0 !important; }
[${keyAttribute}] > * { pointer-events: none; }
.coker-shared-note { min-height: 0 !important; padding: .25rem .5rem; background: #e9f1fb; color: #0a4f96; font-size: .8125rem; }
.coker-shared-note.is-draft { background: #fff3d6; color: #8a4b00; }
`;

const styleOfText = css => Object.fromEntries(String(css || '').split(';')
    .map(item => item.split(/:(.*)/s).slice(0, 2).map(text => text.trim())).filter(([name, value]) => name && value));

export function readSharedTable(detail) {
    const root = new DOMParser().parseFromString(detail.html || '', 'text/html').body.firstElementChild;
    return root ? parseTable(root, styleOfText(detail.css)) : null;
}
export function writeSharedTable(t) {
    const output = render(t);
    const root = document.createElement('div');
    root.className = output.classes.join(' ');
    Object.entries(output.attributes).forEach(([name, value]) => root.setAttribute(name, value));
    root.innerHTML = output.html;
    return { html: root.outerHTML, css: Object.entries(output.style).map(([name, value]) => `${name}:${value};`).join('') };
}

export function setupSharedTables(editor, { canLink, insertTable, refresh }) {
    const tableApi = createSharedTableApi();
    const isShared = component => component?.is?.(sharedTableType);
    const keyOf = component => component.getAttributes()[keyAttribute] || '';
    const alert = message => editor.AlertManager?.alert(message);
    const allShared = () => editor.getWrapper()?.findType(sharedTableType) || [];
    const sameKey = key => allShared().filter(component => keyOf(component) === key);
    const redraw = key => sameKey(key).forEach(component => component.view?.fill());

    const api = {
        ...tableApi,
        /* 標出目前這一頁；剛放入、還沒儲存時伺服器查不到，由畫布補上 */
        async usage(key) {
            const page = editor.cokerCanvasPage?.() || {};
            const usage = (await tableApi.usage(key)).map(item => ({ ...item, isHere: !!page.id && item.source === page.source && item.id === page.id }));
            return sameKey(key).length && !usage.some(item => item.isHere) ? [{ isHere: true }, ...usage] : usage;
        }
    };

    /* 在頁面上改過、還沒儲存的內容放在元件上，畫布的復原也能退回；儲存或發布頁面時才寫入 */
    const pendingOf = key => sameKey(key).map(component => component.get(pendingName)).find(Boolean) || null;
    const setPending = (key, value) => sameKey(key).forEach(component => component.set(pendingName, value));
    const contentOf = async (key, options) => {
        const detail = await api.get(key, options);
        const pending = detail && pendingOf(key);
        return pending ? { ...detail, ...pending } : detail;
    };

    const setKey = (component, key) => {
        // 一般表格換成我的表格
        if (!isShared(component)) {
            const [next] = component.replaceWith(`<div data-coker-block="table" ${keyAttribute}="${key}"></div>`);
            editor.select(next);
            return;
        }
        component.set(pendingName, null);
        component.addAttributes({ 'data-coker-block': 'table', [keyAttribute]: key });
        component.view?.fill();
        editor.select(component);
    };
    const replaceWithTable = (component, detail) => {
        const model = readSharedTable(detail);
        if (!model) return alert('這個表格沒有內容。');
        insertTable(component, model);
    };

    let opening = false;
    /* component：頁面上的表格，完成後等畫布儲存；其他從清單新增、編輯的直接儲存 */
    async function edit(key, { onSaved, onCancel, component } = {}) {
        let detail = null;
        if (key) {
            if (opening) return;
            opening = true;
            // 畫布已經讀過這個表格，通常馬上就能開啟
            const slow = setTimeout(() => notify('表格開啟中…'), 150);
            try { detail = await api.get(key); } catch (error) { alert(error.message); return onCancel?.(); } finally {
                clearTimeout(slow);
                opening = false;
            }
            if (!detail) { alert('這個表格已被刪除。'); redraw(key); return onCancel?.(); }
        }
        const pending = key && pendingOf(key);
        const model = detail ? readSharedTable({ ...detail, ...pending }) : createTable();
        if (!model) { alert('這個表格沒有內容，無法編輯。'); return onCancel?.(); }
        openTableEditor(editor, model, {
            shared: {
                title: detail?.title || '',
                isPending: !!pending,
                loadUsage: () => api.usage(key),
                latest: detail && api.get(key, { fresh: true }).then(now => {
                    if (now && now.html === detail.html && now.css === detail.css && now.title === detail.title) return null;
                    redraw(key);
                    return now ? { title: now.title, model: readSharedTable(now) } : { isGone: true };
                }),
                // 只有這一頁在用時不需要，由編輯視窗依使用位置決定是否顯示
                detach: component && (result => {
                    insertTable(component, result);
                    notify('已改成獨立表格，記得儲存這一頁');
                }),
                isRepeated: sameKey(key).length > 1,
                save: component ? null : async (result, { title, publish }) => {
                    // 發布失敗時草稿可能已經存好，再試一次要存到同一筆
                    key = await api.save({ key: key || null, title, ...writeSharedTable(result), publish });
                    markSeen(key);
                    settle(key);
                    notify(detail ? '已儲存，共用的頁面都更新了' : '已存到我的表格');
                    onSaved?.(key, publish);
                }
            },
            onDone(result, changed) {
                if (!changed) return;
                setPending(key, writeSharedTable(result));
                notify('已套用，記得儲存這一頁');
            },
            onCancel
        });
    }

    /* 寫入後清掉暫存的內容，改顯示伺服器上的 */
    const settle = key => {
        editor.UndoManager.skip(() => setPending(key, null));
        redraw(key);
    };
    const askTogether = tables => new Promise(resolve => {
        const previousFocus = document.activeElement;
        const overlay = document.createElement('div');
        overlay.className = 'cte-overlay';
        overlay.innerHTML = `<div class="cte-window cte-confirm" role="alertdialog" aria-modal="true" tabindex="-1">${togetherHtml(tables, { isOnPage: true })}</div>`;
        const finish = answer => { overlay.remove(); previousFocus?.focus?.(); resolve(answer); };
        overlay.addEventListener('click', event => {
            const answer = event.target.closest('[data-pick]')?.dataset.pick;
            if (answer) finish(answer);
        });
        overlay.addEventListener('keydown', event => {
            event.stopPropagation();
            if (event.key === 'Escape') finish('no');
            if (event.key !== 'Tab') return;
            const list = [...overlay.querySelectorAll('button')];
            event.preventDefault();
            list[(list.indexOf(document.activeElement) + (event.shiftKey ? -1 : 1) + list.length) % list.length].focus();
        });
        document.body.append(overlay);
        overlay.querySelector('.cte-primary').focus();
    });
    let saving = false;
    /*
     * 畫布儲存、發布前呼叫，回傳 false 表示使用者取消。
     * 儲存草稿：改過的表格也存草稿。發布：改過或還有草稿的表格一起發布，其他頁面也在用時先告知，會一起更新。
     * onProgress：目前進行的步驟；傳 null 表示要詢問使用者，先收起等待提示。
     */
    async function savePageTables({ publish = false, onProgress = () => {} } = {}) {
        if (saving) return false;
        const keys = [...new Set(allShared().map(keyOf).filter(Boolean))];
        if (!keys.length) return true;
        saving = true;
        try {
            onProgress('確認表格內容');
            const tables = (await Promise.all(keys.map(async key => {
                const pending = pendingOf(key);
                if (!publish && !pending) return null;
                const detail = await api.get(key, { fresh: true });
                if (!detail || (!pending && detail.isPublished && !detail.hasDraft)) return null;
                const usage = publish ? (await api.usage(key)).filter(item => !item.isHere && item.isPublished) : [];
                return { key, usage, title: detail.title, html: detail.html, css: detail.css, ...pending };
            }))).filter(Boolean);
            const others = tables.filter(table => table.usage.length);
            if (others.length) onProgress(null);
            if (others.length && await askTogether(others) !== 'yes') return false;
            for (const [index, { key, title, html, css }] of tables.entries()) {
                onProgress(`儲存表格「${title}」${tables.length > 1 ? `（${index + 1}／${tables.length}）` : ''}`);
                try {
                    await api.save({ key, title, html, css, publish });
                } catch (error) {
                    throw new Error(`「${title}」${error.message}`);
                }
                markSeen(key);
                settle(key);
            }
            return true;
        } finally {
            saving = false;
        }
    }
    editor.cokerSharedTables = { hasAny: () => allShared().some(keyOf), save: savePageTables };
    // 換到另一頁時重新提示
    const seen = new Set();
    let seenPage = null;
    /* 第一次看到才回傳 true；自己存的草稿也算看過 */
    const markSeen = key => {
        const page = editor.cokerCanvasPage?.().id;
        if (page !== seenPage) { seen.clear(); seenPage = page; }
        return !seen.has(key) && !!seen.add(key);
    };
    const tellDraft = (key, title) => {
        if (markSeen(key)) notify(`「${title}」改過但還沒發布，已載入新的內容`);
    };

    const place = (component, detail, way) => {
        if (way === 'link') setKey(component, detail.key);
        else replaceWithTable(component, detail);
        notify('已放入，記得儲存這一頁');
    };

    function pick(component, { isNew = false, selected = '' } = {}) {
        const again = key => pick(component, { isNew, selected: key || selected });
        openTablePicker({
            api, canLink, selected,
            onPick: (detail, way) => place(component, detail, way),
            onCreate: () => edit('', { onSaved: again, onCancel: again }),
            onEdit: key => edit(key, { onSaved: again, onCancel: () => again(key) }),
            onChanged: redraw,
            onCancel: () => { if (isNew) component.remove(); }
        });
    }

    editor.Commands.add(editCommandId, {
        run(_, sender, options = {}) {
            const component = options.component || editor.getSelected();
            if (!isShared(component)) return;
            if (keyOf(component)) edit(keyOf(component), { component }); else pick(component);
        }
    });
    editor.DomComponents.addType(sharedTableType, {
        isComponent: element => element?.hasAttribute?.(keyAttribute) ? { type: sharedTableType } : undefined,
        model: {
            defaults: {
                name: sharedTableType,
                // 要有預設值，畫布的復原才會清掉
                [pendingName]: null,
                droppable: false,
                editable: false,
                dblclickAction: 'none',
                traits: [
                    { name: 'edit-shared-table', type: 'button', text: '編輯表格', command: editCommandId }
                ]
            },
            init() {
                if (this.components().length) this.components('');
            }
        },
        view: {
            events: { dblclick: 'openTable' },
            init() {
                this.listenTo(this.model, `change:attributes:${keyAttribute} change:${pendingName}`, () => this.fill());
            },
            openTable(event) {
                event?.preventDefault?.();
                event?.stopPropagation?.();
                editor.runCommand(editCommandId, { component: this.model });
            },
            // 換頁再回來時，別人可能已經改過
            onRender() { this.fill({ maxAge: 5000 }); },
            async fill(options) {
                const key = keyOf(this.model);
                const turn = this.turn = (this.turn || 0) + 1;
                const note = (text, isDraft) => {
                    const element = this.el.ownerDocument.createElement('div');
                    element.className = `coker-shared-note${isDraft ? ' is-draft' : ''}`;
                    element.textContent = text;
                    return element;
                };
                if (!key) return this.el.replaceChildren(note('點兩下選擇表格'));
                let detail;
                try { detail = await contentOf(key, options); } catch (error) {
                    if (turn === this.turn) this.el.replaceChildren(note(`我的表格：${error.message}`, true));
                    return;
                }
                if (turn !== this.turn) return;
                if (!detail) return this.el.replaceChildren(note('這個表格已被刪除，前台不會顯示。', true));
                // 名稱和狀態顯示在選取框的標籤，不佔畫布的位置，排版才會和前台一樣
                const isPending = !!pendingOf(key);
                if (detail.hasDraft && !isPending) tellDraft(key, detail.title);
                const status = isPending ? '（還沒儲存）' : !detail.isPublished ? '（還沒發布，前台不會顯示）' : detail.hasDraft ? '（有未發布的修改）' : '';
                editor.UndoManager.skip(() => this.model.set('custom-name', `我的表格：${detail.title}${status}`));
                const table = new DOMParser().parseFromString(detail.html, 'text/html').body.firstElementChild;
                table?.querySelectorAll('.backstageType, script').forEach(item => item.remove());
                const style = this.el.ownerDocument.createElement('style');
                style.textContent = `[${keyAttribute}="${key}"] > .coker-table { ${detail.css} }`;
                this.el.replaceChildren(style, ...(table ? [this.el.ownerDocument.importNode(table, true)] : []));
                refresh(this.el);
                if (editor.getSelected() === this.model) editor.refresh();
            }
        }
    });

    editor.BlockManager.add('shared-table-block', {
        label: sharedTableType,
        attributes: { class: 'fa fa-rectangle-list' },
        category: 'Basic',
        content: `<div data-coker-block="table" ${keyAttribute}="" ${newAttribute}="1"></div>`,
        activate: false
    }, { at: editor.BlockManager.getAll().findIndex(block => block.getId() === 'table-block') + 1 });

    editor.on('component:mount', component => {
        if (!isShared(component) || !component.getAttributes()[newAttribute]) return;
        editor.UndoManager.skip(() => component.removeAttributes(newAttribute));
        setTimeout(() => {
            if (component.parent() && component.getEl()?.isConnected) pick(component, { isNew: true });
        }, 50);
    });
    editor.on('component:selected', component => {
        if (!isShared(component)) return;
        const toolbar = component.get('toolbar') || [];
        if (toolbar.some(item => item.command === editCommandId)) return;
        component.set('toolbar', [...toolbar,
            { attributes: { class: 'fa fa-table', title: '編輯表格' }, command: editCommandId }]);
    });

    const injectStyles = event => {
        const document = event?.window?.document || editor.Canvas?.getDocument?.();
        if (!document?.head || document.getElementById(canvasStyleId)) return;
        const style = document.createElement('style');
        style.id = canvasStyleId;
        style.textContent = canvasCss;
        document.head.append(style);
    };
    editor.on('canvas:frame:load', injectStyles);
    editor.on('load', () => injectStyles());

    return {
        /* 一般表格存一份到我的表格。直接是發布過的狀態，存好後原頁面馬上共用這一份 */
        saveAs: component => ({
            save: (t, title) => api.save({ key: null, title, ...writeSharedTable(t), publish: true }),
            link: canLink ? key => {
                setKey(component, key);
                notify('已存到我的表格，記得儲存這一頁');
            } : null,
            /* 編輯視窗留在下面，選好才關閉；取消時編輯到一半的內容還在 */
            choose: onChosen => openTablePicker({
                api, canLink,
                onPick(detail, way) { onChosen(); place(component, detail, way); },
                onChanged: redraw
            })
        })
    };
}
