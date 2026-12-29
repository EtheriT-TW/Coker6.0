/*
 * 我的表格：多個頁面共用的表格
 * - 共用：頁面只存 <div data-coker-block="table" data-coker-table="Key">，前台由伺服器填入已發布的內容
 * - 畫布顯示的是最新內容（包含草稿），只用來看，不會存進頁面
 * - 複製一份：放入後就是一般的表格，和我的表格沒有關係
 */
import { createTable, parseTable, render } from './tableModel.js';
import { notify, openTableEditor } from './tableEditor.js';
import { createSharedTableApi } from './sharedTableApi.js';
import { openTablePicker } from './sharedTablePicker.js';

export const sharedTableType = '我的表格';
export const keyAttribute = 'data-coker-table';
const editCommandId = 'coker:shared-table:edit';
const detachCommandId = 'coker:shared-table:detach';
const newAttribute = 'data-ct-new';
const canvasStyleId = 'etherit-coker-shared-table-canvas-styles';
const canvasCss = `
[${keyAttribute}] { min-height: 1rem !important; padding: 0 !important; }
[${keyAttribute}] > * { pointer-events: none; }
.coker-shared-note { padding: .25rem .5rem; background: #e9f1fb; color: #0a4f96; font-size: .8125rem; }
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
    /* 剛放入、頁面還沒儲存時，伺服器查不到，由畫布補上 */
    const api = {
        ...tableApi,
        async usage(key) {
            const usage = await tableApi.usage(key);
            const here = editor.getWrapper()?.findType(sharedTableType).some(component => keyOf(component) === key);
            return !usage.length && here ? [{ isUnsaved: true }] : usage;
        }
    };
    const isShared = component => component?.is?.(sharedTableType);
    const keyOf = component => component.getAttributes()[keyAttribute] || '';
    const alert = message => editor.AlertManager?.alert(message);

    const redraw = key => editor.getWrapper()?.findType(sharedTableType)
        .filter(component => keyOf(component) === key).forEach(component => component.view?.fill());

    const setKey = (component, key) => {
        // 一般表格換成我的表格
        if (!isShared(component)) {
            const [next] = component.replaceWith(`<div data-coker-block="table" ${keyAttribute}="${key}"></div>`);
            editor.select(next);
            return;
        }
        component.addAttributes({ 'data-coker-block': 'table', [keyAttribute]: key });
        component.view?.fill();
        editor.select(component);
    };
    const replaceWithTable = (component, detail) => {
        const model = readSharedTable(detail);
        if (!model) return alert('這個表格沒有內容。');
        insertTable(component, model);
    };

    /* 編輯共用的表格。存檔成功才關閉視窗，失敗時內容還在 */
    async function edit(key, { onSaved, onCancel } = {}) {
        let detail = null;
        let usage = [];
        if (key) {
            try {
                [detail, usage] = await Promise.all([api.get(key, { fresh: true }), api.usage(key)]);
            } catch (error) { alert(error.message); return onCancel?.(); }
            if (!detail) { alert('這個表格已被刪除。'); redraw(key); return onCancel?.(); }
        }
        const model = detail ? readSharedTable(detail) : createTable();
        if (!model) { alert('這個表格沒有內容，無法編輯。'); return onCancel?.(); }
        openTableEditor(editor, model, {
            shared: {
                title: detail?.title || '',
                usage,
                async save(result, { title, publish }) {
                    // 發布失敗時草稿可能已經存好，再試一次要存到同一筆
                    key = await api.save({ key: key || null, title, ...writeSharedTable(result), publish });
                    redraw(key);
                    notify(!detail ? '已存到我的表格' : publish ? '已發布，共用的頁面都更新了' : '已存草稿，發布後前台才會更新');
                    onSaved?.(key, publish);
                }
            },
            onCancel
        });
    }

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
            if (keyOf(component)) edit(keyOf(component)); else pick(component);
        }
    });
    editor.Commands.add(detachCommandId, {
        async run(_, sender, options = {}) {
            const component = options.component || editor.getSelected();
            if (!isShared(component) || !keyOf(component)) return;
            try {
                const detail = await api.get(keyOf(component), { fresh: true });
                if (!detail) return alert('這個表格已被刪除。');
                replaceWithTable(component, detail);
                notify('已改成獨立表格，記得儲存這一頁');
            } catch (error) { alert(error.message); }
        }
    });

    editor.DomComponents.addType(sharedTableType, {
        isComponent: element => element?.hasAttribute?.(keyAttribute) ? { type: sharedTableType } : undefined,
        model: {
            defaults: {
                name: sharedTableType,
                droppable: false,
                editable: false,
                dblclickAction: 'none',
                traits: [
                    { name: 'edit-shared-table', type: 'button', text: '編輯表格', command: editCommandId },
                    { name: 'detach-shared-table', type: 'button', text: '改成獨立表格', command: detachCommandId }
                ]
            },
            init() {
                if (this.components().length) this.components('');
            }
        },
        view: {
            events: { dblclick: 'openTable' },
            init() {
                this.listenTo(this.model, `change:attributes:${keyAttribute}`, () => this.fill());
            },
            openTable(event) {
                event?.preventDefault?.();
                event?.stopPropagation?.();
                editor.runCommand(editCommandId, { component: this.model });
            },
            onRender() { this.fill(); },
            async fill() {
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
                try { detail = await api.get(key); } catch (error) {
                    if (turn === this.turn) this.el.replaceChildren(note(`我的表格：${error.message}`, true));
                    return;
                }
                if (turn !== this.turn) return;
                if (!detail) return this.el.replaceChildren(note('這個表格已被刪除，前台不會顯示。', true));
                editor.UndoManager.skip(() => this.model.set('custom-name', `我的表格：${detail.title}`));
                const table = new DOMParser().parseFromString(detail.html, 'text/html').body.firstElementChild;
                table?.querySelectorAll('.backstageType, script').forEach(item => item.remove());
                const style = this.el.ownerDocument.createElement('style');
                style.textContent = `[${keyAttribute}="${key}"] > .coker-table { ${detail.css} }`;
                this.el.replaceChildren(style, ...(table ? [this.el.ownerDocument.importNode(table, true)] : []),
                    detail.isPublished && !detail.hasDraft ? note(`我的表格：${detail.title}`)
                        : note(detail.isPublished ? `我的表格：${detail.title}（有未發布的修改）` : `我的表格：${detail.title}（還沒發布，前台不會顯示）`, true));
                refresh(this.el);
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
            { attributes: { class: 'fa fa-table', title: '編輯表格' }, command: editCommandId },
            { attributes: { class: 'fa fa-link-slash', title: '改成獨立表格' }, command: detachCommandId }]);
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
