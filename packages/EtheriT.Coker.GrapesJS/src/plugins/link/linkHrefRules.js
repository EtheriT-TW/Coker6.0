/*
 * 一般連結的網址整理，規則與前台 Web.Public/Helpers/BareLinkHtml.cs 相同：
 * 沒有開頭斜線或協定的輸入（Medicalinfo、www.example.com、07-1234567）
 * 會被瀏覽器接在目前網址後面，在較深的頁面變成 404。
 */
const schemePattern = /^[a-z][a-z0-9+.\-]*:/i;
const phonePattern = /^\+?[\d\-\s()#]{6,}$/;
const emailPattern = /^[^@\s/]+@[^@\s/]+\.[a-z]{2,}$/i;
const domainPattern = /^(?:[a-z0-9](?:[a-z0-9\-]*[a-z0-9])?\.)+[a-z]{2,}(?::\d+)?(?:[/?#].*)?$/i;
const routePattern = /^[\p{L}\p{N}_\-]+(?:[/?#].*)?$/u;

export function getLinkOrgName() {
    const root = globalThis.document;
    return String(
        root?.querySelector?.('meta[name="coker-org-name"]')?.getAttribute('content')
        || globalThis.OrgName
        || ''
    ).trim().replace(/^\/+|\/+$/g, '');
}

/** 回傳實際要寫入 href 的網址；不需要修正時原樣回傳。 */
export function normalizeLinkHref(value, orgName = getLinkOrgName()) {
    const text = String(value || '').trim();
    if (!text || '/#?.{'.includes(text[0]) || schemePattern.test(text)) return text;
    if (emailPattern.test(text)) return `mailto:${text}`;
    if (phonePattern.test(text) && (text.match(/\d/g) || []).length >= 6) {
        return `tel:${text.replace(/[^\d+#]/g, '')}`;
    }
    if (domainPattern.test(text)) return `https://${text}`;
    const org = String(orgName || '').trim().replace(/^\/+|\/+$/g, '');
    if (org && routePattern.test(text)) return `/${org}/${text}`;
    return text;
}
