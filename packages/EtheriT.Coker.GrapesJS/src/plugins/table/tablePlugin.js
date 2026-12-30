/*
 * 表格元件（.coker-table）
 * - 內容一律在表格編輯視窗修改，畫布裡不能單獨選取儲存格，避免弄壞合併與隱藏資料
 * - 樣式與寬度不夠時的排法在前台 Shared/css/Table.css、Shared/js/Table.js（畫布透過 /Shared/shared.min.* 載入）
 * - 舊表格（沒有 .coker-table）也是整個選取、點兩下編輯；用表格排版、裡面放了其他元件的除外
 */
import { createTable, isTableStyle, parseTable, render, rootClass } from './tableModel.js';
import { notify, openTableEditor } from './tableEditor.js';
import { setupSharedTables } from './sharedTablePlugin.js';

export const tableComponentType = '表格';
export const tableEditCommandId = 'coker:table:edit';
const newTableAttribute = 'data-ct-new';
const canvasStyleId = 'etherit-coker-table-canvas-styles';
const canvasCss = `
.coker-table { min-height: 1rem; }
.coker-table:empty::before {
    content: "空白表格，點兩下開始編輯";
    display: block;
    padding: 2rem 1rem;
    border: 2px dashed #9aa3ab;
    color: #5b6570;
    text-align: center;
}
.gjs-dashed .coker-table[data-ct-hidden]::after {
    content: "前台隱藏 " attr(data-ct-hidden);
    display: block;
    padding: .25rem .5rem;
    background: #fff3d6;
    color: #8a4b00;
    font-size: .8125rem;
}
/* 外框貼齊表格的實際寬度，不是外層的滿版區塊 */
.gjs-dashed .coker-table:not(.is-narrow):has(> table),
.gjs-dashed [data-coker-table]:has(> .coker-table:not(.is-narrow) > table),
.gjs-selected.coker-table:not(.is-narrow):has(> table),
.gjs-selected[data-coker-table]:has(> .coker-table:not(.is-narrow) > table) { outline: none !important; }
.gjs-dashed .coker-table:not(.is-narrow) > table { outline: 1px dashed rgba(170, 170, 170, .7); outline-offset: -2px; }
.gjs-selected.coker-table:not(.is-narrow) > table,
.gjs-selected[data-coker-table] > .coker-table:not(.is-narrow) > table { outline: 2px solid #3b97e3 !important; outline-offset: -2px; }
`;

/* 滑過與選取時的框線、標籤和工具列，都以表格的實際位置為準 */
function fitTableFrame(editor) {
    const view = editor.Canvas?.getCanvasView?.();
    if (!view || view.fitsTables) return;
    view.fitsTables = true;
    const getElementPos = view.getElementPos;
    view.getElementPos = function (element, options) {
        const root = element?.matches?.('.coker-table, [data-coker-table]')
            ? element.matches('.coker-table') ? element : element.querySelector(':scope > .coker-table') : null;
        const table = root && !root.classList.contains('is-narrow') ? root.querySelector(':scope > table') : null;
        return getElementPos.call(this, table || element, options);
    };
}


const tagOf = component => String(component?.get?.('tagName') || '').toLowerCase();
const isRoot = component => !!component?.getClasses?.().includes(rootClass);

/* 目前選到的元件屬於哪個表格：優先找 .coker-table，其次是最近的 <table> */
function findTable(component) {
    let table = null;
    for (let current = component; current; current = current.parent?.()) {
        if (isRoot(current)) return current;
        if (!table && tagOf(current) === 'table') table = current;
    }
    return table;
}

function lockChildren(component) {
    component.components().forEach(child => {
        child.set({ locked: true });
        child.onAll(item => item.set({ editable: false, droppable: false }));
    });
}

/* 舊網站會用表格排版：裡面有其他表格、區塊或元件時，要能在畫布裡個別編輯 */
const dataTags = /^(|table|caption|colgroup|col|thead|tbody|tfoot|tr|td|th|a|abbr|b|big|br|code|del|div|em|font|h[1-6]|hr|i|img|ins|label|li|mark|ol|p|picture|s|small|source|span|strong|sub|sup|time|u|ul)$/;
const layoutClass = /^(row|col|col-.+|container(-.+)?|swiper.*|backstageType)$/;
function isDataTable(component) {
    let ok = true;
    component.components().forEach(section => section.onAll(item => {
        ok &&= dataTags.test(tagOf(item)) && tagOf(item) !== 'table'
            && !item.getClasses().some(name => layoutClass.test(name))
            && !('data-coker-block' in item.getAttributes());
    }));
    return ok;
}

function readModel(component) {
    const holder = new DOMParser().parseFromString(component.toHTML(), 'text/html').body;
    const element = holder.querySelector(`.${rootClass}, table`);
    return element ? parseTable(element, component.getStyle()) : null;
}

/* 舊表格的樣式以 #id 記在 CSS：新增的格子複製旁邊格子的規則 */
function copyCellStyles(editor, root) {
    root.find('[data-ct-from]').forEach(cell => {
        const rule = editor.Css.getRule(`#${cell.getAttributes()['data-ct-from']}`);
        cell.removeAttributes('data-ct-from');
        if (rule) cell.setStyle(rule.getStyle());
    });
}

