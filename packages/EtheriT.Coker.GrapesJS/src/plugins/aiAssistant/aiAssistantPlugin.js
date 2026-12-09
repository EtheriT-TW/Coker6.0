import { captureRuntimeContext, verifyRuntimeAssertions } from './runtimeVerification.js';

// 頁面編輯器與後台 AI 助理的橋接。
// 編輯器不再有自己的 AI 對話；後台右下角的 AI 助理在送出訊息時向這裡擷取「目前選取的區塊」，
// 助理產生的修改提案再交回這裡驗證並套用。套用只改變畫面，存檔仍使用頁面原本的儲存功能。
// 插件不知道 MVC 路由、防偽權杖或 AI 服務設定；宿主只決定是否啟用（options.enabled）。
const MAX_CAPTURES = 20;

function createRegistry() {
    const entries = new Set();
    let active = null;
    const visible = entry => entry.isVisible();
    const owner = captureId => [...entries].find(entry => entry.owns(captureId));
    return {
        version: 1,
        register(entry) {
            entries.add(entry); if (!active) active = entry;
            return () => { entries.delete(entry); if (active === entry) active = [...entries].find(visible) || null; };
        },
        activate(entry) { if (entries.has(entry)) active = entry; },
        /** 擷取目前作用中編輯器的選取區塊；沒有開啟中的編輯器時回傳 null。 */
        capture() {
            const entry = active && visible(active) ? active : [...entries].find(visible);
            return entry ? entry.capture() : null;
        },
        canApply(captureId) { return !!owner(captureId); },
        canUndo(captureId) { return !!owner(captureId)?.canUndo(captureId); },
        async apply(proposal) {
            const entry = owner(proposal?.captureId);
            if (!entry) throw new Error('找不到產生這份修改時的編輯畫面（頁面可能已重新整理或關閉），請重新請助理產生。');
            return entry.apply(proposal);
        },
        async undo(captureId) {
            const entry = owner(captureId);
            if (!entry) throw new Error('編輯畫面已重新整理或關閉，無法復原；請改用編輯器的版本或重新編輯。');
            return entry.undo(captureId);
        }
    };
}

export function getAssistantCanvasRegistry() {
    if (typeof window === 'undefined') return null;
    if (window.CokerAssistantCanvas?.version !== 1) window.CokerAssistantCanvas = createRegistry();
    return window.CokerAssistantCanvas;
}

