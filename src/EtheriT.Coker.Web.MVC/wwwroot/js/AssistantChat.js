(function () {
    "use strict";
    var root = document.getElementById("AssistantChat"); if (!root) return;
    var base = root.dataset.apiBase, session = null, messages = [], storageKey = "", busy = false, preparing = false;
    var pending = null, pendingFailed = false, attachments = [];
    var waitingTimer = null, waitingStartedAt = 0, waitingNode = null;
    var conversationId = null, conversationVersion = null, requestId = null, retrySignature = null;
    var historyPanel = root.querySelector("#AssistantChatHistory"), historyButton = root.querySelector("#AssistantChatHistoryToggle");
    var historyPage = 1, historyRequest = 0, historyAbort = null, historyTimer = null, historyComposing = false, historyCompositionEndedAt = 0;
    var historySearch = root.querySelector("#AssistantChatHistorySearch"), historyNotice = root.querySelector("#AssistantChatHistoryNotice");
    var historyList = root.querySelector("#AssistantChatHistoryList"), historyPages = root.querySelector("#AssistantChatHistoryPages");
    var historyWide = window.matchMedia("(min-width: 760px)");
    var panel = root.querySelector("#AssistantChatPanel"), toggle = root.querySelector("#AssistantChatToggle");
    var log = root.querySelector("#AssistantChatMessages"), prompt = root.querySelector("#AssistantChatPrompt");
    var status = root.querySelector("#AssistantChatStatus"), send = root.querySelector("#AssistantChatSend");
    var files = root.querySelector("#AssistantChatFiles"), attachmentList = root.querySelector("#AssistantChatAttachments");
    var attachButton = root.querySelector("#AssistantChatAttach"), helpButton = root.querySelector("#AssistantChatHelpToggle"), help = root.querySelector("#AssistantChatHelp");
    var form = root.querySelector("#AssistantChatForm"), composing = false, compositionEndedAt = 0;
    var convert = window.OpenCC ? window.OpenCC.Converter({ from: "cn", to: "tw" }) : null;
    function traditional(text) {
        if (!convert) return text;
        return text.split(/(```[\s\S]*?```|`[^`\n]+`|https?:\/\/[^\s]+)/g).map(function (part, i) { return i % 2 ? part : convert(part); }).join("");
    }
    function storageGet(key) { try { return sessionStorage.getItem(key); } catch (_) { return null; } }
    function api(path) {
        var url = new URL(base + path, window.location.href);
        var site = document.querySelector('meta[name="coker-website-id"]');
        if (site) url.searchParams.set("_site", site.content);
        return url.href;
    }
    function headers() { var value = { "Content-Type": "application/json" }; value[session.header || "RequestVerificationToken"] = session.token; return value; }
    function uuid() { return crypto.randomUUID(); }
    function persist() {
        // Only a scoped pointer is local; message bodies and attachments are stored by the server.
        try { sessionStorage.setItem(storageKey, JSON.stringify({ id: conversationId, open: !panel.hidden })); }
        catch (_) { /* History remains accessible from the server even with browser storage disabled. */ }
    }
    function discardDraft() { return !(prompt.value.trim() || attachments.length) || window.confirm("放棄尚未送出的文字與附件？"); }
    function resetConversation() {
        conversationId = null; conversationVersion = null; requestId = null; retrySignature = null;
        messages = []; pending = null; pendingFailed = false; attachments = []; prompt.value = "";
        resizePrompt(); draw(); drawAttachments(); highlightHistory(); persist();
    }
    function highlightHistory() {
        historyList.querySelectorAll(".assistant-history-item").forEach(function (row) {
            var selected = row.dataset.id === conversationId; row.dataset.selected = String(selected);
            var button = row.querySelector(".assistant-history-open");
            if (selected) button.setAttribute("aria-current", "true"); else button.removeAttribute("aria-current");
        });
    }
    function syncHistoryLayout() {
        var drawer = !historyPanel.hidden && !historyWide.matches;
        root.querySelector("#AssistantChatHistoryBackdrop").hidden = !drawer;
        [root.querySelector(".assistant-chat-header"), log, form].forEach(function (element) { element.inert = drawer; });
        if (drawer && !historyPanel.contains(document.activeElement)) root.querySelector("#AssistantChatHistoryClose").focus();
    }
    historyWide.addEventListener("change", syncHistoryLayout);
    function showHistory(open) {
        historyPanel.hidden = !open; panel.classList.toggle("history-open", open);
        historyButton.setAttribute("aria-expanded", String(open));
        if (open) showHelp(false, false);
        else {
            clearTimeout(historyTimer); historyRequest++;
            if (historyAbort) historyAbort.abort();
            historyList.removeAttribute("aria-busy"); historyList.inert = false;
        }
        syncHistoryLayout();
    }
    async function loadConversation(id, restoreDraft) {
        var value = await read(await fetch(api("/Conversations/" + encodeURIComponent(id)), { credentials: "same-origin", cache: "no-store" }));
        conversationId = value.id; conversationVersion = value.version; messages = []; pending = null;
        requestId = null; retrySignature = null;
        value.turns.forEach(function (turn) {
            var names = turn.attachments.map(function (a) { return a.name; });
            var links = turn.attachments.map(function (a) { return { name: a.name, mediaType: a.mediaType, size: a.size,
                url: api("/Conversations/" + value.id + "/Attachments/" + turn.requestId + "/" + a.index) }; });
            var user = { role: "user", text: turn.displayText, displayText: turn.displayText,
                attachmentNames: names, savedFiles: links, images: links.filter(function (a) { return a.mediaType.startsWith("image/"); }) };
            if (turn.reply != null) messages.push(user, { role: "assistant", text: traditional(turn.reply), actions: turn.actions || [] });
            else if (restoreDraft) {
                pending = user; pendingFailed = !value.responding;
                prompt.value = turn.displayText; attachments = (turn.draftFiles || []).map(function (a) {
                    return { name: a.name, mediaType: a.mediaType, base64Data: a.base64Data,
                        size: Math.floor(a.base64Data.length * 3 / 4) - (a.base64Data.endsWith("==") ? 2 : a.base64Data.endsWith("=") ? 1 : 0) }; });
                requestId = turn.requestId;
            }
        });
        if (restoreDraft) {
            if (requestId) retrySignature = JSON.stringify({ text: prompt.value.trim() || "請協助分析附件。", files: attachments });
            resizePrompt(); drawAttachments(); draw();
        }
        status.textContent = value.responding ? "這段對話正在回覆，稍後可從歷史紀錄重新開啟。" : "";
        highlightHistory(); persist();
        return value;
    }
    async function listHistory(page) {
        if (historyPanel.hidden) return;
        clearTimeout(historyTimer);
        if (historyComposing) return;
        if (historyAbort) historyAbort.abort();
        var revision = ++historyRequest, keyword = historySearch.value.trim();
        historyAbort = new AbortController(); var signal = historyAbort.signal;
        historyNotice.textContent = "搜尋中…"; historyList.setAttribute("aria-busy", "true"); historyList.inert = true;
        historyPages.hidden = true;
        try {
            if (!session && !await connect(false)) throw new Error(status.textContent);
            if (revision !== historyRequest) return;
            var result = await read(await fetch(api("/Conversations?page=" + page + "&keyword=" + encodeURIComponent(keyword)),
                { credentials: "same-origin", cache: "no-store", signal: signal }));
            if (revision !== historyRequest || historyPanel.hidden) return;
            if (!result.items.length && result.page > 1) { await listHistory(result.page - 1); return; }
            historyPage = result.page; historyList.replaceChildren();
            historyNotice.textContent = result.items.length ? "" : keyword ? "找不到符合的對話。" : "尚無歷史對話。";
            result.items.forEach(function (item) {
                var row = document.createElement("div"); row.className = "assistant-history-item"; row.dataset.id = item.id;
                var open = document.createElement("button"); open.type = "button"; open.className = "assistant-history-open";
                var title = document.createElement("span"); title.textContent = item.title;
                var time = document.createElement("small"); time.textContent = new Date(item.updatedAtUtc + (/(Z|[+-]\d{2}:?\d{2})$/.test(item.updatedAtUtc) ? "" : "Z")).toLocaleString("zh-TW");
                open.append(title, time); open.addEventListener("click", async function () {
                    if (busy || preparing || !discardDraft()) return;
                    preparing = true; send.disabled = true;
                    try {
                        prompt.value = ""; attachments = []; await loadConversation(item.id, true);
                        if (!historyWide.matches) showHistory(false);
                        prompt.focus();
                    } catch (error) { historyNotice.textContent = error.message; }
                    finally { preparing = false; send.disabled = false; drawAttachments(); }
                });
                var remove = document.createElement("button"); remove.type = "button"; remove.className = "assistant-icon-button";
                remove.title = "刪除對話"; remove.setAttribute("aria-label", "刪除對話：" + item.title);
                remove.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 10v7m4-7v7" /></svg>';
                remove.addEventListener("click", async function () {
                    if (busy || preparing || !window.confirm("永久刪除這段對話及附件？")) return;
                    preparing = true; send.disabled = true;
                    try {
                        var response = await fetch(api("/Conversations/" + item.id + "?websiteId=" + session.websiteId),
                            { method: "DELETE", credentials: "same-origin", headers: headers() });
                        if (!response.ok) await read(response);
                        if (conversationId === item.id) resetConversation();
                        preparing = false; await listHistory(historyPage);
                    } catch (error) { historyNotice.textContent = error.message; }
                    finally { preparing = false; send.disabled = false; drawAttachments(); }
                });
                row.append(open, remove); historyList.appendChild(row);
            });
            root.querySelector("#AssistantChatHistoryPrevious").disabled = historyPage <= 1;
            root.querySelector("#AssistantChatHistoryNext").disabled = !result.hasMore;
            historyPages.hidden = historyPage <= 1 && !result.hasMore;
            highlightHistory();
        } catch (error) {
            if (revision === historyRequest && error.name !== "AbortError") {
                historyList.replaceChildren(); historyNotice.textContent = error.message;
            }
        } finally {
            if (revision === historyRequest) { historyList.removeAttribute("aria-busy"); historyList.inert = false; }
        }
    }
    function queueHistorySearch() {
        if (historyPanel.hidden) return;
        clearTimeout(historyTimer); historyRequest++;
        if (historyAbort) historyAbort.abort();
        historyPages.hidden = true; historyList.inert = true; historyList.setAttribute("aria-busy", "true"); historyNotice.textContent = "搜尋中…";
        if (!historyComposing) historyTimer = setTimeout(function () { listHistory(1); }, 300);
    }
    historySearch.addEventListener("input", queueHistorySearch);
    historySearch.addEventListener("compositionstart", function () { historyComposing = true; queueHistorySearch(); });
    historySearch.addEventListener("compositionend", function () { historyComposing = false; historyCompositionEndedAt = Date.now(); queueHistorySearch(); });
    root.querySelector("#AssistantChatHistorySearchForm").addEventListener("submit", function (event) {
        event.preventDefault(); if (!historyComposing && Date.now() - historyCompositionEndedAt > 50) listHistory(1);
    });
    historyButton.addEventListener("click", function () {
        if (!historyPanel.hidden) { showHistory(false); historyButton.focus(); }
        else {
            showHistory(true); listHistory(1);
            (historyWide.matches ? historySearch : root.querySelector("#AssistantChatHistoryClose")).focus();
        }
    });
    function closeHistory() { showHistory(false); historyButton.focus(); }
    root.querySelector("#AssistantChatHistoryClose").addEventListener("click", closeHistory);
    root.querySelector("#AssistantChatHistoryBackdrop").addEventListener("click", closeHistory);
    root.querySelector("#AssistantChatHistoryPrevious").addEventListener("click", function () { listHistory(historyPage - 1); });
    root.querySelector("#AssistantChatHistoryNext").addEventListener("click", function () { listHistory(historyPage + 1); });
    historyPanel.addEventListener("keydown", function (event) {
        if (event.key !== "Tab" || historyWide.matches) return;
        var controls = Array.from(historyPanel.querySelectorAll("button:not(:disabled), input:not(:disabled)"))
            .filter(function (element) { return element.getClientRects().length && !element.closest("[inert]"); });
        var first = controls[0], last = controls[controls.length - 1];
        if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
        else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
    });
    function waitingMessage(seconds) {
        if (seconds < 15) return "正在處理你的訊息…";
        if (seconds < 45) return "還在等待服務回覆，這次需要多一點時間。";
        if (seconds < 90) return "等待比平常久一些。你可以先收起小窗；請先不要重新整理頁面。";
        return "仍未收到完整結果，目前尚未回報成功或失敗，請稍候。";
    }
    function updateWaiting() {
        if (!busy || !waitingNode || !waitingNode.isConnected) return;
        var seconds = Math.max(0, Math.floor((performance.now() - waitingStartedAt) / 1000));
        var message = waitingNode.querySelector(".assistant-wait-message"), elapsed = waitingNode.querySelector(".assistant-wait-elapsed");
        var text = waitingMessage(seconds);
        if (message.textContent !== text) message.textContent = text;
        elapsed.textContent = "已等待 " + Math.floor(seconds / 60) + " 分 " + String(seconds % 60).padStart(2, "0") + " 秒";
    }
    function startWaiting() {
        clearInterval(waitingTimer); waitingStartedAt = performance.now();
        waitingTimer = setInterval(updateWaiting, 1000);
    }
    function stopWaiting() {
        clearInterval(waitingTimer); waitingTimer = null; waitingStartedAt = 0; waitingNode = null;
    }
    function bubble(message, state) {
        var row = document.createElement("div"); row.className = "assistant-chat-row"; row.dataset.role = message.role;
        var label = document.createElement("div"); label.className = "assistant-chat-label"; label.textContent = message.role === "user" ? "你" : "AI 助理";
        var node = document.createElement("div"); node.className = "assistant-chat-message";
        node.textContent = message.displayText || message.text;
        (message.attachmentNames || []).forEach(function (name) {
            var saved = (message.savedFiles || []).find(function (a) { return a.name === name; });
            var chip = document.createElement(saved ? "a" : "div"); chip.className = "assistant-attachment"; chip.textContent = name;
            if (saved) { chip.href = saved.url; chip.target = "_blank"; chip.rel = "noopener"; }
            node.appendChild(chip);
        });
        (message.images || []).forEach(function (img) {
            if (!["image/png", "image/jpeg", "image/webp"].includes(img.mediaType)) return;
            var thumb = document.createElement("img"); thumb.src = img.url || ("data:" + img.mediaType + ";base64," + img.base64Data);
            thumb.alt = "已附加圖片"; thumb.style.maxWidth = "140px"; thumb.style.maxHeight = "100px"; node.appendChild(thumb);
        });
        (message.actions || []).slice(0, 5).forEach(function (action) {
            if (!session) return;
            if (typeof action.featureKey !== "string" || !/^[A-Za-z0-9_.-]{1,100}$/.test(action.featureKey) || typeof action.title !== "string") return;
            var button = document.createElement("a"); button.className = "btn btn-sm btn-outline-primary assistant-engine-action";
            if (action.operation === "product-preview") {
                var guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
                if (!guid.test(action.draftId || "") || !guid.test(action.draftRevision || "")) return;
                var preview = new URL(base.replace(/\/AssistantChat$/, "/AssistantProducts") + "/Preview/" + action.draftId, window.location.href);
                preview.searchParams.set("revision", action.draftRevision); preview.searchParams.set("_site", session.websiteId);
                button.href = preview.href; button.target = "_blank"; button.rel = "noopener noreferrer"; button.textContent = action.title; node.appendChild(button); return;
            }
            var url = new URL(base.replace(/\/AssistantChat$/, "/AssistantEngine") + "/Navigate", window.location.href);
            var operation = action.operation || "view"; if (!["view", "create"].includes(operation)) return;
            url.searchParams.set("operation", operation);
            url.searchParams.set("feature", action.featureKey); url.searchParams.set("websiteId", session.websiteId); url.searchParams.set("_site", session.websiteId);
            button.href = url.href; button.textContent = action.title; node.appendChild(button);
        });
        row.append(label, node);
        if (state) { var note = document.createElement("div"); note.className = "assistant-chat-state";
            note.textContent = state; note.dataset.failed = String(pendingFailed); row.appendChild(note); }
        log.appendChild(row);
        return node;
    }
    function draw() {
        log.replaceChildren(); messages.forEach(function (m) { bubble(m); });
        if (pending) bubble(pending, pendingFailed ? "這次未完成，內容已保留" : "已送出，等待回覆");
        waitingNode = null;
        if (busy && waitingStartedAt) {
            waitingNode = bubble({ role: "assistant", text: "正在處理你的訊息…" });
            var waitingText = document.createElement("span"); waitingText.className = "assistant-wait-message";
            var elapsed = document.createElement("small"); elapsed.className = "assistant-wait-elapsed";
            elapsed.setAttribute("aria-hidden", "true");
            waitingNode.replaceChildren(waitingText, elapsed); updateWaiting();
        }
        log.scrollTop = log.scrollHeight;
    }
    function drawAttachments() {
        attachButton.disabled = busy || preparing;
        attachmentList.replaceChildren();
        attachments.forEach(function (item, index) {
            var chip = document.createElement("span"); chip.className = "assistant-attachment";
            if (item.mediaType.startsWith("image/")) { var img = document.createElement("img"); img.src = "data:" + item.mediaType + ";base64," + item.base64Data; img.alt = item.name; chip.appendChild(img); }
            chip.appendChild(document.createTextNode(item.name));
            var remove = document.createElement("button"); remove.type = "button"; remove.className = "btn-close";
            remove.setAttribute("aria-label", "移除 " + item.name); remove.disabled = busy || preparing;
            remove.addEventListener("click", function () { attachments.splice(index, 1); drawAttachments(); });
            chip.appendChild(remove); attachmentList.appendChild(chip);
        });
    }
    function showHelp(open, restoreFocus) { help.hidden = !open; helpButton.setAttribute("aria-expanded", String(open)); if (open) { showHistory(false); root.querySelector("#AssistantChatHelpClose").focus(); } else if (restoreFocus) helpButton.focus(); }
    function resizePrompt() { prompt.style.height = "auto"; prompt.style.height = Math.min(140, Math.max(52, prompt.scrollHeight)) + "px"; }
    prompt.addEventListener("input", resizePrompt);
    attachButton.addEventListener("click", function () { if (!busy && !preparing) files.click(); });
    helpButton.addEventListener("click", function () { showHelp(help.hidden, true); });
    root.querySelector("#AssistantChatHelpClose").addEventListener("click", function () { showHelp(false, true); });
    document.addEventListener("click", function (event) { if (!help.hidden && !help.contains(event.target) && !helpButton.contains(event.target)) showHelp(false, false); });
    function setOpen(open) { if (!open) { showHelp(false, false); showHistory(false); } panel.hidden = !open; toggle.setAttribute("aria-expanded", String(open)); persist(); if (open) prompt.focus(); else toggle.focus(); }
    async function read(response) {
        var data;
        try { data = await response.json(); } catch (_) { throw new Error("服務回應異常，請重新整理或稍後再試。"); }
        if (!response.ok) { var error = new Error(data.message || (response.status === 413 ? "附件超過服務大小限制，請減少檔案。" : "目前無法使用 AI 助理，請確認權限或稍後重試。")); error.data = data; error.status = response.status; throw error; }
        return data;
    }
    async function connect(restore) {
        try {
            var next = await read(await fetch(api("/Session"), { credentials: "same-origin", cache: "no-store" }));
            var site = document.querySelector('meta[name="coker-website-id"]'), user = document.querySelector('meta[name="coker-user-id"]');
            if (!site || !user || String(next.websiteId) !== site.content || String(next.userId) !== user.content) throw new Error("站台或帳號已切換，請重新整理。");
            session = next; storageKey = "coker-assistant-v3:" + next.websiteId + ":" + next.userId;
            root.querySelector("#AssistantChatRetention").textContent = "對話自最後送出或回覆起保留 " + next.retentionDays + " 天，附件隨對話刪除。新對話會保留上一段，可從歷史紀錄重新開啟；開啟紀錄不會延長期限。";
            if (restore) {
                messages = []; panel.hidden = true;
                var saved;
                try { saved = JSON.parse(storageGet(storageKey) || "null"); } catch (_) { saved = null; }
                if (saved && saved.id && /^[0-9a-f-]{36}$/i.test(saved.id)) {
                    try { await loadConversation(saved.id, true); panel.hidden = !saved.open; }
                    catch (_) { conversationId = null; conversationVersion = null; status.textContent = "先前對話無法開啟，可從歷史紀錄選擇其他對話。"; }
                }
                draw(); toggle.setAttribute("aria-expanded", String(!panel.hidden)); persist();
            }
            root.hidden = false; return true;
        } catch (error) { session = null; if (restore) root.hidden = true; status.textContent = error.message; return false; }
    }
    files.addEventListener("change", async function () {
        if (busy || preparing) return;
        var selected = Array.from(files.files); files.value = ""; preparing = true; send.disabled = true;
        try {
            var additions = [];
            for (var file of selected) {
                var ext = file.name.split(".").pop().toLowerCase();
                var types = { png: "image/png", jpg: "image/jpeg", jpeg: "image/jpeg", webp: "image/webp", txt: "text/plain", md: "text/markdown", csv: "text/csv", docx: "application/vnd.openxmlformats-officedocument.wordprocessingml.document" };
                if (!types[ext] || file.name.length > 120 || file.size === 0) throw new Error("請選擇有效的 PNG、JPEG、WebP、TXT、MD、CSV 或 DOCX 檔案。");
                var limit = ["png", "jpg", "jpeg", "webp"].includes(ext) ? 4 * 1024 * 1024 : ext === "docx" ? 2 * 1024 * 1024 : 256 * 1024;
                if (file.size > limit) throw new Error(file.name + " 超過大小限制。");
                var data = await new Promise(function (resolve, reject) { var reader = new FileReader(); reader.onload = function () { resolve(reader.result); }; reader.onerror = function () { reject(new Error("無法讀取附件。")); }; reader.readAsDataURL(file); });
                additions.push({ name: file.name, mediaType: types[ext], base64Data: data.substring(data.indexOf(",") + 1), size: file.size });
            }
            var combined = attachments.concat(additions), imageFiles = combined.filter(function (a) { return a.mediaType.startsWith("image/"); });
            if (combined.length > 6 || imageFiles.length > 4 || combined.length - imageFiles.length > 2 || imageFiles.reduce(function (n, a) { return n + a.size; }, 0) > 8 * 1024 * 1024) throw new Error("每次最多四張圖片（合計 8 MiB）及兩份文件。");
            var previousImages = messages.flatMap(function (m) { return m.images || []; });
            var previousBytes = previousImages.reduce(function (n, img) {
                return n + (img.size != null ? img.size : Math.floor(img.base64Data.length * 3 / 4) - (img.base64Data.endsWith("==") ? 2 : img.base64Data.endsWith("=") ? 1 : 0));
            }, 0);
            if (previousImages.length + imageFiles.length > 4 || previousBytes + imageFiles.reduce(function (n, a) { return n + a.size; }, 0) > 8 * 1024 * 1024)
                throw new Error("本段對話的圖片已達上限，請開始新對話再加入圖片。");
            attachments = combined; status.textContent = "附件已加入，尚未送出。";
        } catch (error) { status.textContent = error.message; }
        finally { preparing = false; send.disabled = busy; drawAttachments(); }
    });
    toggle.addEventListener("click", async function () { if (!panel.hidden) setOpen(false); else if (await connect(false)) setOpen(true); });
    root.querySelector("#AssistantChatClose").addEventListener("click", function () { setOpen(false); });
    root.addEventListener("keydown", function (event) { if (event.key === "Escape" && !event.isComposing && !composing && !historyComposing) { if (!help.hidden) showHelp(false, true); else if (!historyPanel.hidden) { showHistory(false); historyButton.focus(); } else setOpen(false); } });
    prompt.addEventListener("compositionstart", function () { composing = true; });
    prompt.addEventListener("compositionend", function () { composing = false; compositionEndedAt = Date.now(); });
    prompt.addEventListener("keydown", function (event) {
        if (event.key === "Enter" && !event.shiftKey && !event.isComposing && !composing && Date.now() - compositionEndedAt > 50 && event.keyCode !== 229) {
            event.preventDefault(); if (!busy && !preparing) form.requestSubmit();
        }
    });
    root.querySelector("#AssistantChatClear").addEventListener("click", function () {
        if (busy || preparing || !discardDraft()) return;
        resetConversation(); if (!historyWide.matches) showHistory(false); status.textContent = ""; prompt.focus();
    });
    form.addEventListener("submit", async function (event) {
        event.preventDefault();
        var originalText = prompt.value.trim(); if (busy || preparing || (!originalText && !attachments.length) || originalText.length > 4000) return;
        var draftFiles = attachments.slice(), text = originalText || "請協助分析附件。";
        var outgoing = { role: "user", text: text, displayText: text, attachmentNames: draftFiles.map(function (a) { return a.name; }), images: draftFiles.filter(function(a) { return a.mediaType.startsWith("image/"); }) };
        pending = outgoing; pendingFailed = false; busy = true; send.disabled = true; prompt.disabled = true; files.disabled = true;
        prompt.value = ""; resizePrompt(); attachments = []; startWaiting(); drawAttachments(); draw(); status.textContent = "";
        try {
            if (!await connect(false)) throw new Error(status.textContent);
            var signature = JSON.stringify({ text: text, files: draftFiles });
            if (!requestId || (retrySignature != null && retrySignature !== signature)) requestId = uuid();
            retrySignature = signature;
            if (!conversationId) {
                conversationId = uuid(); persist();
            }
            if (!conversationVersion) {
                var created = await read(await fetch(api("/Conversations"), { method: "POST", credentials: "same-origin", headers: headers(),
                    body: JSON.stringify({ websiteId: session.websiteId, id: conversationId, title: text }) }));
                conversationVersion = created.version;
            }
            var result = await read(await fetch(api("/Chat"), { method: "POST", credentials: "same-origin", headers: headers(),
                body: JSON.stringify({ websiteId: session.websiteId, conversationId: conversationId, requestId: requestId, version: conversationVersion,
                    messages: [{ role: "user", text: text }], attachments: draftFiles.map(function (a) { return { name: a.name, mediaType: a.mediaType, base64Data: a.base64Data }; }),
                    pageController: root.dataset.pageController, pageAction: root.dataset.pageAction }) }));
            if (result.websiteId !== session.websiteId || typeof result.content !== "string" || !result.content.trim() || result.content.length > 12000) throw new Error("AI 回覆不完整或過長，請縮小問題範圍。");
            conversationId = result.conversationId; conversationVersion = result.version; requestId = null; retrySignature = null;
            outgoing.text = result.userMessage ? result.userMessage.text : text; if (result.userMessage) outgoing.images = result.userMessage.images;
            messages = messages.concat([outgoing, { role: "assistant", text: traditional(result.content), actions: result.actions || [] }]); pending = null;
            stopWaiting(); draw();
            try { await loadConversation(conversationId, false); } catch (_) { /* The completed reply remains visible if history refresh fails. */ }
            status.textContent = convert ? "" : "繁體轉換元件尚未載入，請更新聊天資產後重新整理。"; persist();
            if (!historyPanel.hidden) listHistory(1);
        } catch (error) {
            stopWaiting();
            pendingFailed = true; prompt.value = originalText; attachments = draftFiles;
            status.textContent = error.message; draw(); drawAttachments();
            // Refresh the revision after the server released a failed request; keep this draft intact.
            if (conversationId) {
                try {
                    var attemptedRequest = requestId, attemptedSignature = retrySignature;
                    var state = await loadConversation(conversationId, false);
                    if (state.turns.some(function (turn) { return turn.requestId === attemptedRequest && turn.reply != null; })) {
                        pending = null; pendingFailed = false; prompt.value = ""; attachments = [];
                        status.textContent = "已恢復這次完成的回覆。"; persist(); return;
                    }
                    requestId = attemptedRequest; retrySignature = attemptedSignature; pending = outgoing;
                } catch (_) { /* Preserve the message and report the original failure. */ }
            }
            status.textContent = error.message; persist();
        }
        finally { stopWaiting(); busy = false; send.disabled = false; prompt.disabled = false; files.disabled = false; resizePrompt(); drawAttachments(); draw(); if (!panel.hidden && (document.activeElement === document.body || root.contains(document.activeElement))) prompt.focus(); }
    });
    window.addEventListener("assistant-settings-changed", function () { if (!busy) connect(false); });
    connect(true);
})();
