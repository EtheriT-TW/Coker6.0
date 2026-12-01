Coker.extend({
    SiteCrawl: (function () {
        const root = "/api/SiteCrawl/";

        async function request(action, options = {}, websiteId) {
            const headers = new Headers(_c.Data.Header);
            headers.set("Content-Type", "application/json; charset=utf-8");
            if (options.method === "POST") {
                const tokens = await request("RequestToken?websiteId=" + encodeURIComponent(websiteId), { cache: "no-store" });
                if (!tokens?.token || !tokens.headerName) throw new Error("無法取得表單驗證權杖。");
                headers.set(tokens.headerName, tokens.token);
            }

            const response = await fetch(root + action, {
                ...options,
                headers
            });
            if (response.status === 204) return null;
            const data = await response.json().catch(() => null);
            if (!response.ok || !data) {
                const message = response.status === 403
                    ? "沒有網站匯入權限，或目前站台已切換。"
                    : data?.title || "無法取得網站匯入任務資料。";
                const validation = data?.errors && Object.values(data.errors).flat().join(" ");
                throw new Error(data?.message || validation || message);
            }
            return data;
        }

        function taskQuery(taskId, websiteId) {
            return new URLSearchParams({ taskId, websiteId }).toString();
        }

        return {
            // productLists：確認畫面標成商品的列表 key；menus：舊站主選單的勾選與路徑名稱 [{ key, include, routerName }]。
            start: (url, websiteId, productLists, menus) => request("Start?websiteId=" + encodeURIComponent(websiteId), {
                method: "POST", body: JSON.stringify({ url, productLists: productLists ?? [], menus: menus ?? [] })
            }, websiteId),
            detect: (url, websiteId) => request("Detect?websiteId=" + encodeURIComponent(websiteId), {
                method: "POST", body: JSON.stringify({ url })
            }, websiteId),
            // 確認畫面單列「重新建議」路徑名稱：page＝{ title, path, url, taken }，回傳 { name, message }。
            suggestRouterName: (websiteId, page) => request("SuggestRouterName?websiteId=" + encodeURIComponent(websiteId), {
                method: "POST", body: JSON.stringify(page)
            }, websiteId),
            latest: websiteId => request("Latest?websiteId=" + encodeURIComponent(websiteId)),
            getStatus: (taskId, websiteId) => request("GetStatus?" + taskQuery(taskId, websiteId)),
            pending: (taskId, websiteId) => request("Pending?" + taskQuery(taskId, websiteId), { cache: "no-store" }),
            applyConflicts: (taskId, websiteId, overwrite) => request("ApplyConflicts?" + taskQuery(taskId, websiteId), {
                method: "POST", body: JSON.stringify({ overwrite })
            }, websiteId),
            unpublish: (taskId, websiteId, selected) => request("Unpublish?" + taskQuery(taskId, websiteId), {
                method: "POST", body: JSON.stringify({ selected })
            }, websiteId),
            cancel: (taskId, websiteId) => request("Cancel?" + taskQuery(taskId, websiteId), { method: "POST" }, websiteId)
        };
    })()
});
