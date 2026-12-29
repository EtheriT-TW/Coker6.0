// 前台檔案網址是 /upload/檔案，後台要多一層站台代號才讀得到（/upload/站台代號/檔案）。
// 從前台複製的內容在這裡補上站台代號；發布時後端會再換回前台網址。
// 一般頁面連結（例如 /about）是給前台用的，不能改。
const recheckMissingAfter = 60 * 1000;
const checkTimeout = 8000;

// 給人看的文字不是網址，即使內容像路徑也不處理。
const textAttributes = new Set(['alt', 'title', 'aria-label', 'data-text', 'placeholder']);

export function frontUploadPathPlugin(editor) {
    const hostWindow = typeof window === 'undefined' ? null : window;
    const hostDocument = hostWindow?.document;
    if (!hostDocument) return;

    const found = new Set();
    const missing = new Map();
    let timer = null;
    let running = Promise.resolve();

    const getOrgName = () => String(
        hostDocument.querySelector('meta[name="coker-org-name"]')?.getAttribute('content')
        || hostWindow.OrgName
        || editor.Canvas?.getWindow?.()?.OrgName
        || ''
    ).trim().replace(/^\/+|\/+$/g, '');

    // 只換後台確實有的檔案；其他站台或已不存在的檔案維持原樣。
    const exists = async path => {
        if (found.has(path)) return true;
        if (Date.now() - (missing.get(path) ?? -Infinity) < recheckMissingAfter) return false;
        try {
            const response = await fetch(path, {
                method: 'HEAD',
                credentials: 'same-origin',
                signal: AbortSignal.timeout(checkTimeout)
            });
            if (response.ok && !response.redirected) {
                found.add(path);
                return true;
            }
        } catch {
            // 連線失敗視同找不到，稍後再檢查。
        }
        missing.set(path, Date.now());
        return false;
    };

    const convert = async () => {
        const orgName = getOrgName();
        if (!orgName) return;

        const candidates = new Set();
        rewriteCanvas(editor, path => {
            const target = toBackendUploadPath(path, orgName);
            if (target) candidates.add(target);
            return path;
        });
        if (!candidates.size) return;

        const available = new Set();
        await Promise.all([...candidates].map(async path => {
            if (await exists(path)) available.add(path);
        }));
        if (!available.size) return;

        // 不列入復原紀錄，否則按復原只會退回讀不到的網址。
        editor.UndoManager.skip(() => rewriteCanvas(editor, path => {
            const target = toBackendUploadPath(path, orgName);
            return target && available.has(target) ? target : path;
        }));
    };

    const run = () => {
        clearTimeout(timer);
        timer = null;
        running = running.then(convert).catch(error => console.warn('前台檔案網址轉換失敗', error));
        return running;
    };

    const schedule = () => {
        clearTimeout(timer);
        timer = setTimeout(run, 100);
    };

    // 其他功能要列出或檢查畫布圖片前，先等網址換好。
    editor.cokerFrontUploadPaths = { settled: () => timer ? run() : running };

    editor.on([
        'load',
        'component:add',
        'component:update:attributes',
        'component:update:src',
        'component:update:content',
        'component:styleUpdate',
        'style:property:update',
        'rte:disable'
    ].join(' '), schedule);
}

export function toBackendUploadPath(value, orgName) {
    const match = /^(?:\/|(?:\.{1,2}\/)*)upload\/([^/].*)$/i.exec(String(value || '').trim());
    if (!match || /(^|\/)\.\.(\/|$)/.test(match[1])) return null;
    const prefix = `${orgName}/`;
    const hasOrgName = match[1].toLowerCase().startsWith(prefix.toLowerCase());
    const target = `/upload/${prefix}${hasOrgName ? match[1].slice(prefix.length) : match[1]}`;
    return target === value ? null : target;
}

function rewriteCanvas(editor, replace) {
    editor.getWrapper?.()?.onAll?.(component => {
        const updated = {};
        Object.entries(component.get('attributes') || {}).forEach(([name, value]) => {
            if (typeof value !== 'string' || textAttributes.has(name)) return;
            const next = rewriteAttribute(name, value, replace);
            if (next !== value) updated[name] = next;
        });
        if (Object.keys(updated).length) component.addAttributes(updated);

        ['src', 'poster'].forEach(name => {
            const value = component.get(name);
            if (typeof value !== 'string') return;
            const next = rewriteAttribute(name, value, replace);
            if (next !== value) component.set(name, next);
        });

        const content = component.get('content');
        if (typeof content === 'string') {
            const next = rewriteEmbedded(content, replace);
            if (next !== content) component.set('content', next);
        }
    });

    editor.CssComposer?.getAll?.().forEach(rule => {
        const style = rule.getStyle?.() || {};
        const updated = {};
        Object.entries(style).forEach(([name, value]) => {
            const next = Array.isArray(value)
                ? value.map(item => rewriteCssUrls(item, replace))
                : rewriteCssUrls(value, replace);
            if (String(next) !== String(value)) updated[name] = next;
        });
        if (Object.keys(updated).length) rule.setStyle({ ...style, ...updated });
    });
}

function rewriteAttribute(name, value, replace) {
    if (!/upload\//i.test(value)) return value;
    if (name === 'srcset' || name === 'data-srcset') {
        return value.replace(/(^|,\s*)([^\s,]+)/g, (_, before, path) => before + replace(path));
    }
    const whole = replace(value);
    return whole === value ? rewriteEmbedded(value, replace) : whole;
}

// 樣式、設定 JSON 或 HTML 片段：處理 url(...) 與引號內的網址。
function rewriteEmbedded(value, replace) {
    if (!/upload\//i.test(value)) return value;
    return rewriteCssUrls(value, replace)
        .replace(/(["'])(\/upload\/[^"'<>\\]+)(?=["'\\])/gi, (_, quote, path) => quote + replace(path));
}

function rewriteCssUrls(value, replace) {
    if (typeof value !== 'string' || !/upload\//i.test(value)) return value;
    return value.replace(/url\(\s*(['"]?)(.*?)\1\s*\)/gi, (all, quote, path) => {
        const next = replace(path);
        return next === path ? all : `url(${quote}${next}${quote})`;
    });
}
