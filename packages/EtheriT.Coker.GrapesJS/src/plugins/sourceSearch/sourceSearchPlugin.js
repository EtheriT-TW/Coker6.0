// 原始碼視窗的編輯器只畫出看得到的那幾行，瀏覽器的 Ctrl+F 找不到其餘內容，
// 所以在視窗內自己搜尋；開啟時直接捲到畫布上選取的區塊。
const importCommands = ['gjs-open-import-webpage', 'gjs-open-import-template'];
const refreshDelay = 200;
const blockLineClass = 'coker-source-block-line';

// 編輯器會重新排版（只增減空白），用「第幾個非空白字元」對應排版前後的位置。
const countVisible = text => text.replace(/\s+/g, '').length;

function findSelectedSource(editor) {
    const component = editor.getSelected();
    const wrapper = editor.getWrapper();

    if (!component || component === wrapper) {
        return null;
    }

    const path = [];
    for (let current = component; current && current !== wrapper; current = current.parent()) {
        path.unshift(current);
    }

    if (path[0]?.parent() !== wrapper) {
        return null;
    }

    const toCode = item => editor.CodeManager.getCode(item, 'html', { ...editor.getConfig().optsHtml });
    let code = toCode(wrapper);
    let start = 0;

    for (const item of path) {
        const siblings = item.parent().components().models;
        const codes = siblings.map(toCode);
        const inner = codes.join('');
        const innerStart = code.lastIndexOf(inner);
        const index = siblings.indexOf(item);

        // 有些元件輸出的內容和畫布上的子元件不同，這時停在外層區塊。
        if (innerStart < 0 || !codes[index]) {
            break;
        }

        start += innerStart + codes.slice(0, index).join('').length;
        code = codes[index];
    }

    return start > 0 ? { before: countVisible(toCode(wrapper).slice(0, start)), code } : null;
}

function findInSource(value, selected) {
    const size = countVisible(selected.code);
    let seen = 0;
    let start = -1;

    for (let index = 0; index < value.length; index += 1) {
        if (/\s/.test(value[index])) {
            continue;
        }

        if (seen === selected.before) {
            start = index;
        }

        seen += 1;

        if (start >= 0 && seen === selected.before + size) {
            const end = index + 1;
            const matches = value.slice(start, end).replace(/\s+/g, '') === selected.code.replace(/\s+/g, '');
            return matches ? { start, end } : null;
        }
    }

    return null;
}