export function aiAssistantPlugin(editor, options = {}) {
    if (options.enabled !== true) return;
    const registry = getAssistantCanvasRegistry();
    if (!registry) return;
    const captures = new Map();
    let destroyed = false, applying = false;
    const settingCommands = { link: 'coker-settings-link', directory: 'coker-settings-directory' };
    const contentSignature = () => JSON.stringify({ html: editor.getHtml(), css: editor.getCss() });
    const projectSignature = () => JSON.stringify(editor.getProjectData());
    // 復原前的比對只看文字：編輯器在套用後會自動補 id、樣式或選取標記，用完整 HTML 比對會誤判成「有其他修改」。
    const plainText = markup => new DOMParser().parseFromString(markup, 'text/html').body.textContent.replace(/\s+/g, ' ').trim();
    const textSignature = () => plainText(editor.getHtml());
    const blocked = message => Object.assign(new Error(message), { permanent: true });

    function contextTarget(selected) {
        // The initialization owner must be included when a card/list inside a
        // carousel was clicked. Counts and configuration still come from sources.
        for (let owner = selected; owner && owner !== editor.getWrapper(); owner = owner.parent()) {
            const element = owner.getEl();
            if (element && [...element.children].some(child => child.classList.contains('swiper'))) return owner;
        }
        const isLayout = component => {
            const el = component.getEl();
            if (!el || el.children.length < 2) return false;
            if (![...el.children].every(child => child.tagName === el.children[0].tagName)) return false;
            const computed = el.ownerDocument.defaultView.getComputedStyle(el);
            return el.classList.contains('row') || ['grid', 'inline-grid'].includes(computed.display) ||
                (['flex', 'inline-flex'].includes(computed.display) && computed.flexDirection.startsWith('row'));
        };
        if ([selected, ...selected.find('*')].some(isLayout)) return selected;
        let candidate = selected.parent();
        for (let depth = 0; candidate && candidate !== editor.getWrapper() && depth < 4; depth++, candidate = candidate.parent()) {
            if (isLayout(candidate)) return candidate;
        }
        return selected;
    }

    // 編輯中內容的 Id（例如商品 Id），由宿主放在編輯器容器的 data-id。
    function contentId() {
        const container = editor.getContainer?.();
        const value = container?.dataset?.id || (window.jQuery && container ? window.jQuery(container).data('id') : '');
        return /^\d{1,19}$/.test(String(value ?? '')) ? String(value) : null;
    }

    function capture() {
        const captureId = (crypto.randomUUID?.() || `c-${Date.now()}-${Math.random().toString(16).slice(2)}`);
        // 沒有選取任何元件時，以整個畫面（Body）為範圍。
        let selected = editor.getSelected() || editor.getWrapper();
        if (!selected) return { captureId, contentId: contentId(), selectedId: null, selectedName: null };
        // 選取 Body（整個畫面）時以整頁為範圍；其他元件沿用「包含排列的區塊」判斷。
        const whole = selected === editor.getWrapper();
        if (!whole) {
            const target = contextTarget(selected);
            if (target !== selected) { selected = target; editor.select(selected); }
        }
        const descendants = selected.find('*');
        // 先處理直接子層，避免深層文字用完樣式參考的額度。
        const targets = [selected, ...descendants.filter(c => c.parent() === selected), ...descendants.filter(c => c.parent() !== selected)];
        // 明確的 ID 讓 AI 能以 #id 修改樣式，不必重建元件。
        for (const component of targets) component.addAttributes({ id: component.getId() });
        const styleContext = [];
        let styleContextLength = 2;
        for (const component of targets.slice(0, 40)) {
            const element = component.getEl();
            const computed = element?.ownerDocument.defaultView.getComputedStyle(element);
            const context = { selector: `#${component.getId()}`, componentType: component.get('type'),
                parentSelector: component.parent() ? `#${component.parent().getId()}` : null,
                properties: Object.fromEntries(
                ['display', 'width', 'max-width', 'min-width', 'grid-template-columns', 'flex-direction', 'flex-wrap',
                    'flex-basis', 'flex-grow', 'flex-shrink', 'gap', 'row-gap', 'column-gap', 'justify-content', 'align-items',
                    'margin-left', 'margin-right', 'margin-top', 'margin-bottom', 'padding-left', 'padding-right',
                    'box-sizing', 'object-fit', 'aspect-ratio',
                    'font-size', 'font-weight', 'font-style', 'font-family', 'line-height', 'color',
                    'background-color', 'text-shadow', '-webkit-text-stroke-width', '-webkit-text-stroke-color', 'paint-order']
                    .map(name => [name, computed?.getPropertyValue(name) || ''])
                    .filter(([, value]) => value && value.length <= 300)) };
            const length = JSON.stringify(context).length + (styleContext.length ? 1 : 0);
            if (styleContextLength + length > 16000) break;
            styleContext.push(context);
            styleContextLength += length;
        }
        const name = whole ? '整個頁面（Body）' : String(selected.getName?.() || selected.get('type') || '選取的區塊').slice(0, 60);
        const html = whole ? selected.getInnerHTML() : selected.toHTML();
        let css = whole ? editor.getCss() : editor.getCss({ component: selected });
        // 整頁樣式只作參考：過長時在規則結尾處截斷（修改仍以 #id 規則個別套用）。
        if (whole && css.length > 32000) css = css.slice(0, css.lastIndexOf('}', 32000) + 1);
        let runtimeContext = [];
        try { runtimeContext = captureRuntimeContext(selected.getEl()); } catch { runtimeContext = []; }
        while (runtimeContext.length && JSON.stringify(runtimeContext).length > 12000) runtimeContext.pop();
        const runtimeJson = JSON.stringify(runtimeContext);
        if (html.length > 64000 || css.length > 32000 || runtimeJson.length > 12000)
            return { captureId, contentId: contentId(), selectedId: null, selectedName: `${name}（內容太大，請改選較小的區塊）`, scope: whole ? 'canvas' : 'selected' };
        const resources = [...new Set([
            ...editor.Canvas.getDocument().querySelectorAll('script[src],link[rel="stylesheet"][href]'),
            ...document.querySelectorAll('script[src*="/js/Grapes/"]')
        ].map(el => {
            try {
                const url = new URL(el.getAttribute('src') || el.getAttribute('href'), el.ownerDocument.baseURI);
                return url.origin === location.origin ? url.pathname : null;
            } catch { return null; }
        }).filter(Boolean))].slice(0, 32);
        captures.set(captureId, { selected, whole, html, runtimeContext, project: projectSignature(), text: textSignature(), applied: null });
        while (captures.size > MAX_CAPTURES) captures.delete(captures.keys().next().value);
        return {
            captureId, contentId: contentId(), scope: whole ? 'canvas' : 'selected', selectedId: selected.getId(), selectedName: name, html, css,
            styleContext: JSON.stringify(styleContext), runtimeContext: runtimeJson, resources,
            availableSettings: Object.keys(settingCommands).filter(kind => editor.Commands.get(settingCommands[kind]))
        };
    }

    async function apply(proposal) {
        if (destroyed) throw new Error('編輯器已關閉。');
        if (applying) throw new Error('上一個修改還在套用中，請稍候。');
        const entry = captures.get(proposal.captureId);
        if (!entry) throw new Error('找不到產生這份修改時的編輯畫面，請重新請助理產生。');
        if (entry.applied) throw new Error('這份修改已經套用過。');
        const selected = entry.selected, html = entry.html, runtimeContext = entry.runtimeContext;
        const originalProject = projectSignature();
        // 以文字比對「產生修改後畫面有沒有被改過」：復原後可以再套用、或改套另一張卡片比較版型；
        // 編輯器自動補上的 id／樣式不算使用者修改。
        if (textSignature() !== entry.text || (!entry.whole && !selected.parent()))
            throw new Error('產生修改之後畫面又有變動，為避免覆蓋你的編輯，未套用。請重新選取區塊並再問一次助理。');
        if (proposal.operation === 'insert') return applyInsert(entry, proposal, originalProject);
        const result = proposal;
        const preserveContent = result.preserveContent === true;
        const replaceHtml = !preserveContent || result.htmlChanged === true;
        let safeHtml = null;
        let classChanges = null;
        if (replaceHtml) {
            if (typeof result.html !== 'string' || !result.html.trim() || result.html.length > 64000) throw new Error('修改內容沒有有效的 HTML。');
            const beforeDocument = new DOMParser().parseFromString(html, 'text/html');
            const afterDocument = new DOMParser().parseFromString(result.html, 'text/html');
            const before = beforeDocument.body, after = afterDocument.body;
            const images = root => [...root.querySelectorAll('img,source')]
                .map(el => JSON.stringify([el.tagName, el.getAttribute('src') || '', el.getAttribute('srcset') || '']));
            const remaining = images(after);
            for (const image of images(before)) {
                const index = remaining.indexOf(image);
                if (index < 0) throw new Error('修改內容遺失原有圖片，已保留原區塊。');
                remaining.splice(index, 1);
            }
            const signature = node => [3, 8].includes(node.nodeType) ? { type: node.nodeType, text: node.nodeValue } : {
                tag: node.nodeName,
                attrs: [...(node.attributes || [])].filter(a => a.name !== 'class')
                    .map(a => [a.name, a.value]).sort((a, b) => a[0].localeCompare(b[0])),
                children: [...node.childNodes].map(signature)
            };
            if (JSON.stringify(signature(beforeDocument)) === JSON.stringify(signature(afterDocument))) {
                safeHtml = after.innerHTML;
                const models = new Map([selected, ...selected.find('*')].map(c => [c.getId(), c]));
                const originals = [...before.querySelectorAll('*')];
                classChanges = [];
                [...after.querySelectorAll('*')].forEach((el, index) => {
                    if (el.className === originals[index].className) return;
                    const component = models.get(el.id);
                    if (!component) throw new Error('無法定位要調整的排列元件，已保留原區塊。');
                    classChanges.push({ component, classes: [...el.classList] });
                });
            } else safeHtml = validateHtml(result.html);
        }
        if (preserveContent && replaceHtml) {
            const parse = markup => new DOMParser().parseFromString(markup, 'text/html').body.textContent;
            if (parse(html) !== parse(safeHtml)) throw new Error('樣式修改不可改寫原文，未套用。');
        }
        const rules = validateStyles(result.styles, replaceHtml ? safeHtml : html);
        const beforeApply = JSON.parse(originalProject);
        const beforeContent = contentSignature();
        const originalImages = [...new DOMParser().parseFromString(editor.getHtml(), 'text/html').querySelectorAll('img')]
            .map(el => el.getAttribute('src') || '');
        applying = true;
        let appliedTarget = selected;
        let appliedTargets = [selected];
        try {
            if (classChanges) {
                // 排版修改保留原本的 GrapesJS 元件樹、自訂元件與子元件。
                const carouselOwners = [];
                for (const change of classChanges) {
                    const root = change.component.getEl();
                    const carousels = root ? [...root.children].filter(el => el.classList.contains('swiper')) : [];
                    const runtime = root?.ownerDocument.defaultView;
                    if (carousels.length && typeof runtime?.SwiperInit !== 'function')
                        throw new Error('目前元件沒有可用的輪播初始化功能，已保留原內容。');
                    for (const carousel of carousels) carousel.swiper?.destroy?.(true, true);
                    change.component.setClass(change.classes);
                    if (carousels.length) carouselOwners.push(change.component);
                }
                await waitForCanvasRender();
                for (const component of carouselOwners) {
                    const root = component.getEl();
                    const runtime = root?.ownerDocument.defaultView;
                    const carousels = root ? [...root.children].filter(el => el.classList.contains('swiper')) : [];
                    if (!runtime?.jQuery) throw new Error('輪播的執行環境不完整，已保留原內容。');
                    runtime.jQuery(root).data('isInit', false);
                    runtime.SwiperInit({ autoplay: false });
                    if (!carousels.length || carousels.some(el => !el.swiper || el.swiper.destroyed)) throw new Error('選取的輪播版型未初始化，已還原修改前內容。');
                }
            } else if (replaceHtml && entry.whole) {
                editor.setComponents(safeHtml);
                appliedTarget = editor.getWrapper(); appliedTargets = [];
            } else if (replaceHtml) {
                const parent = selected.parent();
                const at = parent.components().indexOf(selected);
                const replacement = new DOMParser().parseFromString(safeHtml, 'text/html');
                const replacementIds = new Set([...replacement.body.querySelectorAll('[id]')].map(el => el.id));
                const keepIds = [selected, ...selected.find('*')]
                    .map(component => component.getId()).filter(id => replacementIds.has(id));
                selected.remove({ keepIds });
                if (selected.parent()) throw new Error('無法替換選取區塊，已保留畫布。');
                const inserted = parent.append(safeHtml, { at });
                if (!inserted.length) throw new Error('元件沒有成功插入，已保留原內容。');
                appliedTargets = inserted;
                appliedTarget = inserted[0]; editor.select(inserted[0]);
            }
            for (const rule of rules) editor.Css.setRule(rule.selector, rule.properties, { addStyles: true });
            await waitForCanvasRender();
            if (destroyed) throw new Error('編輯器已關閉，已停止套用。');
            if (replaceHtml && !classChanges) {
                const text = markup => new DOMParser().parseFromString(markup, 'text/html').body.textContent.replace(/\s+/g, ' ').trim();
                const actualHtml = entry.whole ? editor.getWrapper().getInnerHTML() : appliedTargets.map(component => component.toHTML()).join('');
                if (text(actualHtml) !== text(safeHtml)) throw new Error('套用後的文字與修改內容不一致，已還原修改前內容。');
            }
            for (const rule of rules) {
                const tracks = rule.properties['grid-template-columns'];
                if (!tracks || ['none', 'initial', 'unset', 'inherit', 'revert'].includes(tracks)) continue;
                const boundary = appliedTarget.getEl();
                const elements = boundary ? [boundary, ...boundary.querySelectorAll('*')].filter(el => el.matches(rule.selector)) : [];
                if (!elements.length || elements.some(element => !['grid', 'inline-grid'].includes(element.ownerDocument.defaultView.getComputedStyle(element).display)))
                    throw new Error('排列樣式未在畫布生效，已還原修改前內容。');
            }
            const directory = appliedTarget.getEl();
            for (const list of directory ? [directory, ...directory.querySelectorAll('.catalog')] : []) {
                if (!list.matches('.catalog')) continue;
                const computed = list.ownerDocument.defaultView.getComputedStyle(list);
                if (!['grid', 'inline-grid'].includes(computed.display)) continue;
                const tracks = computed.gridTemplateColumns.split(' ').map(Number.parseFloat).filter(Number.isFinite);
                const cards = [...list.children].filter(el => el.matches('.template') && el.getBoundingClientRect().width > 0);
                if (tracks.length && cards.some(el => el.getBoundingClientRect().width < Math.min(...tracks) / 2))
                    throw new Error('目錄卡片寬度未正確套用，已還原修改前內容。');
            }
            const appliedImages = [...new DOMParser().parseFromString(editor.getHtml(), 'text/html').querySelectorAll('img')]
                .map(el => el.getAttribute('src') || '');
            for (const src of originalImages) {
                const index = appliedImages.indexOf(src);
                if (index < 0) throw new Error('套用後圖片不完整，已還原修改前內容。');
                appliedImages.splice(index, 1);
            }
            if (contentSignature() === beforeContent) throw new Error('這份修改沒有產生任何差異，畫面保持不變。');
            verifyRuntimeAssertions(appliedTarget.getEl(), result.runtimeAssertions, runtimeContext);
        } catch (error) {
            if (!destroyed) editor.loadProjectData(beforeApply);
            throw error;
        } finally { applying = false; }
        entry.applied = { kind: 'replace', before: beforeApply, after: textSignature() };
        const settings = Array.isArray(result.settingsActions) ? result.settingsActions[0] : null;
        if (settings) setTimeout(() => openSettings(settings), 0);
        return { message: '已套用到畫面，尚未儲存。請檢查桌面／手機預覽後，使用頁面原本的儲存功能。' };
    }

    // 在錨點（預設為擷取時選取的區塊）前後插入新區段，不動原有內容。
    async function applyInsert(entry, proposal, originalProject) {
        const safeHtml = validateHtml(proposal.html);
        if (proposal.position !== 'before' && proposal.position !== 'after') throw new Error('插入位置不正確，未套用。');
        const wrapper = editor.getWrapper();
        let anchor = entry.selected;
        if (proposal.anchorId) {
            if (!/^[A-Za-z_][A-Za-z0-9_-]*$/.test(proposal.anchorId)) throw new Error('插入位置不正確，未套用。');
            const scope = [entry.selected, ...entry.selected.find('*')];
            anchor = scope.find(component => component.getId() === proposal.anchorId);
            if (!anchor) throw new Error('找不到要插入的位置，請重新選取區塊再問一次。');
        }
        let parent, at;
        if (anchor === wrapper) { parent = wrapper; at = proposal.position === 'before' ? 0 : wrapper.components().length; }
        else {
            parent = anchor.parent();
            if (!parent) throw new Error('找不到要插入的位置，請重新選取區塊再問一次。');
            const index = parent.components().indexOf(anchor);
            at = proposal.position === 'before' ? index : index + 1;
        }
        const beforeApply = JSON.parse(originalProject);
        applying = true;
        let inserted = [];
        try {
            inserted = parent.append(safeHtml, { at });
            if (!inserted.length) throw new Error('新區段沒有成功插入，已保留原內容。');
            await waitForCanvasRender();
            if (destroyed) throw new Error('編輯器已關閉，已停止套用。');
            // 只比對文字本身：編輯器輸出 HTML 時會在標籤之間加換行，空白不同不算不一致。
            const text = markup => new DOMParser().parseFromString(markup, 'text/html').body.textContent.replace(/\s+/g, '');
            if (text(inserted.map(component => component.toHTML()).join('')) !== text(safeHtml))
                throw new Error('插入後的文字與修改內容不一致，已還原修改前內容。');
            editor.select(inserted[0]);
            inserted[0].getEl()?.scrollIntoView?.({ block: 'center', behavior: 'smooth' });
        } catch (error) {
            // 插入失敗時直接移除剛插入的元件（不重載整個專案），確保畫面真的回到原樣。
            if (!destroyed) {
                inserted.forEach(component => { if (component.parent()) component.remove(); });
                if (inserted.some(component => component.parent())) editor.loadProjectData(beforeApply);
            }
            throw error;
        } finally { applying = false; }
        entry.applied = { kind: 'insert', before: beforeApply, inserted, text: plainText(inserted.map(component => component.toHTML()).join('')) };
        return { message: '已插入到畫面，尚未儲存。請檢查桌面／手機預覽後，使用頁面原本的儲存功能。' };
    }

    function canUndo(captureId) { return !!captures.get(captureId)?.applied; }

    async function undo(captureId) {
        const entry = captures.get(captureId);
        if (!entry?.applied) throw new Error('這份修改尚未套用，不需要復原。');
        if (entry.applied.kind === 'insert') {
            // 新增的區段：只移除插入的那幾個元件，不動畫面其他地方的編輯。
            const { inserted } = entry.applied;
            if (inserted.some(component => !component.parent()))
                throw blocked('新增的區段已經被刪除或移動，不需要再復原。');
            if (plainText(inserted.map(component => component.toHTML()).join('')) !== entry.applied.text)
                throw blocked('新增的區段套用後又被修改過，為避免蓋掉你的編輯，請直接在編輯器刪除該區段，或用編輯器的復原（Ctrl+Z）。');
            if (inserted.includes(editor.getSelected())) editor.select(null);
            inserted.forEach(component => component.remove());
            entry.applied = null;
            return { message: '已移除新增的區段。' };
        }
        if (textSignature() !== entry.applied.after)
            throw blocked('套用之後畫面上的文字又有其他修改，為避免蓋掉你的編輯，請改用編輯器的復原（Ctrl+Z）。');
        editor.loadProjectData(entry.applied.before);
        entry.applied = null;
        return { message: '已復原，畫面回到修改前。' };
    }

    function openSettings(action) {
        if (destroyed || !action || !Object.hasOwn(settingCommands, action.kind) ||
            typeof action.targetId !== 'string' || !/^[a-zA-Z_][a-zA-Z0-9_-]*$/.test(action.targetId)) return;
        const components = editor.getWrapper().find(`#${action.targetId}`);
        const component = components.length === 1 ? components[0] : null;
        const command = settingCommands[action.kind];
        if (!component?.parent() || !editor.Commands.get(command)) return;
        try { editor.runCommand(command, { component, onClose: () => {}, onOpened: () => {}, force: true }); } catch { /* 使用元件原有設定功能 */ }
    }

    // The browser parser is the final authority before GrapesJS parses untrusted markup.
    async function waitForCanvasRender() {
        const frame = editor.Canvas.getWindow();
        await new Promise(resolve => {
            const timer = setTimeout(resolve, 250);
            frame.requestAnimationFrame(() => frame.requestAnimationFrame(() => { clearTimeout(timer); resolve(); }));
        });
    }
    function validateHtml(html) {
        if (typeof html !== 'string' || !html.trim()) throw new Error('AI 未回傳有效 HTML。');
        const doc = new DOMParser().parseFromString(html, 'text/html');
        const tags = new Set('SECTION ARTICLE HEADER FOOTER NAV DIV SPAN P H1 H2 H3 H4 H5 H6 UL OL LI A IMG PICTURE SOURCE STRONG EM B I U SMALL BR HR BLOCKQUOTE FIGURE FIGCAPTION TABLE THEAD TBODY TFOOT TR TH TD DL DT DD BUTTON'.split(' '));
        const attrs = new Set('id class title role alt href src sizes width height loading decoding target rel type colspan rowspan scope data-text'.split(' '));
        for (const el of doc.body.querySelectorAll('*')) {
            if (!tags.has(el.tagName)) throw new Error('AI HTML 包含不支援的元件。');
            for (const a of el.attributes) {
                if (el.tagName === 'A' && a.name === 'data-link-type' && a.value === 'link') continue;
                if (el.tagName === 'A' && a.name === 'data-link-value' && (a.value === '' ||
                    (!/[\x00-\x20\\]/.test(a.value) && !a.value.startsWith('//') && /^(?:\/(?!\/)|#|https:\/\/)/i.test(a.value)))) continue;
                if (!attrs.has(a.name) && !a.name.startsWith('aria-')) throw new Error('AI HTML 包含不支援的屬性。');
                if (['href', 'src'].includes(a.name)) {
                    const value = a.value.trim();
                    if (el.tagName === 'A' && a.name === 'href' && value === '') { el.removeAttribute('href'); continue; }
                    if (/[\x00-\x20\\]/.test(value) || value.startsWith('//') ||
                        !(value.startsWith('/') || value.startsWith('#') || /^https:\/\//i.test(value)))
                        throw new Error('AI HTML 包含不安全的連結。');
                }
            }
            if (el.tagName === 'A' && el.target === '_blank') el.rel = 'noopener noreferrer';
            if (el.tagName === 'BUTTON') el.type = 'button';
        }
        if (doc.head.children.length) throw new Error('AI HTML 不可包含外部樣式或頁面標頭。');
        return doc.body.innerHTML;
    }
    function validateStyles(rules, html) {
        if (!Array.isArray(rules) || rules.length > 100) throw new Error('AI 未提供有效 CSS 修改，請更新 MVC 與插件後重試。');
        const doc = new DOMParser().parseFromString(html, 'text/html');
        const ids = new Set([...doc.body.querySelectorAll('[id]')].map(el => el.id));
        const allowed = new Set('color background-color font-family font-size font-weight font-style line-height letter-spacing text-align text-decoration text-shadow -webkit-text-stroke -webkit-text-stroke-width -webkit-text-stroke-color paint-order margin margin-top margin-bottom margin-left margin-right padding padding-top padding-bottom padding-left padding-right border border-radius width max-width min-width height max-height display gap row-gap column-gap grid-template-columns grid-template-rows grid-auto-flow grid-column grid-row flex-direction flex-wrap flex-basis flex-grow flex-shrink justify-content align-items align-self justify-self order box-sizing object-fit object-position aspect-ratio'.split(' '));
        for (const rule of rules) {
            const directoryMatch = rule && /^#([a-zA-Z_][a-zA-Z0-9_-]*) > \.template$/.exec(rule.selector);
            const directoryList = directoryMatch && doc.getElementById(directoryMatch[1]);
            const directoryItems = directoryList?.matches('.catalog') && directoryList.closest('.catalog_frame');
            if (!rule || (!directoryItems && (!/^#[a-zA-Z_][a-zA-Z0-9_-]*$/.test(rule.selector) || !ids.has(rule.selector.slice(1)))) || !rule.properties ||
                Object.entries(rule.properties).some(([name, value]) => !allowed.has(name) || typeof value !== 'string' || value.length > 300 ||
                    !/^[\p{L}0-9\s#%.,()'"/*+-]+$/u.test(value) || /url|expression|javascript|import/i.test(value)))
                throw new Error('AI CSS 不符合安全或區塊範圍限制。');
        }
        return rules;
    }

    const entry = {
        isVisible: () => { const el = editor.getContainer?.(); return !destroyed && !!el?.isConnected && el.getClientRects().length > 0; },
        owns: captureId => captures.has(captureId),
        capture, apply, undo, canUndo
    };
    let unregister = null;
    const mount = () => {
        if (destroyed) return;
        // 編輯器工具列不另設 AI 按鈕，直接使用後台右下角的 AI 助理。
        unregister = registry.register(entry);
    };
    const activate = () => registry.activate(entry);
    editor.on('load', mount);
    editor.on('component:selected', activate);
    editor.on('destroy', () => {
        destroyed = true;
        editor.off('component:selected', activate);
        captures.clear();
        unregister?.();
    });
}