function applyModel(editor, component, t) {
    const output = render(t);
    const ids = [];
    component.onAll(item => ids.push(item.getId()));
    const options = { keepIds: ids };

    if (!output.wrapped || !isRoot(component)) {
        const classes = output.wrapped ? ` class="${output.classes.join(' ')}"` : '';
        const html = output.wrapped ? `<div${classes}>${output.html}</div>` : output.html;
        // replaceWith 會連同 #id 樣式一起刪掉，改用可以保留樣式的移除方式
        const siblings = component.collection;
        const index = siblings.indexOf(component);
        siblings.remove(component, { ...options });
        const [next] = [].concat(siblings.add(html, { ...options, at: index }));
        if (output.wrapped) {
            next.addAttributes(output.attributes);
            next.addStyle(output.style);
            lockChildren(next);
        }
        copyCellStyles(editor, next);
        return next;
    }

    const attributes = component.getAttributes();
    component.removeAttributes(Object.keys(attributes).filter(name => name.startsWith('data-ct-')));
    component.addAttributes(output.attributes);
    component.setClass([
        ...component.getClasses().filter(name => name !== rootClass && !name.startsWith(`${rootClass}--`)),
        ...output.classes
    ]);
    // 樣式面板設定的間距等樣式要留著，只更新表格自己的變數
    const style = { ...component.getStyle() };
    Object.keys(style).filter(isTableStyle).forEach(name => delete style[name]);
    component.setStyle({ ...style, ...output.style });
    component.components(output.html, options);
    lockChildren(component);
    copyCellStyles(editor, component);
    return component;
}

export function tablePlugin(editor, { canLinkSharedTables = true } = {}) {
    const refresh = component => {
        const element = component?.getEl?.();
        element?.ownerDocument?.defaultView?.CokerTableInit?.(element);
    };

    const edit = (component, { isNew = false } = {}) => {
        const model = isNew ? createTable() : readModel(component);
        if (!model) {
            editor.AlertManager?.alert('這個表格沒有內容，無法編輯。');
            return;
        }
        editor.select(component);
        openTableEditor(editor, model, {
            onDone(result, changed) {
                const next = applyModel(editor, component, result);
                editor.select(next);
                refresh(next);
                if (changed || isNew) notify('已套用，記得儲存這一頁');
            },
            onCancel() {
                if (isNew) component.remove();
            },
            saveAs: shared.saveAs(component)
        });
    };

    editor.Commands.add(tableEditCommandId, {
        run(currentEditor, sender, options = {}) {
            const component = findTable(options.component || currentEditor.getSelected());
            if (component) edit(component, { isNew: isRoot(component) && !component.components().length });
        }
    });

    editor.DomComponents.addType(tableComponentType, {
        isComponent(element) {
            return element?.classList?.contains(rootClass)
                ? { type: tableComponentType, name: tableComponentType }
                : undefined;
        },
        model: {
            defaults: {
                name: tableComponentType,
                droppable: false,
                editable: false,
                dblclickAction: 'none',
                traits: [{ name: 'edit-table', type: 'button', text: '編輯表格', command: tableEditCommandId }]
            },
            init() {
                lockChildren(this);
            }
        },
        view: {
            events: { dblclick: 'openTable' },
            init() {
                this.listenTo(this.model, 'change:attributes change:classes', () => setTimeout(() => refresh(this.model)));
            },
            openTable(event) {
                event?.preventDefault?.();
                event?.stopPropagation?.();
                editor.runCommand(tableEditCommandId, { component: this.model });
            },
            onRender() {
                setTimeout(() => refresh(this.model));
            }
        }
    });

    editor.DomComponents.addType('table', {
        model: {
            defaults: { name: tableComponentType },
            init() {
                if (isDataTable(this)) lockChildren(this);
            }
        },
        view: {
            events: { dblclick: 'openTable' },
            openTable(event) {
                const root = findTable(this.model);
                if (!root || (!isRoot(root) && !isDataTable(root))) return;
                event?.preventDefault?.();
                event?.stopPropagation?.();
                editor.runCommand(tableEditCommandId, { component: root });
            }
        }
    });

    const block = {
        label: '表格',
        attributes: { class: 'fa fa-table' },
        category: 'Basic',
        content: `<div class="${rootClass}" ${newTableAttribute}="1"></div>`,
        activate: false
    };
    // 排在其他基本元件後面
    const basics = editor.BlockManager.getAll().map(item => item.getCategoryLabel?.() === 'Basic');
    editor.BlockManager.add('table-block', block, { at: basics.lastIndexOf(true) + 1 });

    const shared = setupSharedTables(editor, {
        canLink: canLinkSharedTables,
        // 把「我的表格」換成一般表格
        insertTable(component, t) {
            const [holder] = component.replaceWith(`<div class="${rootClass}"></div>`);
            const next = applyModel(editor, holder, t);
            editor.select(next);
            refresh(next);
        },
        refresh: element => element.ownerDocument.defaultView?.CokerTableInit?.(element)
    });

    editor.on('component:mount', component => {
        if (!isRoot(component) || !component.getAttributes()[newTableAttribute]) return;
        editor.UndoManager.skip(() => component.removeAttributes(newTableAttribute));
        // 等拖曳流程結束再開視窗；拖曳途中的暫存元件不會留在畫布上
        setTimeout(() => {
            if (component.parent() && component.getEl()?.isConnected) edit(component, { isNew: true });
        }, 50);
    });

    editor.on('component:selected', component => {
        const table = findTable(component);
        if (!table) return;
        const toolbar = component.get('toolbar') || [];
        if (toolbar.some(item => item.command === tableEditCommandId)) return;
        component.set('toolbar', [...toolbar, {
            attributes: { class: 'fa fa-table', title: '編輯表格' },
            command: tableEditCommandId
        }]);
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
    editor.on('load', () => {
        injectStyles();
        fitTableFrame(editor);
        // 畫布的共用 JS 可能比元件晚載入
        const frame = editor.Canvas?.getWindow?.();
        frame?.CokerTableInit?.(frame.document);
        frame?.addEventListener('load', () => frame.CokerTableInit?.(frame.document));
    });
}
