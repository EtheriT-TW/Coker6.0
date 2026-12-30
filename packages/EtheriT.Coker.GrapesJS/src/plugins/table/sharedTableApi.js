/* 我的表格的後台 API；同一個畫布裡，相同的表格只讀一次 */
export function createSharedTableApi() {
    const loaded = new Map();

    const request = async (action, { query = '', body } = {}) => {
        const websiteId = document.querySelector('meta[name="coker-website-id"]')?.content;
        let response;
        try {
            response = await fetch(`/api/SharedTable/${action}${query}`, {
                method: body ? 'POST' : 'GET',
                credentials: 'same-origin',
                headers: {
                    ...(body ? { 'Content-Type': 'application/json' } : {}),
                    ...(websiteId ? { 'X-Coker-Website-Id': websiteId } : {})
                },
                body: body ? JSON.stringify(body) : undefined
            });
        } catch {
            throw new Error('連線失敗，請再試一次。');
        }
        if (response.status === 404 && action === 'Get') return null;
        const result = await response.json().catch(() => null);
        // 登入逾時會被導到登入頁，拿到的不是 JSON
        if (!response.ok || !result) throw new Error(result?.error || '讀取失敗，請重新整理後再試。');
        return result;
    };
    const send = async (action, body) => {
        const result = await request(action, { body });
        if (!result.success) throw new Error(result.error || '儲存失敗，請再試一次。');
        return result.object;
    };
    const byKey = key => ({ query: `?key=${encodeURIComponent(key)}` });

    return {
        list: () => request('List'),
        usage: key => request('Usage', byKey(key)),
        /* maxAge：讀過超過這個時間（毫秒）就重新讀取 */
        get(key, { fresh = false, maxAge = Infinity } = {}) {
            if (fresh || !loaded.has(key) || Date.now() - loaded.get(key).time > maxAge) {
                const task = request('Get', byKey(key));
                task.time = Date.now();
                loaded.set(key, task);
                task.catch(() => loaded.delete(key));
            }
            return loaded.get(key);
        },
        async save(table) {
            const { key } = await send('Save', table);
            loaded.delete(key);
            return key;
        },
        rename: async (key, title) => { await send('Rename', { key, title }); loaded.delete(key); },
        remove: async key => { await send('Delete', { key }); loaded.delete(key); }
    };
}
