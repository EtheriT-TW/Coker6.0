(function () {
    "use strict";
    var root = document.getElementById("AssistantChat"); if (!root) return;
    // Bootstrap 的 Offcanvas／Modal 開著時會把焦點拉回自己（focus trap），例如選單頁面的「網站地圖」，助理輸入框就點不進去；
    // 助理裡的焦點事件不往外傳，讓它在這些面板開著時也能使用。
    root.addEventListener("focusin", function (event) { event.stopPropagation(); });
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
    // 每次回覆的執行過程（只存在這個頁面，重新整理後不保留），依 requestId 對應到歷史訊息。
    var traces = {};
    function persist() {
        // Only a scoped pointer is local; message bodies and attachments are stored by the server.
        try { sessionStorage.setItem(storageKey, JSON.stringify({ id: conversationId, open: !panel.hidden })); }
        catch (_) { /* History remains accessible from the server even with browser storage disabled. */ }
    }
    function discardDraft() { return !(prompt.value.trim() || attachments.length) || window.confirm("放棄尚未送出的文字與附件？"); }
    function resetConversation() {
        conversationId = null; conversationVersion = null; requestId = null; retrySignature = null;
        messages = []; pending = null; pendingFailed = false; attachments = []; prompt.value = ""; historyStart = 0;
        resizePrompt(); draw(); drawAttachments(); highlightHistory(); persist();
    }
    // 對話無法再繼續時，在狀態列放「開始新對話」按鈕；保留剛才輸入的文字與附件，換到新對話後可直接再送出。
    function offerNewConversation(message) {
        status.textContent = message + " ";
        var button = document.createElement("button"); button.type = "button"; button.className = "btn btn-sm btn-outline-primary ms-1"; button.textContent = "開始新對話";
        button.addEventListener("click", function () {
            if (busy || preparing) return;
            var keepText = prompt.value, keepFiles = attachments.slice();
            resetConversation(); prompt.value = keepText; attachments = keepFiles; resizePrompt(); drawAttachments();
            status.textContent = "已開始新對話，剛才的內容已保留，可以直接送出。"; prompt.focus();
        });
        status.appendChild(button);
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
    // 對話只先載入最近 PageTurns 輪，往上捲到頂端時再載入較早的部分。
    var PageTurns = 20, historyStart = 0, loadingOlder = false;
    function turnMessages(value, turn) {
        var names = turn.attachments.map(function (a) { return a.name; });
        var links = turn.attachments.map(function (a) { return { name: a.name, mediaType: a.mediaType, size: a.size,
            url: api("/Conversations/" + value.id + "/Attachments/" + turn.requestId + "/" + a.index) }; });
        return { role: "user", text: turn.displayText, displayText: turn.displayText,
            attachmentNames: names, savedFiles: links, images: links.filter(function (a) { return a.mediaType.startsWith("image/"); }) };
    }
    async function loadOlder() {
        if (loadingOlder || !conversationId || historyStart <= 0 || busy) return;
        loadingOlder = true;
        var id = conversationId, before = historyStart;
        try {
            var url = new URL(api("/Conversations/" + encodeURIComponent(id)), window.location.href);
            url.searchParams.set("take", String(PageTurns)); url.searchParams.set("before", String(before));
            var value = await read(await fetch(url.href, { credentials: "same-origin", cache: "no-store" }));
            if (id !== conversationId || before !== historyStart) return;
            var older = [];
            value.turns.forEach(function (turn) { if (turn.reply != null) older.push(turnMessages(value, turn), { role: "assistant", text: traditional(turn.reply), actions: turn.actions || [], trace: traces[turn.requestId] }); });
            historyStart = value.start;
            var height = log.scrollHeight, top = log.scrollTop;
            messages = older.concat(messages); draw(true);
            log.scrollTop = log.scrollHeight - height + top;
        } catch (_) { /* 下次捲到頂端再試 */ }
        finally { loadingOlder = false; }
    }
    // 使用者停在底部時，內容變高（卡片、圖片載入、視窗由隱藏變顯示）都維持在底部。
    var pinned = true;
    log.addEventListener("scroll", function () {
        pinned = log.scrollHeight - log.scrollTop - log.clientHeight < 80;
        if (log.scrollTop < 60 && log.scrollHeight > log.clientHeight) loadOlder();
    });
    function scrollToEnd() {
        pinned = true; log.scrollTop = log.scrollHeight;
        requestAnimationFrame(function () { if (pinned) log.scrollTop = log.scrollHeight; });
    }
    new MutationObserver(function () { if (pinned && !loadingOlder) log.scrollTop = log.scrollHeight; }).observe(log, { childList: true, subtree: true });
    if (window.ResizeObserver) new ResizeObserver(function () { if (pinned && !loadingOlder) log.scrollTop = log.scrollHeight; }).observe(log);
    async function loadConversation(id, restoreDraft) {
        var url = new URL(api("/Conversations/" + encodeURIComponent(id)), window.location.href);
        url.searchParams.set("take", String(PageTurns));
        var value = await read(await fetch(url.href, { credentials: "same-origin", cache: "no-store" }));
        conversationId = value.id; conversationVersion = value.version; messages = []; pending = null;
        requestId = null; retrySignature = null; historyStart = value.start || 0;
        value.turns.forEach(function (turn) {
            var user = turnMessages(value, turn);
            if (turn.reply != null) messages.push(user, { role: "assistant", text: traditional(turn.reply), actions: turn.actions || [], trace: traces[turn.requestId] });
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
    // 伺服器回報的目前進度（理解需求、執行工具、確認結果、重新調整…）。
    var progressText = null, progressTimer = null;
    function pollProgress(id) {
        clearInterval(progressTimer); progressText = null;
        progressTimer = setInterval(async function () {
            if (!busy) { clearInterval(progressTimer); return; }
            try {
                var url = new URL(api("/Progress")); url.searchParams.set("requestId", id);
                var response = await fetch(url.href, { credentials: "same-origin", cache: "no-store" });
                if (response.ok) { var data = await response.json(); if (data && data.text) { progressText = data.text; updateWaiting(); } }
            } catch (_) { /* 進度只是提示，失敗不影響回覆。 */ }
        }, 1200);
    }
    function waitingMessage(seconds) {
        if (progressText && seconds < 90) return progressText;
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
        clearInterval(progressTimer); progressTimer = null; progressText = null;
    }
    // AI 回覆的 Markdown 顯示：只用 DOM 建立元素（不使用 innerHTML），連結限 http(s) 與站內路徑。
    function renderInline(parent, text) {
        var pattern = /(`[^`\n]+`)|(\*\*[^*\n]+\*\*|__[^_\n]+__)|(\*[^*\s][^*\n]*\*|_[^_\s][^_\n]*_)|(\[[^\]\n]+\]\([^)\s]+\))|(https?:\/\/[^\s<>()]+)/g;
        var last = 0, match;
        while ((match = pattern.exec(text))) {
            if (match.index > last) parent.appendChild(document.createTextNode(text.slice(last, match.index)));
            var token = match[0], el;
            if (match[1]) { el = document.createElement("code"); el.textContent = token.slice(1, -1); }
            else if (match[2]) { el = document.createElement("strong"); renderInline(el, token.slice(2, -2)); }
            else if (match[3]) { el = document.createElement("em"); renderInline(el, token.slice(1, -1)); }
            else {
                var label = token, href = token;
                if (match[4]) { var split = token.indexOf("]("); label = token.slice(1, split); href = token.slice(split + 2, -1); }
                var safe = /^https?:\/\//i.test(href) || (/^\/(?!\/)/.test(href) && !/[\\\s]/.test(href));
                if (!safe) { parent.appendChild(document.createTextNode(label)); last = pattern.lastIndex; continue; }
                el = document.createElement("a"); el.href = href; el.textContent = label; el.target = "_blank"; el.rel = "noopener noreferrer";
            }
            parent.appendChild(el); last = pattern.lastIndex;
        }
        if (last < text.length) parent.appendChild(document.createTextNode(text.slice(last)));
    }
    function renderMarkdown(container, text) {
        var lines = String(text).replace(/\r\n?/g, "\n").split("\n"), i = 0, paragraph = [];
        function flush() {
            if (!paragraph.length) return;
            var p = document.createElement("p");
            paragraph.forEach(function (line, n) { if (n) p.appendChild(document.createElement("br")); renderInline(p, line); });
            container.appendChild(p); paragraph = [];
        }
        function cells(line) { return line.trim().replace(/^\|/, "").replace(/\|$/, "").split("|").map(function (c) { return c.trim(); }); }
        while (i < lines.length) {
            var line = lines[i], m;
            if (/^\s*```/.test(line)) {
                flush(); var code = [];
                for (i++; i < lines.length && !/^\s*```/.test(lines[i]); i++) code.push(lines[i]);
                var pre = document.createElement("pre"), c = document.createElement("code"); c.textContent = code.join("\n"); pre.appendChild(c); container.appendChild(pre); i++; continue;
            }
            if (!line.trim()) { flush(); i++; continue; }
            if ((m = /^\s*(#{1,6})\s+(.*)$/.exec(line))) {
                flush(); var h = document.createElement("div"); h.className = "assistant-md-heading"; renderInline(h, m[2]); container.appendChild(h); i++; continue;
            }
            if (/^\s*([-*_])(\s*\1){2,}\s*$/.test(line)) { flush(); container.appendChild(document.createElement("hr")); i++; continue; }
            if (/^\s*\|.*\|\s*$/.test(line) && i + 1 < lines.length && /^\s*\|?[\s:|-]+\|?\s*$/.test(lines[i + 1]) && lines[i + 1].includes("-")) {
                flush(); var table = document.createElement("table"), head = document.createElement("thead"), body = document.createElement("tbody"), tr = document.createElement("tr");
                cells(line).forEach(function (cell) { var th = document.createElement("th"); renderInline(th, cell); tr.appendChild(th); }); head.appendChild(tr);
                for (i += 2; i < lines.length && /^\s*\|.*\|\s*$/.test(lines[i]); i++) {
                    var row = document.createElement("tr");
                    cells(lines[i]).forEach(function (cell) { var td = document.createElement("td"); renderInline(td, cell); row.appendChild(td); });
                    body.appendChild(row);
                }
                table.append(head, body); var wrap = document.createElement("div"); wrap.className = "assistant-md-table"; wrap.appendChild(table); container.appendChild(wrap); continue;
            }
            if (/^\s*>\s?/.test(line)) {
                flush(); var quote = document.createElement("blockquote"), quoted = [];
                for (; i < lines.length && /^\s*>\s?/.test(lines[i]); i++) quoted.push(lines[i].replace(/^\s*>\s?/, ""));
                renderMarkdown(quote, quoted.join("\n")); container.appendChild(quote); continue;
            }
            if ((m = /^\s*([-*+]|\d+[.)])\s+/.exec(line))) {
                flush(); var ordered = /\d/.test(m[1]), list = document.createElement(ordered ? "ol" : "ul");
                if (ordered) { var start = parseInt(m[1], 10); if (start > 1) list.start = start; }
                for (; i < lines.length; i++) {
                    var item = /^\s*([-*+]|\d+[.)])\s+(.*)$/.exec(lines[i]);
                    if (item && /\d/.test(item[1]) === ordered) { var li = document.createElement("li"); renderInline(li, item[2]); list.appendChild(li); }
                    else if (lines[i].trim() && /^\s{2,}/.test(lines[i]) && list.lastChild) { list.lastChild.appendChild(document.createElement("br")); renderInline(list.lastChild, lines[i].trim()); }
                    else break;
                }
                container.appendChild(list); continue;
            }
            paragraph.push(line); i++;
        }
        flush();
    }
    // 「查看過程」：列出模型、每一步工具與結果、驗證層退回的原因，方便截圖回報。
    function traceDetails(trace) {
        var box = document.createElement("details"); box.className = "assistant-trace";
        var steps = Array.isArray(trace.steps) ? trace.steps : [];
        var summary = document.createElement("summary");
        summary.textContent = "查看過程（" + steps.length + " 步" + (trace.unfinished || trace.message ? "，未完成" : "") + "）";
        box.appendChild(summary);
        function line(label, value, cls) {
            if (value == null || value === "") return;
            var row = document.createElement("div"); row.className = "assistant-trace-line" + (cls ? " " + cls : "");
            var b = document.createElement("b"); b.textContent = label + "："; row.append(b, document.createTextNode(String(value))); box.appendChild(row);
        }
        line("模型", (trace.provider || "") + (trace.model ? " / " + trace.model : ""));
        line("步數上限", trace.maxSteps);
        line("耗時", trace.durationMs != null ? (trace.durationMs / 1000).toFixed(1) + " 秒" : null);
        line("驗證未通過", trace.verifierIssue, "assistant-trace-issue");
        line("錯誤", trace.message, "assistant-trace-issue");
        line("提示字數", trace.promptChars != null ? trace.promptChars + "（對話 " + (trace.historyChars || 0) + "）" : null);
        line("模型原始回覆", trace.invalidOutput, "assistant-trace-issue");
        if (!steps.length) line("工具", "沒有呼叫任何工具，直接回答");
        var list = document.createElement("ol"); list.className = "assistant-trace-steps";
        steps.forEach(function (step) {
            var item = document.createElement("li");
            var head = document.createElement("div"); head.className = "assistant-trace-head";
            head.textContent = (step.title ? step.title + " " : "") + step.tool + " · " + step.status + " · " + step.durationMs + "ms";
            item.appendChild(head);
            if (step.arguments && step.arguments !== "{}") { var args = document.createElement("code"); args.textContent = step.arguments; item.appendChild(args); }
            if (step.summary) { var result = document.createElement("div"); result.className = "assistant-trace-result"; result.textContent = step.summary; item.appendChild(result); }
            list.appendChild(item);
        });
        if (steps.length) box.appendChild(list);
        return box;
    }
    function bubble(message, state) {
        var row = document.createElement("div"); row.className = "assistant-chat-row"; row.dataset.role = message.role;
        var label = document.createElement("div"); label.className = "assistant-chat-label"; label.textContent = message.role === "user" ? "你" : "AI 助理";
        var node = document.createElement("div"); node.className = "assistant-chat-message";
        if (message.role === "assistant") { node.classList.add("assistant-markdown"); renderMarkdown(node, message.text || ""); }
        else node.textContent = message.displayText || message.text;
        if (message.canvasNote) { var canvasNote = document.createElement("small"); canvasNote.className = "assistant-canvas-note"; canvasNote.textContent = message.canvasNote; node.appendChild(canvasNote); }
        (message.attachmentNames || []).forEach(function (name) {
            var saved = (message.savedFiles || []).find(function (a) { return a.name === name; });
            var chip = document.createElement(saved ? "a" : "div"); chip.className = "assistant-attachment"; chip.textContent = name;
            if (saved) { chip.href = saved.url; chip.target = "_blank"; chip.rel = "noopener"; }
            node.appendChild(chip);
        });
        (message.images || []).forEach(function (img) {
            if (!["image/png", "image/jpeg", "image/webp"].includes(img.mediaType)) return;
            var thumb = document.createElement("img"); thumb.loading = "lazy";
            // 圖片載入後高度改變，若原本就在底部則維持在底部。
            thumb.addEventListener("load", function () { if (log.scrollHeight - log.scrollTop - log.clientHeight < 200) scrollToEnd(); });
            thumb.src = img.url || ("data:" + img.mediaType + ";base64," + img.base64Data);
            thumb.alt = "已附加圖片"; thumb.style.maxWidth = "140px"; thumb.style.maxHeight = "100px"; node.appendChild(thumb);
        });
        (message.actions || []).slice(0, 12).forEach(function (action) {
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
            if (action.operation === "canvas") {
                var canvasGuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
                if (!canvasGuid.test(action.draftId || "")) return;
                var canvasCard = document.createElement("div"); canvasCard.className = "assistant-proposal";
                node.appendChild(canvasCard); loadCanvasProposal(action.draftId, canvasCard); return;
            }
            if (action.operation === "proposal") {
                var proposalGuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
                if (!proposalGuid.test(action.draftId || "")) return;
                var open = document.createElement("button"); open.type = "button"; open.className = "btn btn-sm btn-primary assistant-engine-action";
                open.textContent = action.title;
                // 確認卡直接展開（回覆常寫「請看下方的對比」）；按鈕改成收合／展開。
                var card = document.createElement("div"); card.className = "assistant-proposal";
                open.addEventListener("click", function () {
                    card.hidden = !card.hidden;
                    if (!card.hidden && !card.dataset.loaded) loadProposal(action.draftId, card);
                });
                node.append(open, card); loadProposal(action.draftId, card); return;
            }
            var url = new URL(base.replace(/\/AssistantChat$/, "/AssistantEngine") + "/Navigate", window.location.href);
            var operation = action.operation || "view"; if (!["view", "create", "edit", "search"].includes(operation)) return;
            if (operation === "edit") {
                if (!Number.isSafeInteger(action.targetId) || action.targetId <= 0) return;
                url.searchParams.set("targetId", String(action.targetId)); button.className = "assistant-engine-link";
            }
            if (operation === "search") {
                if (typeof action.keyword !== "string" || !action.keyword.trim() || action.keyword.length > 100) return;
                url.searchParams.set("keyword", action.keyword);
            }
            url.searchParams.set("operation", operation);
            url.searchParams.set("feature", action.featureKey); url.searchParams.set("websiteId", session.websiteId); url.searchParams.set("_site", session.websiteId);
            button.href = url.href; button.textContent = action.title; node.appendChild(button);
        });
        row.append(label, node);
        if (message.trace && typeof message.trace === "object") row.appendChild(traceDetails(message.trace));
        if (state) { var note = document.createElement("div"); note.className = "assistant-chat-state";
            note.textContent = state; note.dataset.failed = String(pendingFailed); row.appendChild(note); }
        log.appendChild(row);
        return node;
    }
    function draw(keepScroll) {
        log.replaceChildren();
        if (historyStart > 0) { var more = document.createElement("div"); more.className = "assistant-history-more"; more.textContent = "往上捲動載入較早的訊息"; log.appendChild(more); }
        messages.forEach(function (m) { bubble(m); });
        if (pending) bubble(pending, pendingFailed ? "這次未完成，內容已保留" : "已送出，等待回覆");
        waitingNode = null;
        if (busy && waitingStartedAt) {
            waitingNode = bubble({ role: "assistant", text: "正在處理你的訊息…" });
            var waitingText = document.createElement("span"); waitingText.className = "assistant-wait-message";
            var elapsed = document.createElement("small"); elapsed.className = "assistant-wait-elapsed";
            elapsed.setAttribute("aria-hidden", "true");
            waitingNode.replaceChildren(waitingText, elapsed); updateWaiting();
        }
        if (!keepScroll) scrollToEnd();
    }
    function drawAttachments() {
        var quotaMessage = session && session.quotaMessage;
        send.disabled = busy || preparing || Boolean(quotaMessage);
        attachButton.disabled = busy || preparing || Boolean(quotaMessage);
        if (quotaMessage) status.textContent = quotaMessage;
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
    function setOpen(open) { if (!open) { showHelp(false, false); showHistory(false); } panel.hidden = !open; toggle.setAttribute("aria-expanded", String(open)); persist(); if (open) { scrollToEnd(); prompt.focus(); } else toggle.focus(); }
    // 小助手修改提案確認卡：逐筆勾選後按確認才寫入；結果與來由記錄在操作紀錄。
    function proposalApi(id, suffix) {
        var url = new URL(base.replace(/\/AssistantChat$/, "/AssistantProposals") + "/" + id + (suffix || ""), window.location.href);
        url.searchParams.set("_site", session.websiteId); return url.href;
    }
    // 頁面編輯器的修改提案：按「預覽並套用」由編輯器驗證後套用（只改畫面），可復原；結果回報到操作紀錄。
    // 卡片會因重畫而重建，最新狀態記在這裡，避免舊的讀取結果把已套用的卡片畫回「尚未套用」。
    var canvasStates = new Map();
    function rememberCanvas(proposal) {
        var known = canvasStates.get(proposal.id);
        if (!known || known.revision === proposal.revision || known.state === "pending") canvasStates.set(proposal.id, proposal);
        return canvasStates.get(proposal.id);
    }
    async function fetchCanvasProposal(id) { return read(await fetch(proposalApi(id), { credentials: "same-origin", cache: "no-store" })); }
    async function loadCanvasProposal(id, card) {
        if (canvasStates.has(id)) { drawCanvasProposal(card, canvasStates.get(id)); return; }
        card.textContent = "讀取修改內容中…";
        try { drawCanvasProposal(card, rememberCanvas(await fetchCanvasProposal(id))); }
        catch (error) { card.textContent = error.message; }
    }
    async function reportCanvas(proposal, outcome, detail) {
        if (!await connect(false)) throw new Error(status.textContent || "連線已失效，請重新整理。");
        try {
            var next = await read(await fetch(proposalApi(proposal.id, "/CanvasResult"), { method: "POST", credentials: "same-origin", headers: headers(),
                body: JSON.stringify({ websiteId: session.websiteId, revision: proposal.revision, outcome: outcome, detail: detail ? String(detail).slice(0, 500) : null }) }));
            canvasStates.set(next.id, next); return next;
        } catch (error) {
            // 狀態不同步時重新讀取最新狀態，讓卡片顯示正確的按鈕。
            if (error.status === 409) { var latest = await fetchCanvasProposal(proposal.id); canvasStates.set(latest.id, latest); return latest; }
            throw error;
        }
    }
    function drawCanvasProposal(card, proposal) {
        card.replaceChildren();
        var canvas = proposal.canvas || {}, bridge = window.CokerAssistantCanvas;
        var title = document.createElement("div"); title.className = "assistant-proposal-title";
        title.textContent = proposal.title + "（" + proposal.stateText + "）"; card.appendChild(title);
        var note = document.createElement("small"); note.className = "assistant-proposal-note";
        var bar = document.createElement("div"); bar.className = "assistant-proposal-actions";
        var expired = new Date(proposal.expiresAtUtc) <= new Date();
        var reachable = !!(bridge && canvas.captureId && bridge.canApply(canvas.captureId));
        function button(text, cls, handler) { var b = document.createElement("button"); b.type = "button"; b.className = "btn btn-sm " + cls; b.textContent = text; b.addEventListener("click", handler); bar.appendChild(b); return b; }
        async function run(buttons, work) {
            buttons = buttons.filter(Boolean); buttons.forEach(function (b) { b.disabled = true; }); note.textContent = "處理中…";
            // 無法再執行的情況（permanent）保持按鈕停用，避免看起來像按了沒反應。
            try { await work(); } catch (error) { note.textContent = error.message; if (!error.permanent) buttons.forEach(function (b) { b.disabled = false; }); }
        }
        // 畫面已經套用、但狀態沒來得及回報（例如連線中斷）：補回報並提供復原。
        if ((proposal.state === "pending" || proposal.state === "undone") && reachable && bridge.canUndo(canvas.captureId)) {
            note.textContent = "已套用到畫面，正在同步狀態…";
            reportCanvas(proposal, "applied", "補回報").then(function (next) { drawCanvasProposal(card, next); }).catch(function (error) { note.textContent = error.message; });
            card.appendChild(note); return;
        }
        // 復原後可以再套用一次，方便在幾張卡片（不同版型）之間切換比較。
        var again = proposal.state === "undone";
        if ((proposal.state === "pending" || again) && !expired) {
            if (!reachable) { note.textContent = "這份修改只能在產生它的編輯畫面套用（頁面重新整理後就無法套用），請在編輯器重新選取區塊再問一次。"; }
            else {
                var apply = button(again ? "再套用一次" : "預覽並套用到畫面", "btn-success", function () {
                    run([apply, skip], async function () {
                        var outcome;
                        try { outcome = await bridge.apply(canvas); }
                        catch (error) { try { drawCanvasProposal(card, await reportCanvas(proposal, "failed", error.message)); } catch (_) { /* 結果仍顯示在卡片 */ } throw error; }
                        drawCanvasProposal(card, await reportCanvas(proposal, "applied", outcome && outcome.message));
                    });
                });
                var skip = again ? null : button("不套用", "btn-outline-secondary", function () {
                    run([apply, skip], async function () { drawCanvasProposal(card, await reportCanvas(proposal, "rejected")); });
                });
                note.textContent = again ? "已復原。可以再套用一次，或套用其他卡片比較看看。" : "畫面尚未改變。按下後會直接放進編輯器並捲動到該位置，可以復原；存檔請用頁面原本的儲存。";
            }
        } else if (proposal.state === "applied") {
            note.textContent = "已套用到畫面，尚未儲存；檢查後請用頁面原本的儲存按鈕存檔。";
            if (reachable && bridge.canUndo(canvas.captureId)) {
                var undo = button("復原", "btn-outline-secondary", function () {
                    run([undo], async function () { await bridge.undo(canvas.captureId); drawCanvasProposal(card, await reportCanvas(proposal, "undone")); });
                });
            }
        }
        if (bar.childNodes.length) card.appendChild(bar);
        card.appendChild(note);
    }
    async function loadProposal(id, card) {
        card.textContent = "讀取提案中…";
        try { drawProposal(card, await read(await fetch(proposalApi(id), { credentials: "same-origin", cache: "no-store" }))); card.dataset.loaded = "1"; }
        catch (error) { card.textContent = error.message; }
    }
    function drawProposal(card, proposal) {
        card.replaceChildren();
        var title = document.createElement("div"); title.className = "assistant-proposal-title";
        title.textContent = proposal.title + "（" + proposal.stateText + "）";
        card.appendChild(title);
        var pending = proposal.state === "pending" && new Date(proposal.expiresAtUtc) > new Date();
        // 只有一筆時不用勾選，直接按「確定修改」；多筆才顯示勾選框讓使用者排除不要的項目。
        var single = (proposal.items || []).length <= 1;
        var list = document.createElement("div"); list.className = "assistant-proposal-items";
        (proposal.items || []).forEach(function (item) {
            var row = document.createElement("label"); row.className = "assistant-proposal-item";
            var box = document.createElement("input"); box.type = "checkbox"; box.value = String(item.id); box.checked = pending; box.disabled = !pending;
            if (single) box.hidden = true;
            var text = document.createElement("span");
            var name = document.createElement("strong"); name.textContent = item.title;
            var change = document.createElement("div"); change.textContent = item.before + " → " + item.after;
            text.append(name, change);
            if (item.reason) { var reason = document.createElement("small"); reason.textContent = "理由：" + item.reason; text.appendChild(reason); }
            if (item.result) { var result = document.createElement("small"); result.className = "assistant-proposal-result"; result.textContent = "結果：" + item.result; text.appendChild(result); }
            row.append(box, text); list.appendChild(row);
        });
        card.appendChild(list);
        if (!pending) return;
        var bar = document.createElement("div"); bar.className = "assistant-proposal-actions";
        var confirm = document.createElement("button"); confirm.type = "button"; confirm.className = "btn btn-sm btn-success";
        var reject = document.createElement("button"); reject.type = "button"; reject.className = "btn btn-sm btn-outline-secondary"; reject.textContent = "不要修改";
        var note = document.createElement("small"); note.className = "assistant-proposal-note";
        function label() {
            var count = list.querySelectorAll("input:checked").length;
            confirm.textContent = single ? "確定修改" : "確定修改（" + count + " 項）";
            confirm.disabled = !single && count === 0;
        }
        label();
        list.addEventListener("change", label);
        async function decide(apply) {
            var selected = Array.from(list.querySelectorAll("input:checked")).map(function (box) { return Number(box.value); });
            if (apply && !selected.length) { note.textContent = "請至少勾選一筆。"; return; }
            confirm.disabled = true; reject.disabled = true; note.textContent = "處理中…";
            try {
                if (!await connect(false)) throw new Error(status.textContent || "連線已失效，請重新整理。");
                var decided = await read(await fetch(proposalApi(proposal.id, apply ? "/Confirm" : "/Reject"), { method: "POST", credentials: "same-origin", headers: headers(),
                    body: JSON.stringify({ websiteId: session.websiteId, revision: proposal.revision, selected: selected }) }));
                drawProposal(card, decided);
                // 讓目前頁面（例如標籤設定）重新整理列表，顯示剛寫入的結果。
                if (apply) window.dispatchEvent(new CustomEvent("coker:assistant-proposal-applied", { detail: { id: decided.id, tool: decided.tool, state: decided.state } }));
            } catch (error) { note.textContent = error.message; confirm.disabled = false; reject.disabled = false; }
        }
        confirm.addEventListener("click", function () { decide(true); });
        reject.addEventListener("click", function () { decide(false); });
        bar.append(confirm, reject, note); card.appendChild(bar);
    }
    async function read(response) {
        var data;
        try { data = await response.json(); } catch (_) { var broken = new Error("服務回應異常（HTTP " + response.status + "），請重新整理或稍後再試。"); broken.status = response.status; throw broken; }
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
                    try { await loadConversation(saved.id, true); panel.hidden = !saved.open; draw(); }
                    catch (_) { conversationId = null; conversationVersion = null; status.textContent = "先前對話無法開啟，可從歷史紀錄選擇其他對話。"; }
                }
                draw(); toggle.setAttribute("aria-expanded", String(!panel.hidden)); persist();
            }
            root.hidden = false; drawAttachments(); if (!panel.hidden) scrollToEnd(); return true;
        } catch (error) { session = null; if (restore) root.hidden = true; status.textContent = error.message; return false; }
    }
    files.addEventListener("change", function () { var selected = Array.from(files.files); files.value = ""; addFiles(selected); });
    // 在輸入框按 Ctrl+V 貼上剪貼簿裡的圖片（例如截圖），和選擇檔案走同一套檢查。
    prompt.addEventListener("paste", function (event) {
        var items = Array.from((event.clipboardData && event.clipboardData.files) || []).filter(function (f) { return /^image\/(png|jpeg|webp)$/.test(f.type); });
        if (!items.length) return;
        event.preventDefault();
        var stamp = new Date().toTimeString().slice(0, 8).replace(/:/g, "");
        addFiles(items.map(function (f, i) {
            var ext = f.type === "image/png" ? "png" : f.type === "image/webp" ? "webp" : "jpg";
            return new File([f], "貼上的圖片-" + stamp + (items.length > 1 ? "-" + (i + 1) : "") + "." + ext, { type: f.type });
        }));
    });
    async function addFiles(selected) {
        if (busy || preparing || !selected.length) return;
        preparing = true; send.disabled = true;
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
                { var full = new Error("這段對話的圖片已滿（最多 4 張、合計 8 MiB），無法再加入。請按「開始新對話」後再加入圖片。"); full.newConversation = true; throw full; }
            attachments = combined; status.textContent = "附件已加入，尚未送出。";
        } catch (error) { if (error.newConversation) offerNewConversation(error.message); else status.textContent = error.message; }
        finally { preparing = false; send.disabled = busy; drawAttachments(); }
    }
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
        var originalText = prompt.value.trim(); if (busy || preparing || session?.quotaMessage || (!originalText && !attachments.length) || originalText.length > 4000) return;
        var draftFiles = attachments.slice(), text = originalText || "請協助分析附件。";
        var outgoing = { role: "user", text: text, displayText: text, attachmentNames: draftFiles.map(function (a) { return a.name; }), images: draftFiles.filter(function(a) { return a.mediaType.startsWith("image/"); }) };
        pending = outgoing; pendingFailed = false; busy = true; send.disabled = true; prompt.disabled = true; files.disabled = true;
        prompt.value = ""; resizePrompt(); attachments = []; startWaiting(); drawAttachments(); draw(); status.textContent = "";
        try {
            if (!await connect(false)) throw new Error(status.textContent);
            var signature = JSON.stringify({ text: text, files: draftFiles });
            if (!requestId || (retrySignature != null && retrySignature !== signature)) requestId = uuid();
            retrySignature = signature; pollProgress(requestId);
            if (!conversationId) {
                conversationId = uuid(); persist();
            }
            if (!conversationVersion) {
                var created = await read(await fetch(api("/Conversations"), { method: "POST", credentials: "same-origin", headers: headers(),
                    body: JSON.stringify({ websiteId: session.websiteId, id: conversationId, title: text }) }));
                conversationVersion = created.version;
            }
            // 開著頁面編輯器時，附上目前選取的區塊，讓助理可以讀取與修改（只用於本次請求）。
            var canvasContext = null;
            try { canvasContext = window.CokerAssistantCanvas ? window.CokerAssistantCanvas.capture() : null; }
            catch (error) { canvasContext = null; console.warn("[AI 助理] 無法讀取頁面編輯器的選取內容", error); }
            if (canvasContext) {
                outgoing.canvasNote = "編輯器：" + (canvasContext.selectedName || "未選取");
                console.info("[AI 助理] 已附上編輯器內容", { selected: canvasContext.selectedName, scope: canvasContext.scope, htmlLength: (canvasContext.html || "").length, contentId: canvasContext.contentId });
                draw();
            }
            var result = await read(await fetch(api("/Chat"), { method: "POST", credentials: "same-origin", headers: headers(),
                body: JSON.stringify({ websiteId: session.websiteId, conversationId: conversationId, requestId: requestId, version: conversationVersion,
                    messages: [{ role: "user", text: text }], attachments: draftFiles.map(function (a) { return { name: a.name, mediaType: a.mediaType, base64Data: a.base64Data }; }),
                    pageController: root.dataset.pageController, pageAction: root.dataset.pageAction, canvas: canvasContext }) }));
            if (result.websiteId !== session.websiteId || typeof result.content !== "string" || !result.content.trim() || result.content.length > 12000) throw new Error("AI 回覆不完整或過長，請縮小問題範圍。");
            conversationId = result.conversationId; conversationVersion = result.version; requestId = null; retrySignature = null;
            outgoing.text = result.userMessage ? result.userMessage.text : text; if (result.userMessage) outgoing.images = result.userMessage.images;
            if (result.trace) traces[result.requestId] = result.trace;
            messages = messages.concat([outgoing, { role: "assistant", text: traditional(result.content), actions: result.actions || [], trace: result.trace }]); pending = null;
            stopWaiting(); draw();
            try { await loadConversation(conversationId, false); } catch (_) { /* The completed reply remains visible if history refresh fails. */ }
            status.textContent = convert ? "" : "繁體轉換元件尚未載入，請更新聊天資產後重新整理。"; persist();
            if (!historyPanel.hidden) listHistory(1);
        } catch (error) {
            stopWaiting();
            pendingFailed = true; prompt.value = originalText; attachments = draftFiles;
            outgoing.trace = error.data && error.data.trace ? error.data.trace : null;
            if (session && (error.data?.quotaExhausted || error.message === "使用量到達上限，請聯繫管理者")) session.quotaMessage = error.message;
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
            if (error.data && error.data.newConversation) offerNewConversation(error.message); else status.textContent = error.message;
            persist();
        }
        finally { stopWaiting(); busy = false; send.disabled = false; prompt.disabled = false; files.disabled = false; resizePrompt(); drawAttachments(); draw(); if (!panel.hidden && (document.activeElement === document.body || root.contains(document.activeElement))) prompt.focus(); }
    });
    window.addEventListener("assistant-settings-changed", function () { if (!busy) connect(false); });
    // 頁面編輯器工具列的 AI 按鈕：開啟助理對話。
    window.addEventListener("coker-assistant:open", async function () { if (panel.hidden && await connect(false)) setOpen(true); else if (!panel.hidden) prompt.focus(); });
    connect(true);
})();
