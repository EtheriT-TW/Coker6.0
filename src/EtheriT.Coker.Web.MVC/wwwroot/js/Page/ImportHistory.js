// 網站匯入的「清除所有匯入資料」確認視窗（由 SiteDataClear.js 的「清除站台資料」選擇後開啟），以及側欄的「匯入紀錄」與「舊網址對照」分頁。
// 由 Page/Index.js 的 PageReady 呼叫。
function initializeSiteImportHistory() {
    const panel = document.getElementById("SiteCrawlOffcanvas");
    const modalElement = document.getElementById("SiteImportRestoreModal");
    if (!panel || !modalElement) return;

    const part = name => document.getElementById("siteImportRestore" + name);
    const historyRows = document.getElementById("siteImportHistoryRows");
    const historyMessage = document.getElementById("siteImportHistoryMessage");
    const modal = new bootstrap.Modal(modalElement);
    const websiteId = panel.dataset.websiteId;
    // 目前確認視窗要做的事：{ versionId, label }，versionId 為 null＝清除。
    let target;
    let saving = false;
    // 完成後還有訊息要看時，按鈕改成「完成」，按下才重新載入。
    let finished = false;

    function element(tag, className, text) {
        const node = document.createElement(tag);
        node.className = className;
        if (text != null) node.textContent = text;
        return node;
    }

    function askRow(item) {
        const row = element("li", "list-group-item");
        const check = element("div", "form-check mb-0");
        const input = element("input", "form-check-input");
        input.type = "checkbox";
        input.id = "siteImportAsk-" + item.id;
        input.value = item.id;
        const label = element("label", "form-check-label", `${item.action}｜${item.kind}｜${item.title}`);
        label.htmlFor = input.id;
        check.append(input, label, element("div", "small text-body-secondary", item.reason));
        row.append(check);
        return row;
    }

    function keptRow(item) {
        const row = element("li", "list-group-item", `${item.kind}｜${item.title}`);
        row.append(element("div", "small text-body-secondary", item.reason));
        return row;
    }

    const askChecks = () => [...part("AskRows").querySelectorAll("input")];

    async function openModal(next) {
        target = next;
        const isClear = next.versionId === null;
        part("Title").textContent = isClear ? "清除所有匯入資料" : `還原到「${next.label}」`;
        part("Submit").textContent = isClear ? "確認清除" : "確認還原";
        part("Submit").disabled = true;
        part("Error").textContent = "";
        part("Loading").classList.remove("d-none");
        part("Content").classList.add("d-none");
        modal.show();
        try {
            const preview = await co.SiteCrawl.restorePreview(websiteId, next.versionId);
            // 等待期間使用者可能已改開另一個。
            if (target !== next) return;
            part("Summary").textContent = `將刪除 ${preview.deleteCount} 筆、還原 ${preview.restoreCount} 筆`
                + (preview.ask.length > 0 ? `，另有 ${preview.ask.length} 筆請選擇。` : "。");
            const files = [
                preview.fileRecycleCount > 0 ? `匯入的圖片與附件 ${preview.fileRecycleCount} 個，沒有在使用的移到資源回收桶` : "",
                preview.fileRestoreCount > 0 ? `從資源回收桶還原圖片與附件 ${preview.fileRestoreCount} 個` : ""
            ].filter(Boolean);
            part("Files").textContent = files.join("；") + (files.length > 0 ? "。" : "");
            part("Files").classList.toggle("d-none", files.length === 0);
            part("AskRows").replaceChildren(...preview.ask.map(askRow));
            part("Ask").classList.toggle("d-none", preview.ask.length === 0);
            part("KeptRows").replaceChildren(...preview.kept.map(keptRow));
            part("Kept").classList.toggle("d-none", preview.kept.length === 0);
            part("Content").classList.remove("d-none");
            part("Submit").disabled = false;
        } catch (error) {
            if (target === next) part("Error").textContent = error.message;
        } finally {
            if (target === next) part("Loading").classList.add("d-none");
        }
    }

    async function submit() {
        if (finished) {
            window.location.reload();
            return;
        }
        if (saving || !target) return;
        saving = true;
        part("Submit").disabled = true;
        part("Submit").textContent = "處理中…";
        part("Error").textContent = "";
        try {
            const selected = askChecks().filter(x => x.checked).map(x => x.value);
            const result = await co.SiteCrawl.restore(websiteId, target.versionId, selected);
            // 選單、來源網址、匯入結果都變了，整頁重新載入最單純。
            if (!(result?.filesMissing > 0)) {
                window.location.reload();
                return;
            }
            saving = false;
            finished = true;
            part("Content").classList.add("d-none");
            part("Error").textContent = `已完成，但有 ${result.filesMissing} 個圖片或附件已不在資源回收桶，無法還原。`;
            part("Submit").textContent = "完成";
            part("Submit").disabled = false;
        } catch (error) {
            saving = false;
            if (target.versionId === null && (error.clearOutcomeUnknown || error instanceof TypeError)) {
                finished = true;
                part("Content").classList.add("d-none");
                part("Error").textContent = "無法確認清除結果，請重新載入後查看匯入紀錄，避免重複清除。"
                    + (error.clearOutcomeUnknown ? " " + error.message : "");
                part("Submit").textContent = "重新載入";
                part("Submit").disabled = false;
                return;
            }
            part("Error").textContent = error.message;
            part("Submit").textContent = target.versionId === null ? "確認清除" : "確認還原";
            part("Submit").disabled = false;
        }
    }

    // 側欄和視窗都會鎖住焦點，先關側欄再開視窗。
    function afterPanelHidden(open) {
        panel.addEventListener("hidden.bs.offcanvas", open, { once: true });
        bootstrap.Offcanvas.getOrCreateInstance(panel).hide();
    }

    // isCurrent：最新一列。全站清除與還原沒有新增／更新筆數；全站清除之前的版本沒有還原按鈕。
    function historyRow(item, isCurrent) {
        const row = element("li", "list-group-item");
        const grid = element("div", "row g-2 align-items-center");
        const info = element("div", "col-12 col-sm");
        info.append(element("div", "fw-semibold", item.label));
        if (item.time) {
            const details = [new Date(item.time).toLocaleString("zh-TW", { hour12: false }), item.userName,
                item.isFull ? "" : `新增 ${item.created}、更新 ${item.updated}`].filter(Boolean);
            info.append(element("div", "small text-body-secondary", details.join("　")));
        }
        const action = element("div", "col-12 col-sm-auto d-flex flex-wrap gap-2");
        if (item.fullRestoreId) {
            const button = element("button", "btn btn-outline-danger btn-sm", "還原全站資料");
            button.type = "button";
            button.addEventListener("click", () =>
                afterPanelHidden(() => window.siteDataClear?.openRestore(item.fullRestoreId, item.label)));
            action.append(button);
        }
        if (isCurrent) {
            action.append(element("span", "badge text-bg-primary", "目前版本"));
        } else if (item.restoreId) {
            const button = element("button", "btn btn-outline-danger btn-sm", "還原到這個版本");
            button.type = "button";
            button.addEventListener("click", () =>
                afterPanelHidden(() => openModal({ versionId: item.restoreId, label: item.label })));
            action.append(button);
        }
        grid.append(info, action);
        row.append(grid);
        return row;
    }

    async function loadHistory() {
        historyMessage.textContent = "載入中…";
        historyRows.replaceChildren();
        try {
            const result = await co.SiteCrawl.history(websiteId);
            historyRows.replaceChildren(...result.rows.map((row, index) => historyRow(row, index === 0)));
            historyMessage.textContent = result.rows.length === 0 ? "還沒有匯入紀錄，下一次匯入後就會出現。" : "";
        } catch (error) {
            historyMessage.textContent = error.message;
        }
    }

    const oldUrl = name => document.getElementById("siteOldUrl" + name);
    const oldUrlKinds = { Menu: "頁面", Article: "文章", Product: "商品", File: "檔案" };
    let oldUrlPage = 1;
    // 連續搜尋或換頁時，只顯示最後一次的結果。
    let oldUrlRequest = 0;

    // 中文網址還原成看得懂的文字；舊站若用 Big5 編碼會解不開，照原樣顯示。
    function readableUrl(url) {
        try {
            return decodeURI(url);
        } catch {
            return url;
        }
    }

    function urlLine(label, url) {
        const line = element("div", "justify-content-start text-break");
        // 站台沒設定主要網址時只有路徑，不做成連結，以免連到後台。
        const value = element(/^https?:/i.test(url) ? "a" : "span", "", readableUrl(url));
        if (value.tagName === "A") {
            value.href = url;
            value.target = "_blank";
            value.rel = "noopener noreferrer";
        }
        line.append(element("span", "flex-shrink-0 text-body-secondary me-1", label), value);
        return line;
    }

    function oldUrlRow(item) {
        const row = element("li", "list-group-item");
        row.append(element("span", "badge text-bg-secondary mb-1", oldUrlKinds[item.kind] ?? item.kind), urlLine("舊", item.oldUrl),
            item.newUrl ? urlLine("新", item.newUrl)
                : element("div", "text-danger", "新頁面或檔案已刪除、下架或不在上架期間，訪客會看到 404。"));
        return row;
    }

    async function loadOldUrls(page) {
        const current = ++oldUrlRequest;
        oldUrl("Message").textContent = "載入中…";
        oldUrl("Rows").replaceChildren();
        oldUrl("Prev").disabled = oldUrl("Next").disabled = true;
        try {
            const result = await co.SiteCrawl.oldUrls(websiteId, oldUrl("Keyword").value.trim(), oldUrl("Kind").value, page);
            if (current !== oldUrlRequest) return;
            oldUrlPage = result.page;
            oldUrl("Rows").replaceChildren(...result.rows.map(oldUrlRow));
            oldUrl("Message").textContent = result.total === 0 ? "沒有符合的舊網址。匯入舊站後才會有對照。"
                : `共 ${result.total} 筆，第 ${result.page}／${result.pageCount} 頁`;
            oldUrl("Prev").disabled = result.page <= 1;
            oldUrl("Next").disabled = result.page >= result.pageCount;
        } catch (error) {
            if (current === oldUrlRequest) oldUrl("Message").textContent = error.message;
        }
    }

    const tabs = [...panel.querySelectorAll("[data-crawl-tab]")];
    function showTab(name) {
        tabs.forEach(tab => {
            const active = tab.dataset.crawlTab === name;
            tab.classList.toggle("active", active);
            tab.setAttribute("aria-pressed", String(active));
        });
        panel.querySelectorAll("[data-crawl-view]").forEach(view =>
            view.classList.toggle("d-none", view.dataset.crawlView !== name));
        if (name === "history") void loadHistory();
        if (name === "oldUrls") void loadOldUrls(1);
    }

    tabs.forEach(tab => tab.addEventListener("click", () => showTab(tab.dataset.crawlTab)));
    oldUrl("Form").addEventListener("submit", event => {
        event.preventDefault();
        void loadOldUrls(1);
    });
    oldUrl("Kind").addEventListener("change", () => void loadOldUrls(1));
    oldUrl("Prev").addEventListener("click", () => void loadOldUrls(oldUrlPage - 1));
    oldUrl("Next").addEventListener("click", () => void loadOldUrls(oldUrlPage + 1));
    panel.addEventListener("show.bs.offcanvas", () => showTab("import"));
    part("All").addEventListener("click", () => askChecks().forEach(x => { x.checked = true; }));
    part("None").addEventListener("click", () => askChecks().forEach(x => { x.checked = false; }));
    part("Submit").addEventListener("click", submit);
    // 處理到一半不能關閉，以免以為已取消。
    modalElement.addEventListener("hide.bs.modal", event => { if (saving) event.preventDefault(); });
    modalElement.addEventListener("hidden.bs.modal", () => { if (finished) window.location.reload(); });
    window.siteImportHistory = { openClear: () => openModal({ versionId: null }) };
}