function createSearch(codeMirror) {
    const bar = document.createElement('div');
    bar.className = 'coker-source-search';
    bar.innerHTML = `
        <svg class="coker-source-search-icon" viewBox="0 0 16 16" aria-hidden="true"><circle cx="7" cy="7" r="4.5"/><path d="M10.5 10.5L14 14"/></svg>
        <input type="text" placeholder="搜尋" aria-label="搜尋原始碼" autocomplete="off" spellcheck="false">
        <button type="button" data-step="-1" title="上一個 (Shift+Enter)" aria-label="上一個"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M3 10l5-5 5 5"/></svg></button>
        <span class="coker-source-search-count" role="status">0/0</span>
        <button type="button" data-step="1" title="下一個 (Enter)" aria-label="下一個"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M3 6l5 5 5-5"/></svg></button>`;

    const input = bar.querySelector('input');
    const count = bar.querySelector('.coker-source-search-count');
    const buttons = [...bar.querySelectorAll('button')];
    let matches = [];
    let current = -1;
    let origin = 0;
    let overlay = null;
    let currentMark = null;
    let blockLines = [];
    let refreshTimer = 0;

    const createPattern = () => input.value.trim()
        ? new RegExp(input.value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'), 'gi')
        : null;

    const showCount = () => {
        const searching = Boolean(createPattern());
        count.textContent = !searching ? '0/0' : matches.length ? `${current + 1}/${matches.length}` : '找不到';
        bar.classList.toggle('is-missing', searching && !matches.length);
        buttons.forEach(button => { button.disabled = !matches.length; });
    };

    const markCurrent = scroll => {
        currentMark?.clear();
        currentMark = null;

        if (matches[current]) {
            const from = codeMirror.posFromIndex(matches[current].start);
            const to = codeMirror.posFromIndex(matches[current].end);
            currentMark = codeMirror.markText(from, to, { className: 'coker-source-current' });

            if (scroll) {
                codeMirror.scrollIntoView({ from, to }, codeMirror.getScrollInfo().clientHeight / 3);
            }
        }

        showCount();
    };

    const collect = () => {
        clearTimeout(refreshTimer);
        refreshTimer = 0;
        const pattern = createPattern();
        matches = pattern
            ? [...codeMirror.getValue().matchAll(pattern)].map(match => ({ start: match.index, end: match.index + match[0].length }))
            : [];
    };

    const selectFrom = position => {
        const next = matches.findIndex(match => match.start >= position);
        current = matches.length ? Math.max(next, 0) : -1;
    };

    const search = () => codeMirror.operation(() => {
        if (overlay) {
            codeMirror.removeOverlay(overlay);
            overlay = null;
        }

        const pattern = createPattern();
        if (pattern) {
            overlay = {
                token(stream) {
                    pattern.lastIndex = stream.pos;
                    const match = pattern.exec(stream.string);

                    if (match?.index === stream.pos) {
                        stream.pos += match[0].length;
                        return 'coker-source-match';
                    }

                    if (match) {
                        stream.pos = match.index;
                    } else {
                        stream.skipToEnd();
                    }

                    return null;
                }
            };
            codeMirror.addOverlay(overlay);
        }

        collect();
        selectFrom(origin);
        markCurrent(true);
    });

    // 搜尋後又改了原始碼，重新計算位置，但不移動畫面。
    const refresh = () => {
        const position = currentMark?.find()?.from;
        const index = position ? codeMirror.indexFromPos(position) : codeMirror.indexFromPos(codeMirror.getCursor());
        collect();
        selectFrom(index);
        markCurrent(false);
    };

    const step = offset => {
        if (refreshTimer) {
            refresh();
        }

        if (matches.length) {
            current = (current + offset + matches.length) % matches.length;
            origin = matches[current].start;
            markCurrent(true);
        }
    };

    const close = () => {
        const range = currentMark?.find();
        input.value = '';
        search();

        if (range) {
            codeMirror.setSelection(range.from, range.to);
        }

        codeMirror.focus();
    };

    input.addEventListener('input', event => {
        // 注音等輸入法選字完成後才搜尋
        if (!event.isComposing) {
            search();
        }
    });
    input.addEventListener('compositionend', search);
    bar.addEventListener('keydown', event => {
        event.stopPropagation();

        if (event.isComposing || event.keyCode === 229) {
            return;
        }

        if (event.key === 'Enter' && event.target === input) {
            event.preventDefault();
            step(event.shiftKey ? -1 : 1);
        } else if (event.key === 'Escape') {
            event.preventDefault();
            close();
        }
    });
    buttons.forEach(button => button.addEventListener('click', () => step(Number(button.dataset.step))));
    codeMirror.on('changes', () => {
        if (createPattern()) {
            clearTimeout(refreshTimer);
            refreshTimer = setTimeout(refresh, refreshDelay);
        }
    });

    return {
        bar,
        source: codeMirror.getWrapperElement(),
        open() {
            const selection = codeMirror.getSelection();
            if (selection && !selection.includes('\n')) {
                input.value = selection;
            }

            origin = codeMirror.indexFromPos(codeMirror.getCursor('from'));
            input.focus();
            input.select();

            if (input.value) {
                search();
            }
        },
        reset() {
            input.value = '';
            origin = 0;
            search();
            blockLines.forEach(line => codeMirror.removeLineClass(line, 'background', blockLineClass));
            blockLines = [];
        },
        showBlock({ start, end }) {
            const from = codeMirror.posFromIndex(start);
            const to = codeMirror.posFromIndex(end);
            origin = start;

            codeMirror.operation(() => {
                for (let line = from.line; line <= to.line; line += 1) {
                    blockLines.push(codeMirror.addLineClass(line, 'background', blockLineClass));
                }
                codeMirror.setCursor(from, null, { scroll: false });
            });
            codeMirror.scrollTo(0, Math.max(codeMirror.heightAtLine(from.line, 'local') - 40, 0));
        }
    };
}

export function sourceSearchPlugin(editor) {
    const searches = new WeakMap();
    let active = null;

    const handleKeydown = event => {
        const isFind = (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey
            && event.key.toLowerCase() === 'f';

        if (isFind && active?.bar.isConnected && editor.Modal.isOpen()) {
            event.preventDefault();
            event.stopPropagation();
            active.open();
        }
    };

    importCommands.forEach(commandId => editor.on(`command:run:${commandId}`, () => {
        const element = editor.Modal.getContentEl()?.querySelector('.CodeMirror');
        const codeMirror = element?.CodeMirror;

        if (!codeMirror) {
            return;
        }

        if (!searches.has(codeMirror)) {
            searches.set(codeMirror, createSearch(codeMirror));
        }

        active?.bar.remove();
        active = searches.get(codeMirror);
        element.closest('.gjs-mdl-dialog')?.querySelector('.gjs-mdl-header')?.append(active.bar);
        active.reset();

        const selected = findSelectedSource(editor);
        const block = selected && findInSource(codeMirror.getValue(), selected);

        if (block) {
            active.showBlock(block);
        } else {
            codeMirror.scrollTo(0, 0);
        }
    }));

    // 標題列是所有視窗共用的，關閉或換成其他內容時要拿掉搜尋列。
    editor.on('modal', () => {
        if (active && !(editor.Modal.isOpen() && editor.Modal.getContentEl()?.contains(active.source))) {
            active.bar.remove();
            active = null;
        }
    });
    document.addEventListener('keydown', handleKeydown, true);
    editor.on('destroy', () => document.removeEventListener('keydown', handleKeydown, true));
}
