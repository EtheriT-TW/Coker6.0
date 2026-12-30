import {
    getComponentTextContent,
    linkComponentType,
    openLinkComponentEditor
} from './linkComponentPlugin.js';

// 整塊連結：在區塊最後放一個蓋住整塊的 <a>，不改區塊本身的標籤與排版。
// 區塊裡原有的連結、按鈕仍可個別點選（前台樣式在 Shared/css/BlockLink.css）。
export const blockLinkComponentType = 'coker-block-link';

const linkClass = 'coker-block-link';
const blockClass = 'coker-linked-block';
const traitName = 'coker-block-link';
const canvasStyleId = 'etherit-coker-block-link-styles';
const maxNameLength = 40;

// 其他類型（輪播、目錄、表格…）有自己的點擊行為，不提供整塊連結。
const plainTypes = new Set(['', 'default']);
const blockTags = new Set([
    'article', 'aside', 'div', 'figure', 'footer', 'header', 'li', 'main', 'section'
]);

const hasClass = (component, name) => component.getClasses().includes(name);
const isBlockLink = component => component?.get?.('type') === blockLinkComponentType;
const getBlockLink = block => block.components().models.find(isBlockLink) || null;

function canHaveBlockLink(component) {
    return Boolean(component?.parent?.())
        && plainTypes.has(component.get('type') || '')
        && blockTags.has(String(component.get('tagName') || '').toLowerCase())
        && component.components().length > 0;
}

function getConflict(block) {
    const isLink = component =>
        String(component.get('tagName') || '').toLowerCase() === 'a';
    if (block.parents().some(parent => isLink(parent) || getBlockLink(parent))) {
        return '外層已經有連結';
    }
    if (block.find(`.${linkClass}`).length) {
        return '裡面已經有整塊連結，請先移除';
    }
    return '';
}

// 給螢幕報讀與搜尋引擎的名稱：優先用區塊裡的標題。
function getBlockName(block) {
    const source = block.find('h1, h2, h3, h4, h5, h6')[0] || block;
    const text = getComponentTextContent(source).replace(/\s+/g, ' ').trim()
        || String(block.find('img')[0]?.getAttributes().alt || '').trim();
    return text.slice(0, maxNameLength);
}

function removeBlockLink(block) {
    getBlockLink(block)?.remove();
    block.removeClass(blockClass);
}

function addBlockLink(block, link) {
    block.addClass(blockClass);
    return block.append(link)[0];
}

function openBlockLink(editor, block) {
    const undoManager = editor.UndoManager;
    const existing = getBlockLink(block);
    const conflict = !existing && getConflict(block);
    if (conflict) {
        editor.AlertManager?.error?.(conflict);
        return;
    }

    // 新增時填完才列入復原紀錄，按一次復原就回到沒有連結的狀態。
    if (!existing) undoManager.stop();
    const link = existing || addBlockLink(block, {
        type: blockLinkComponentType,
        tagName: 'a',
        classes: [linkClass],
        attributes: { 'data-text': getBlockName(block) }
    });
    const hasUrl = () => Boolean(String(link.getAttributes().href || '').trim());

    openLinkComponentEditor(editor, link, {
        onRemove() {
            if (getBlockLink(block)) removeBlockLink(block);
            syncTrait(block);
        },
        onClose() {
            if (!existing) {
                editor.select(block);
                removeBlockLink(block);
                undoManager.start();
                if (hasUrl()) addBlockLink(block, link);
            } else if (!hasUrl()) {
                // 清空網址等於移除，避免前台留下點了沒有作用的連結。
                removeBlockLink(block);
            }
            if (!block.parent()) return;
            editor.select(block);
            syncTrait(block);
            // 回到原本的設定面板，方便接著修改。
            editor.Panels.getButton('views', 'open-tm')?.set('active', true);
        }
    });
}

function syncTrait(component) {
    const current = component.getTrait(traitName);
    if (!canHaveBlockLink(component)) {
        if (current) component.removeTrait(traitName);
        return;
    }

    const text = getBlockLink(component) ? '編輯整塊連結' : '整塊轉成連結';
    if (current?.get('text') === text) return;
    if (current) component.removeTrait(traitName);
    component.addTrait({
        type: 'button',
        name: traitName,
        label: '連結',
        text,
        full: true,
        command: editor => openBlockLink(editor, component)
    });
}

export function blockLinkPlugin(editor) {
    editor.DomComponents.addType(blockLinkComponentType, {
        extend: linkComponentType,
        isComponent: element => element.tagName === 'A'
            && element.classList?.contains(linkClass)
            ? { type: blockLinkComponentType }
            : undefined,
        model: {
            defaults: {
                name: '整塊連結',
                draggable: false,
                droppable: false,
                copyable: false,
                editable: false,
                hoverable: false,
                layerable: false,
                cokerLinkNameOnly: true,
                traits: editor.DomComponents.getType(linkComponentType)
                    .model.prototype.defaults.traits
                    .map(trait => trait.name === 'data-text'
                        ? {
                            ...trait,
                            label: '連結名稱（不會顯示在畫面上）',
                            placeholder: '例如：政策溝通'
                        }
                        : trait)
            }
        }
    });

    // 這兩個 class 由系統管理，不列在樣式面板，避免被誤刪。
    [linkClass, blockClass].forEach(name =>
        editor.Selectors.add({ name, private: true }));

    // 畫布上要能點到區塊裡的文字與圖片。
    const injectStyles = () => {
        const document = editor.Canvas.getDocument();
        if (!document?.head || document.getElementById(canvasStyleId)) return;
        const style = document.createElement('style');
        style.id = canvasStyleId;
        style.textContent = `.${linkClass} { pointer-events: none !important; }`;
        document.head.append(style);
    };
    editor.on('load canvas:frame:load', injectStyles);

    editor.on('component:selected', syncTrait);
    editor.on('undo redo', () => {
        let selected = editor.getSelected();
        // 復原會連選取一起還原，不能停在畫布上點不到的連結。
        if (isBlockLink(selected) && selected.parent()) {
            const block = selected.parent();
            editor.UndoManager.skip(() => editor.select(block));
            selected = block;
        }
        if (selected) syncTrait(selected);
    });
}
