// 系統認知頁「批次測試」：逐題呼叫 api/AssistantChat/Eval，顯示每題是否用對工具與執行過程。
(function () {
    "use strict";
    var root = document.querySelector(".js-eval");
    if (!root) return;
    var endpoint = root.dataset.endpoint.replace(/\/$/, "");
    var body = root.querySelector(".js-eval-rows"), runButton = root.querySelector(".js-eval-run"),
        stopButton = root.querySelector(".js-eval-stop"), summary = root.querySelector(".js-eval-summary");
    var session = null, rows = [], stopping = false, storageKey = "";

    function el(tag, className, text) {
        var node = document.createElement(tag);
        if (className) node.className = className;
        if (text != null) node.textContent = text;
        // 長的參數或訊息自動換行，不撐出左右捲軸（方便截圖）。
        if (tag === "pre" || tag === "div" || tag === "li") { node.style.whiteSpace = tag === "pre" ? "pre-wrap" : ""; node.style.overflowWrap = "anywhere"; }
        return node;
    }
    async function read(response) {
        var data = null;
        try { data = await response.json(); } catch (_) { /* 非 JSON */ }
        if (!response.ok) throw new Error((data && data.message) || ("HTTP " + response.status));
        return data;
    }
    function seconds(ms) { return typeof ms === "number" ? (ms / 1000).toFixed(1) + " 秒" : ""; }

    function badge(cell, text, kind) {
        cell.textContent = "";
        cell.appendChild(el("span", "badge " + kind, text));
    }

    function detail(result) {
        var box = el("div", "small");
        if (result.reasons && result.reasons.length) {
            var list = el("ul", "text-danger mb-2");
            result.reasons.forEach(function (r) { list.appendChild(el("li", null, r)); });
            box.appendChild(list);
        }
        var meta = [];
        if (result.model) meta.push("模型：" + (result.provider ? result.provider + " / " : "") + result.model);
        if (result.maxSteps) meta.push("步數上限：" + result.maxSteps);
        if (result.promptChars) meta.push("提示字數：" + result.promptChars);
        if (meta.length) box.appendChild(el("div", "text-secondary mb-1", meta.join("　")));
        if (result.reply) { box.appendChild(el("div", "fw-semibold", "回覆")); box.appendChild(el("div", "mb-2", result.reply)).style.whiteSpace = "pre-wrap"; }
        if (result.actions && result.actions.length) box.appendChild(el("div", "mb-2", "按鈕／卡片：" + result.actions.join("、")));
        if (result.verifierIssue) box.appendChild(el("div", "text-danger mb-2", "驗證：" + result.verifierIssue));
        if (result.invalidOutput) { box.appendChild(el("div", "fw-semibold", "模型原始回覆")); box.appendChild(el("pre", "small mb-2", result.invalidOutput)); }
        if (result.steps && result.steps.length) {
            box.appendChild(el("div", "fw-semibold", "工具步驟"));
            var steps = el("ol", "mb-0");
            result.steps.forEach(function (s) {
                var item = el("li");
                item.appendChild(el("strong", null, (s.title ? s.title + " " : "") + s.tool + " · " + s.status + " · " + s.durationMs + "ms"));
                if (s.arguments && s.arguments !== "{}") item.appendChild(el("pre", "small mb-1", s.arguments));
                if (s.summary) item.appendChild(el("div", "text-secondary", s.summary));
                steps.appendChild(item);
            });
            box.appendChild(steps);
        } else if (result.steps) box.appendChild(el("div", "text-secondary", "沒有呼叫任何工具。"));
        return box;
    }

    function render(cases) {
        body.textContent = "";
        rows = cases.map(function (c) {
            var tr = el("tr"), group = el("td", "text-secondary", c.group), question = el("td"),
                state = el("td", "text-secondary", "未執行"), time = el("td", "text-secondary"), tools = el("td");
            question.appendChild(el("div", null, c.question));
            question.appendChild(el("small", "text-secondary", "頁面：" + c.page + (c.note ? "　" + c.note : "")));
            var toggle = el("button", "btn btn-link btn-sm p-0", "詳情"); toggle.type = "button"; toggle.hidden = true;
            var run = el("button", "btn btn-link btn-sm p-0 ms-2", "單題"); run.type = "button";
            tools.append(toggle, run);
            tr.append(group, question, state, time, tools);
            var more = el("tr"); more.hidden = true;
            var moreCell = el("td"); moreCell.colSpan = 5; more.appendChild(moreCell);
            toggle.addEventListener("click", function () { more.hidden = !more.hidden; });
            body.append(tr, more);
            var row = { id: c.id, state: state, time: time, toggle: toggle, run: run, more: more, moreCell: moreCell };
            run.addEventListener("click", function () { if (!runButton.disabled) runAll([row]); });
            return row;
        });
    }

    function loadSession() {
        return fetch(endpoint + "/EvalCases", { credentials: "same-origin", cache: "no-store" }).then(read).then(function (data) {
            session = data; storageKey = "coker-assistant-eval:" + data.websiteId; return data;
        });
    }
    function post(row) {
        var headers = { "Content-Type": "application/json" }; headers[session.header] = session.token;
        return fetch(endpoint + "/Eval", {
            method: "POST", credentials: "same-origin", headers: headers,
            body: JSON.stringify({ websiteId: session.websiteId, caseId: row.id })
        });
    }
    // 最近一次的結果存在這台瀏覽器（重新整理或重新編譯後仍看得到），每題只留最後一次。
    function saved() { try { return JSON.parse(localStorage.getItem(storageKey) || "{}") || {}; } catch (_) { return {}; } }
    function save(id, result) {
        var all = saved(); all[id] = Object.assign({ at: new Date().toISOString() }, result);
        try { localStorage.setItem(storageKey, JSON.stringify(all)); } catch (_) { /* 空間不足時只顯示不保存 */ }
    }
    function show(row, result, expand) {
        badge(row.state, result.passed ? "通過" : "未通過", result.passed ? "bg-success" : "bg-danger");
        row.time.textContent = seconds(result.durationMs);
        row.moreCell.textContent = "";
        if (result.at) row.moreCell.appendChild(el("div", "text-secondary small mb-1", "執行時間：" + new Date(result.at).toLocaleString()));
        row.moreCell.appendChild(detail(result));
        row.toggle.hidden = false;
        row.more.hidden = !(expand && !result.passed);
    }

    async function runOne(row) {
        badge(row.state, "執行中…", "bg-secondary");
        row.time.textContent = ""; row.toggle.hidden = true; row.more.hidden = true; row.moreCell.textContent = "";
        var result;
        try {
            var response = await post(row);
            // 400 通常是防偽權杖失效（例如登入狀態更新）：重新取得權杖後重試一次。
            if (response.status === 400) { await loadSession(); response = await post(row); }
            result = await read(response);
        } catch (error) { result = { passed: false, reasons: [error.message] }; }
        result.at = new Date().toISOString();
        save(row.id, result);
        show(row, result, true);
        return !!result.passed;
    }

    async function runAll(list) {
        stopping = false; runButton.disabled = true; stopButton.hidden = false;
        var passed = 0, done = 0, started = Date.now();
        for (var i = 0; i < list.length; i++) {
            if (stopping) break;
            summary.textContent = "執行中 " + (i + 1) + " / " + list.length;
            if (await runOne(list[i])) passed++;
            done++;
        }
        summary.textContent = (stopping ? "已停止。" : "完成。") + "通過 " + passed + " / " + done + "，共 " + seconds(Date.now() - started);
        runButton.disabled = false; stopButton.hidden = true;
    }

    runButton.addEventListener("click", function () { runAll(rows); });
    stopButton.addEventListener("click", function () { stopping = true; stopButton.hidden = true; summary.textContent = "目前這題結束後停止…"; });

    loadSession().then(function (data) {
        render(data.cases || []);
        var last = saved();
        rows.forEach(function (row) { if (last[row.id]) show(row, last[row.id], false); });
    }).catch(function (error) {
        body.textContent = "";
        var tr = el("tr"), td = el("td", "text-danger", "無法載入測試題：" + error.message); td.colSpan = 5; tr.appendChild(td); body.appendChild(tr);
        runButton.disabled = true;
    });
})();
