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
            const clearing = action.startsWith("Restore?") && !new URLSearchParams(action.split("?")[1]).has("versionId");
            if (response.status === 204 && !clearing) return null;
            const data = await response.json().catch(() => null);
            if (clearing && (response.status >= 500 || (response.ok && !Number.isInteger(data?.deleted)))) {
                const error = new Error(data?.message || `清除請求未收到有效結果（HTTP ${response.status}）。`);
                error.clearOutcomeUnknown = true;
                throw error;
            }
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

        function restoreQuery(websiteId, versionId) {
            const query = new URLSearchParams({ websiteId });
            if (versionId != null) query.set("versionId", versionId);
            return query.toString();
        }

        return {
            // productLists：確認畫面標成商品的列表 key；menus：舊站主選單的勾選與路徑名稱 [{ key, include, routerName }]；adjustments：勾選的建議調整 id。
            start: (url, websiteId, productLists, menus, adjustments) => request("Start?websiteId=" + encodeURIComponent(websiteId), {
                method: "POST", body: JSON.stringify({ url, productLists: productLists ?? [], menus: menus ?? [], adjustments: adjustments ?? [] })
            }, websiteId),
            detect: (url, websiteId) => request("Detect?websiteId=" + encodeURIComponent(websiteId), {
                method: "POST", body: JSON.stringify({ url })
            }, websiteId),
            // 確認畫面單列「重新建議」路徑名稱：page＝{ title, path, url, taken }，回傳 { name, message }。
            suggestRouterName: (websiteId, page) => request("SuggestRouterName?websiteId=" + encodeURIComponent(websiteId), {
                method: "POST", body: JSON.stringify(page)
            }, websiteId),
            // 已匯入過的來源網址 { url }，還沒匯入時 url 為 null。
            source: websiteId => request("Source?websiteId=" + encodeURIComponent(websiteId), { cache: "no-store" }),
            latest: websiteId => request("Latest?websiteId=" + encodeURIComponent(websiteId)),
            getStatus: (taskId, websiteId) => request("GetStatus?" + taskQuery(taskId, websiteId)),
            pending: (taskId, websiteId) => request("Pending?" + taskQuery(taskId, websiteId), { cache: "no-store" }),
            applyConflicts: (taskId, websiteId, overwrite) => request("ApplyConflicts?" + taskQuery(taskId, websiteId), {
                method: "POST", body: JSON.stringify({ overwrite })
            }, websiteId),
            unpublish: (taskId, websiteId, selected) => request("Unpublish?" + taskQuery(taskId, websiteId), {
                method: "POST", body: JSON.stringify({ selected })
            }, websiteId),
            // 匯入紀錄 { rows }；versionId 為 null＝清除所有匯入資料，有值＝還原到該版本之前；selected：勾選要一併處理的項目 id。
            history: websiteId => request("History?" + restoreQuery(websiteId, null), { cache: "no-store" }),
            // 舊網址對照 { rows: [{ oldUrl, kind, newUrl }], total, page, pageCount }；newUrl 為 null＝目的地已失效；kind 空字串＝全部。
            oldUrls: (websiteId, keyword, kind, page) => request("OldUrls?"
                + new URLSearchParams({ websiteId, keyword, page, ...(kind && { kind }) }), { cache: "no-store" }),
            restorePreview: (websiteId, versionId) => request("RestorePreview?" + restoreQuery(websiteId, versionId), { cache: "no-store" }),
            restore: (websiteId, versionId, selected) => request("Restore?" + restoreQuery(websiteId, versionId), {
                method: "POST", body: JSON.stringify({ selected })
            }, websiteId),
            // 清除全站資料與還原全站清除：在背景執行，回傳 { taskId }，用 dataClearStatus 查進度（taskId 不給＝最近一次）。
            fullClearPreview: websiteId => request("FullClearPreview?" + restoreQuery(websiteId, null), { cache: "no-store" }),
            fullClear: (websiteId, confirmName) => request("FullClear?" + restoreQuery(websiteId, null), {
                method: "POST", body: JSON.stringify({ confirmName })
            }, websiteId),
            // 只清除指定類別；targets：1 文章、2 商品、4 檔案的加總。還原和全站清除用同一組。
            partialClearPreview: (websiteId, targets) => request("PartialClearPreview?" + new URLSearchParams({ websiteId, targets }), { cache: "no-store" }),
            partialClear: (websiteId, targets, confirmName, confirmInUseFiles) => request("PartialClear?" + restoreQuery(websiteId, null), {
                method: "POST", body: JSON.stringify({ targets, confirmName, confirmInUseFiles })
            }, websiteId),
            fullRestorePreview: (websiteId, versionId) => request("FullRestorePreview?" + restoreQuery(websiteId, versionId), { cache: "no-store" }),
            fullRestore: (websiteId, versionId, selected) => request("FullRestore?" + restoreQuery(websiteId, versionId), {
                method: "POST", body: JSON.stringify({ selected })
            }, websiteId),
            dataClearStatus: (websiteId, taskId) => {
                const query = new URLSearchParams({ websiteId });
                if (taskId != null) query.set("taskId", taskId);
                return request("DataClearStatus?" + query.toString(), { cache: "no-store" });
            },
            cancel: (taskId, websiteId) => request("Cancel?" + taskQuery(taskId, websiteId), { method: "POST" }, websiteId)
        };
    })()
});
