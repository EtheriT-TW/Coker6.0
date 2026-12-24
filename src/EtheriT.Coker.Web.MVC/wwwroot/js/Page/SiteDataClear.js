// 「清除站台資料」：選擇只清除網站爬蟲匯入的資料（交給 ImportHistory.js）、
// 只清除指定類別（文章、商品、檔案）或清除全站，以及「匯入紀錄」裡的還原。清除與還原在伺服器背景執行，這裡輪詢進度。由 Page/Index.js 的 PageReady 呼叫。
function initializeSiteDataClear() {
    const panel = document.getElementById("SiteCrawlOffcanvas");
    const modalElement = document.getElementById("SiteDataClearModal");
    const button = document.getElementById("SiteImportClear");
    if (!panel || !modalElement || !button) return;

    const POLL_MS = 2000;
    const part = name => document.getElementById("siteDataClear" + name);
    const modal = new bootstrap.Modal(modalElement);
    const websiteId = panel.dataset.websiteId;
    const TARGET_FILE = 4;
    const sections = ["Choose", "Loading", "Preview", "Progress", "Done"];
    // choose：選模式；clear／restore：預覽待確認；running：背景處理中；done：已結束，關閉後重新載入。
    let stage = "choose";
    let mode = "clear";
    // 指定類別的加總（1 文章、2 商品、4 檔案），0＝清除全站。
    let targets = 0;
    let restoreVersionId = null;
    let siteTitle = "";
    let pollTimer = null;
    let starting = false;

    function element(tag, className, text) {
        const node = document.createElement(tag);
        node.className = className;
        if (text != null) node.textContent = text;
        return node;
    }

    function show(name) {
        sections.forEach(section => part(section).classList.toggle("d-none", section !== name));
    }

    function setSubmit(text, enabled, visible = true) {
        part("Submit").textContent = text;
        part("Submit").disabled = !enabled;
        part("Submit").classList.toggle("d-none", !visible);
    }

    function resetView(title) {
        stopPolling();
        part("Title").textContent = title;
        part("Error").textContent = "";
        part("Cancel").textContent = "取消";
        part("Ask").classList.add("d-none");
        part("Confirm").classList.add("d-none");
        part("InUse").classList.add("d-none");
        part("InUseConfirm").checked = false;
        part("Warnings").classList.add("d-none");
        part("Name").value = "";
    }

    // 依分組列出筆數：手機一欄、sm 以上兩欄。
    function renderGroups(items) {
        const groups = new Map();
        items.forEach(item => {
            if (!groups.has(item.group)) groups.set(item.group, []);
            groups.get(item.group).push(item);
        });
        part("Groups").replaceChildren(...[...groups].map(([name, rows]) => {
            const column = element("div", "col-12 col-sm-6");
            const card = element("div", "border rounded p-2 h-100");
            const list = element("ul", "list-unstyled small mb-0");
            rows.forEach(row => list.append(element("li", "", `${row.label}　${row.count.toLocaleString("zh-TW")} 筆`)));
            card.append(element("div", "fw-semibold mb-1", name), list);
            column.append(card);
            return column;
        }));
    }

    async function hasImportData() {
        try {
            return Boolean((await co.SiteCrawl.source(websiteId))?.url);
        } catch {
            return false;
        }
    }

    // 還有清除或還原在處理時，直接顯示進度，不讓使用者再開一個。
    async function resumeRunning() {
        try {
            const status = await co.SiteCrawl.dataClearStatus(websiteId);
            if (status && (status.status === "Queued" || status.status === "Running")) {
                mode = JSON.parse(status.resultJson || "{}").mode === "restore" ? "restore" : "clear";
                resetView(mode === "restore" ? "還原站台資料" : "清除站台資料");
                track(status.taskId);
                return true;
            }
        } catch {
            // 查不到進度時照一般流程開啟。
        }
        return false;
    }

    async function openChoose() {
        resetView("清除站台資料");
        stage = "choose";
        show("Choose");
        part("ModeImport").checked = false;
        part("ModeFull").checked = false;
        part("ModePartial").checked = false;
        targetChecks().forEach(x => { x.checked = false; });
        part("Targets").classList.add("d-none");
        setSubmit("下一步", false);
        modal.show();
        if (await resumeRunning()) return;
        const hasImport = await hasImportData();
        part("ModeImport").disabled = !hasImport;
        part("ImportNote").classList.toggle("d-none", hasImport);
    }

    const clearsFiles = () => (targets & TARGET_FILE) !== 0;
    const targetChecks = () => [...part("Targets").querySelectorAll("input")];
    const selectedTargets = () => targetChecks().filter(x => x.checked).reduce((sum, x) => sum + Number(x.value), 0);

    function updateChoice() {
        const partial = part("ModePartial").checked;
        part("Targets").classList.toggle("d-none", !partial);
        setSubmit("下一步", partial ? selectedTargets() > 0 : part("ModeImport").checked || part("ModeFull").checked);
    }

    // 指定類別的檔案說明與警告：有勾檔案時全部清除（含使用中），沒勾時只移走這些資料用到的。
    function renderPartialNotes(preview) {
        const format = value => value.toLocaleString("zh-TW");
        const hasFiles = clearsFiles();
        if (hasFiles) part("Summary").textContent = "將清除以下資料：";
        part("Files").textContent = hasFiles
            ? `圖片與附件 ${format(preview.fileCount)} 個移到資源回收桶。`
            : "只有這些資料在用的圖片與附件會移到資源回收桶，其他地方還在用的會保留。";
        part("InUse").classList.toggle("d-none", !hasFiles);
        part("InUseText").textContent = `將清除全部 ${format(preview.fileCount)} 個檔案，其中 ${format(preview.inUseFileCount)} 個正在使用中。`;
        part("InUseDays").textContent = `${preview.retentionDays} 天內可以還原，超過後會永久刪除，無法救回。`;
        const warnings = [
            preview.openOrders > 0 ? `有 ${format(preview.openOrders)} 筆未完成的訂單包含這些商品。清除後，客人重新付款時可能查不到商品，取消訂單也不會補回庫存。` : "",
            preview.campaigns > 0 ? `有 ${format(preview.campaigns)} 個行銷活動指定了這些商品，活動會保留，但找不到對應的商品。` : ""
        ].filter(Boolean);
        part("Warnings").replaceChildren(...warnings.map(text => element("li", "", text)));
        part("Warnings").classList.toggle("d-none", warnings.length === 0);
    }

    async function openClearPreview(selected) {
        stage = "clear";
        mode = "clear";
        targets = selected;
        part("Error").textContent = "";
        show("Loading");
        setSubmit("確認清除", false);
        try {
            const preview = targets > 0
                ? await co.SiteCrawl.partialClearPreview(websiteId, targets)
                : await co.SiteCrawl.fullClearPreview(websiteId);
            if (stage !== "clear") return;
            siteTitle = preview.siteTitle;
            renderGroups(preview.items);
            const total = preview.items.reduce((sum, item) => sum + item.count, 0);
            part("Summary").textContent = total > 0 ? `將清除以下資料，共 ${total.toLocaleString("zh-TW")} 筆：` : "網站目前沒有可清除的資料。";
            part("Files").textContent = `圖片與附件 ${preview.fileCount.toLocaleString("zh-TW")} 個移到資源回收桶。`;
            part("Notice").textContent = `清除後 ${preview.retentionDays} 天內可以從「網站爬蟲匯入」的「匯入紀錄」還原；`
                + "超過後資源回收桶的檔案會永久刪除，就不能再還原。權限、後台帳號與會員帳號本身不會刪除。";
            if (targets > 0) renderPartialNotes(preview);
            part("SiteName").textContent = siteTitle;
            part("Confirm").classList.remove("d-none");
            show("Preview");
            part(clearsFiles() ? "InUseConfirm" : "Name").focus();
        } catch (error) {
            show("Choose");
            stage = "choose";
            setSubmit("下一步", true);
            part("Error").textContent = error.message;
        }
    }

    function conflictRow(item) {
        const row = element("li", "list-group-item");
        const check = element("div", "form-check mb-0");
        const input = element("input", "form-check-input");
        input.type = "checkbox";
        input.id = "siteDataClearAsk-" + item.id;
        input.value = item.id;
        const label = element("label", "form-check-label", `${item.kind}｜${item.title}`);
        label.htmlFor = input.id;
        check.append(input, label, element("div", "small text-body-secondary", item.reason));
        row.append(check);
        return row;
    }

    const askChecks = () => [...part("AskRows").querySelectorAll("input")];

    async function openRestore(versionId, label) {
        if (await resumeRunningInModal()) return;
        resetView(`還原「${label}」`);
        stage = "restore";
        mode = "restore";
        restoreVersionId = versionId;
        show("Loading");
        setSubmit("確認還原", false);
        modal.show();
        try {
            const preview = await co.SiteCrawl.fullRestorePreview(websiteId, versionId);
            if (stage !== "restore" || restoreVersionId !== versionId) return;
            renderGroups(preview.items);
            const total = preview.items.reduce((sum, item) => sum + item.count, 0);
            part("Summary").textContent = `將救回以下資料，共 ${total.toLocaleString("zh-TW")} 筆：`;
            part("Files").textContent = `從資源回收桶拿回圖片與附件 ${preview.fileCount.toLocaleString("zh-TW")} 個。`;
            const expire = new Date(preview.expireTime).toLocaleString("zh-TW", { hour12: false });
            part("Notice").textContent = `清除後新增的資料都會保留。可以還原到 ${expire}；還原後就不能再還原一次。`;
            part("AskRows").replaceChildren(...preview.conflicts.map(conflictRow));
            part("Ask").classList.toggle("d-none", preview.conflicts.length === 0);
            show("Preview");
            setSubmit("確認還原", true);
        } catch (error) {
            show("Done");
            part("Result").textContent = "";
            part("Error").textContent = error.message;
            setSubmit("", false, false);
            part("Cancel").textContent = "關閉";
        }
    }

    async function resumeRunningInModal() {
        if (!(await resumeRunning())) return false;
        modal.show();
        return true;
    }

    async function start() {
        if (starting) return;
        starting = true;
        part("Error").textContent = "";
        setSubmit("處理中…", false);
        try {
            const result = mode === "restore"
                ? await co.SiteCrawl.fullRestore(websiteId, restoreVersionId, askChecks().filter(x => x.checked).map(x => x.value))
                : targets > 0
                    ? await co.SiteCrawl.partialClear(websiteId, targets, part("Name").value.trim(), part("InUseConfirm").checked)
                    : await co.SiteCrawl.fullClear(websiteId, part("Name").value.trim());
            track(result.taskId);
        } catch (error) {
            part("Error").textContent = error.message;
            setSubmit(mode === "restore" ? "確認還原" : "確認清除", mode === "restore" || canClear());
        } finally {
            starting = false;
        }
    }

    function track(taskId) {
        stage = "running";
        show("Progress");
        setSubmit("", false, false);
        part("Cancel").textContent = "關閉";
        part("ProgressBar").value = 0;
        part("ProgressMessage").textContent = "等待伺服器開始處理";
        poll(taskId);
    }

    async function poll(taskId) {
        stopPolling();
        let status;
        try {
            status = await co.SiteCrawl.dataClearStatus(websiteId, taskId);
        } catch (error) {
            part("ProgressMessage").textContent = error.message;
        }
        if (stage !== "running") return;
        if (status?.status === "Succeeded" || status?.status === "Failed") {
            finish(status);
            return;
        }
        if (status) {
            part("ProgressBar").value = status.progress;
            part("ProgressMessage").textContent = status.message;
        }
        pollTimer = window.setTimeout(() => poll(taskId), POLL_MS);
    }

    function stopPolling() {
        if (pollTimer) window.clearTimeout(pollTimer);
        pollTimer = null;
    }

    function finish(status) {
        stage = "done";
        show("Done");
        part("Cancel").textContent = "關閉";
        setSubmit("完成", true);
        if (status.status === "Failed") {
            part("Result").textContent = status.message;
            part("Error").textContent = status.error || "";
            return;
        }
        const result = JSON.parse(status.resultJson || "{}");
        const lines = mode === "restore"
            ? [`已還原 ${result.rows ?? 0} 筆資料、${result.files ?? 0} 個圖片與附件。`,
                result.kept > 0 ? `${result.kept} 項同名資料保留了現在的版本。` : "",
                result.filesMissing > 0 ? `${result.filesMissing} 個圖片或附件已不在資源回收桶或原位置已有新檔案，無法還原。` : ""]
            : [`已清除 ${result.rows ?? 0} 筆資料，${result.files ?? 0} 個圖片與附件移到資源回收桶。`,
                result.filesKept > 0 ? `${result.filesKept} 個檔案沒有移走（還有其他地方在使用，或搬移失敗）。` : "",
                result.filesFailed ? "搬移圖片與附件時發生錯誤，部分檔案沒有處理，請查看系統紀錄。" : ""];
        part("Result").textContent = lines.filter(Boolean).join("");
    }

    const nameMatches = () => siteTitle.trim().length > 0 && part("Name").value.trim() === siteTitle.trim();

    // 一律要輸入站台名稱；有清除檔案時還要勾選了解使用中的檔案也會清除。
    const canClear = () => nameMatches() && (!clearsFiles() || part("InUseConfirm").checked);

    function submit() {
        if (stage === "done") {
            window.location.reload();
            return;
        }
        if (stage === "choose") {
            if (part("ModeImport").checked) {
                // 兩個視窗都會鎖住焦點，先關這個再開清除匯入資料的視窗。
                modalElement.addEventListener("hidden.bs.modal", () => window.siteImportHistory?.openClear(), { once: true });
                modal.hide();
                return;
            }
            if (part("ModeFull").checked) void openClearPreview(0);
            else if (part("ModePartial").checked && selectedTargets() > 0) void openClearPreview(selectedTargets());
            return;
        }
        if (stage === "clear" && canClear()) void start();
        if (stage === "restore") void start();
    }

    [part("ModeImport"), part("ModePartial"), part("ModeFull"), ...targetChecks()].forEach(input =>
        input.addEventListener("change", updateChoice));
    const updateClear = () => {
        if (stage === "clear") setSubmit("確認清除", canClear());
    };
    part("Name").addEventListener("input", updateClear);
    part("InUseConfirm").addEventListener("change", updateClear);
    part("Name").addEventListener("keydown", event => {
        if (event.key === "Enter") {
            event.preventDefault();
            submit();
        }
    });
    part("All").addEventListener("click", () => askChecks().forEach(x => { x.checked = true; }));
    part("None").addEventListener("click", () => askChecks().forEach(x => { x.checked = false; }));
    part("Submit").addEventListener("click", submit);
    button.addEventListener("click", () => void openChoose());
    // 送出排程的那一下不能關閉，以免以為已取消；背景處理中可以關，伺服器會繼續做。
    modalElement.addEventListener("hide.bs.modal", event => { if (starting) event.preventDefault(); });
    modalElement.addEventListener("hidden.bs.modal", () => {
        stopPolling();
        if (stage === "done") window.location.reload();
        else if (stage === "running") stage = "choose";
    });

    window.siteDataClear = { openRestore };
    // 重新整理頁面時有清除或還原正在處理，直接接著顯示進度。
    void resumeRunningInModal();
}
