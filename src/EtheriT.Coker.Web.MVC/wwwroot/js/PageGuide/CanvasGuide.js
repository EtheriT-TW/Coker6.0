// 畫布編輯器（GrapesJS）的教學：工具列的「?」、第一次使用的詢問、請 AI 協助排版。
// 各頁的畫布共用。步驟格式見 js/PageGuide/PageGuide.js。
//
// 下列功能的按鈕、流程或文字異動時，這裡的教學要一起更新：
//   js/Grapes/index.js、js/Grapes/grapesjs-Coker6.js（工具列、儲存、發布、還原歷程）
//   packages/EtheriT.Coker.GrapesJS（面板、文字工具、圖片、連結、匯入原始碼）
(function (guide) {
    "use strict";
    if (!guide) return;

    var GUIDE_KEY = "canvas";
    var IMPORT = "gjs-open-import-webpage";
    var LONG_SOURCE = 30000;
    var editor = null;
    var helpButton = null;

    /* ---------- 編輯器 ---------- */

    function find(selector) {
        var container = editor && editor.getContainer();
        if (!container) return null;
        return Array.prototype.filter.call(container.querySelectorAll(selector), guide.isVisible)[0] || null;
    }

    // 工具列按鈕沒有固定的 class，畫面上的順序也可能和登記的順序不同，所以先替按鈕加上自己的識別。
    function button(panelId, id) {
        return function () {
            var model = editor && editor.Panels.getButton(panelId, id);
            if (!model) return null;
            var attributes = model.get("attributes") || {};
            if (attributes["data-guide-button"] !== id) {
                model.set("attributes", Object.assign({}, attributes, { "data-guide-button": id }));
            }
            return find('.gjs-pn-' + panelId + ' [data-guide-button="' + id + '"]');
        };
    }

    function part(selector) { return function () { return find(selector); }; }
    function showPanel(id) {
        return function () {
            var item = editor.Panels.getButton("views", id);
            if (item) item.set("active", true);
        };
    }
    function modalOpen() { return editor.Modal.isOpen(); }
    function modalClosed() { return !editor.Modal.isOpen(); }
    function editing() { return !!editor.getEditing(); }
    function hasSelection() {
        var selected = editor.getSelected();
        return !!selected && selected !== editor.getWrapper();
    }

    var canvas = part(".gjs-cv-canvas");
    var modal = part(".gjs-mdl-dialog");
    var save = button("options", "panelSave");
    var publish = button("options", "panelImport");

    // 沒有這個按鈕的畫布略過這一步。
    function intro(target, text, extra) {
        return Object.assign({ target: target, text: text, look: true, skip: function () { return !target(); } }, extra);
    }

    function finish() {
        return [
            { target: save, text: "按這裡儲存草稿，網站上還看不到。", skip: function () { return !save(); } },
            { target: publish, text: "都改好了再按這裡發布，網站才會更新。", skip: function () { return !publish(); } }
        ];
    }

    /* ---------- 教學內容 ---------- */

    var blockAdded = false;

    var guides = [
        {
            id: "tour",
            icon: "explore",
            title: "認識編輯畫面",
            description: "一步一步介紹每個按鈕",
            keywords: "新手 開始 介紹 工具列 按鈕 說明 教學 全部",
            steps: [
                intro(canvas, "這裡是頁面內容。點一下選取，點兩下修改。", { side: "center" }),
                intro(part(".gjs-pn-devices-c"), "切換電腦、平板、手機的畫面。"),
                // 依畫面由左到右，一個按鈕一步；工具列新增按鈕時這裡也要補上。
                intro(button("options", "sw-visibility"), "顯示每個區塊的虛線框。"),
                intro(button("options", "preview"), "「眼睛」預覽完成後的樣子。"),
                intro(button("options", "fullscreen"), "放大成全螢幕，再按一次恢復。"),
                intro(button("options", "export-template"), "查看這一頁的原始碼。"),
                intro(button("options", "cokerExternalAssets"), "檢查用到其他網站的圖片。"),
                intro(button("options", "undo"), "改錯了，按這裡復原。"),
                intro(button("options", "redo"), "復原太多時，按這裡取消復原。"),
                intro(button("options", "panelRestoreHistory"), "找回以前儲存過的版本。"),
                intro(button("options", IMPORT), "貼上原始碼，會取代整頁內容。"),
                intro(button("options", "canvas-clear"), "清空整頁內容，請小心使用。"),
                intro(save, "儲存草稿，網站上還看不到。"),
                intro(publish, "發布後，網站才會更新。"),
                intro(button("views", "open-sm"), "「畫筆」改大小、顏色和間距。", { before: showPanel("open-sm") }),
                intro(button("views", "open-tm"), "「齒輪」設定選到的內容。", { before: showPanel("open-tm") }),
                intro(button("views", "open-layers"), "「圖層」不好點到的內容，從這裡選。", { before: showPanel("open-layers") }),
                intro(button("views", "open-blocks"), "「＋」把新的內容拖進頁面。", { before: showPanel("open-blocks") })
            ]
        },
        {
            id: "ai-layout",
            icon: "auto_awesome",
            title: "請 AI 協助排版",
            description: "複製一段話給 ChatGPT、Claude 或 Gemini",
            keywords: "AI GPT ChatGPT Claude Gemini Copilot 人工智慧 版面 設計 美化 原始碼 HTML 匯入",
            run: openAiWindow
        },
        {
            id: "text",
            icon: "edit_note",
            title: "修改文字",
            description: "換文字、粗體、顏色和字級",
            keywords: "內文 文章 標題 錯字 字體 大小 顏色 粗體",
            steps: [
                { target: canvas, side: "center", text: "點兩下要改的文字。", until: editing },
                {
                    target: part(".gjs-rte-toolbar"),
                    also: canvas,
                    side: "top",
                    text: "直接打字；上方的工具可以改粗體、字級和顏色。改好後點其他地方。",
                    until: function () { return !editing(); }
                }
            ].concat(finish())
        },
        {
            id: "image",
            icon: "image",
            title: "更換圖片",
            description: "換成新的照片或圖片",
            keywords: "照片 相片 圖檔 上傳 替換 banner",
            steps: [
                { target: canvas, side: "center", text: "點兩下要更換的圖片。", until: modalOpen },
                { target: modal, text: "選一張圖片，或上傳新的。", until: modalClosed }
            ].concat(finish())
        },
        {
            id: "add",
            icon: "add_box",
            title: "加入新內容",
            description: "把文字、圖片或欄位放進頁面",
            keywords: "新增 區塊 元件 影片 地圖 欄位 拖曳",
            steps: [
                {
                    target: part(".gjs-pn-views-container"),
                    also: canvas,
                    before: function () { blockAdded = false; showPanel("open-blocks")(); },
                    text: "按住想要的內容，拖到左邊的頁面。",
                    until: function () { return blockAdded; }
                }
            ].concat(finish())
        },
        {
            id: "arrange",
            icon: "open_with",
            title: "移動、複製或刪除",
            description: "調整內容的順序",
            keywords: "排序 位置 搬移 拖曳 移除 刪掉 垃圾桶",
            steps: [
                { target: canvas, side: "center", text: "點一下要調整的內容。", until: hasSelection },
                {
                    target: part(".gjs-toolbar"),
                    also: canvas,
                    text: "按住十字拖曳可以移動，旁邊是複製和刪除。",
                    missing: "請先點一下要調整的內容。"
                }
            ].concat(finish())
        },
        {
            id: "style",
            icon: "brush",
            title: "調整大小、顏色和間距",
            description: "改變選到內容的外觀",
            keywords: "樣式 背景 邊框 圓角 寬度 高度 留白 字型",
            steps: [
                { target: canvas, side: "center", text: "點一下要調整的內容。", until: hasSelection },
                {
                    target: part(".gjs-pn-views-container"),
                    also: canvas,
                    before: showPanel("open-sm"),
                    text: "在這裡調整，頁面會馬上變化。"
                }
            ].concat(finish())
        },
        {
            id: "device",
            icon: "devices",
            title: "查看手機版",
            description: "看平板和手機上的樣子",
            keywords: "RWD 響應式 平板 行動 預覽",
            steps: [
                { target: button("devices-c", "set-device-mobile"), text: "按這裡切換成手機。", click: true },
                { target: canvas, side: "center", text: "這就是手機上的樣子。", look: true },
                { target: button("devices-c", "set-device-desktop"), text: "按這裡切回電腦。", click: true }
            ]
        },
        {
            id: "restore",
            icon: "history",
            title: "改錯了，想復原",
            description: "回到上一步或以前的版本",
            keywords: "還原 歷程 上一步 取消 回復 舊版 備份 清空 不見 救回 網站上的版本",
            steps: [
                intro(button("options", "undo"), "按這裡回到上一步，可以連續按。"),
                intro(button("options", "redo"), "復原太多時，按這裡取消復原。"),
                intro(button("options", "panelRestoreHistory"), "要回到以前的版本或目前網站上的內容，按這裡選。")
            ]
        },
        {
            id: "publish",
            icon: "cloud_upload",
            title: "儲存與發布",
            description: "讓網站顯示修改後的內容",
            keywords: "草稿 上線 更新 存檔 公開",
            steps: finish()
        }
    ].map(function (item) { return Object.assign(item, { testing: true, desktopOnly: true }); });

    var importSteps = [
        {
            target: button("options", IMPORT),
            before: function () { originalSource = null; },
            text: "按這裡打開「匯入原始碼」。",
            until: modalOpen
        },
        {
            target: modal,
            text: "按 Ctrl+A 全選，再按 Ctrl+V 貼上。整頁會換成新的內容。",
            ready: selectSource,
            until: sourcePasted
        },
        { target: part(".gjs-mdl-dialog .gjs-btn-import"), text: "按「匯入」。", until: modalClosed },
        { target: canvas, side: "center", text: "看看結果。圖片可以點兩下更換。" },
        intro(button("options", "undo"), "不滿意，按這裡復原。")
    ];

    /* ---------- 請 AI 協助排版 ---------- */

    function sourceEditor() {
        var element = find(".gjs-mdl-dialog .CodeMirror");
        return element && element.CodeMirror;
    }

    var originalSource = null;

    // 先幫忙全選，使用者直接貼上也能取代原本的內容。
    function selectSource() {
        var source = sourceEditor();
        if (!source) return;
        originalSource = source.getValue();
        source.focus();
        source.execCommand("selectAll");
    }

    function sourcePasted() {
        var source = modalOpen() && sourceEditor();
        if (!source || originalSource === null) return false;
        var value = source.getValue();
        if (value === originalSource) return false;
        // 連同 AI 的說明一起貼上時，只留下程式碼區塊。
        var block = value.match(/```[\w-]*\s*\n([\s\S]*?)```/);
        if (block) {
            value = block[1].trim();
            source.setValue(value);
        }
        return /<[a-z][\s\S]*>/i.test(value);
    }

    function currentSource() {
        var html = editor.getHtml().replace(/^\s*<body[^>]*>|<\/body>\s*$/gi, "")
            // 還沒放圖片的位置是一長串預設圖示，不必給 AI。
            .replace(/src="data:image\/svg\+xml[^"]*"/gi, 'src=""').trim();
        var css = editor.getCss({ avoidProtected: true }) || "";
        return html ? html + (css.trim() ? "\n<style>\n" + css.trim() + "\n</style>" : "") : "";
    }

    function buildPrompt(request, source) {
        var rules = [
            "只回覆一個程式碼區塊，不要加說明。先放完整的 HTML，CSS 全部放在最後的一個 <style> 裡，不要省略任何內容。",
            "網站已經有 Bootstrap 5 和 Font Awesome，可以直接使用。不要載入其他 CSS、字型或套件。",
            "不要使用 <html>、<head>、<body>、<script>、<form>，也不要寫行內 style 或 onclick 這類事件。",
            "網站已經有頁首和頁尾，不用再做。每個段落用 <section>，標題從 <h2> 開始。",
            "新增的 CSS 只用自己命名的 class，以 ai- 開頭。不要改 body、h2、.container、.row 這類整個網站共用的樣式。",
            "電腦、平板和手機都要好看，文字和背景的對比要清楚。"
        ].concat(source ? [
            "原本的文字、圖片網址、連結、id 和 class 都要保留，不要刪減，也不要自己編造內容。",
            "有 data- 開頭屬性的區塊是網站功能，整塊照原樣保留，只能換位置。",
            "原本的 CSS 還會用到的部分，要一起放進 <style>。"
        ] : [
            "我沒有提供的資訊不要編造，例如價格、電話和數據，請寫「請填入」。",
            "需要圖片的地方用 <img src=\"\" alt=\"圖片說明\">，我會自己換上圖片。"
        ]);
        return [
            source ? "請幫我重新排版下面的網頁內容，給我可以直接貼上的原始碼。" : "請幫我做一個網頁內容的版面，給我可以直接貼上的原始碼。",
            "",
            "我想要的樣子：",
            request || "版面清楚、好閱讀，重點明顯。",
            "",
            "請遵守：",
            rules.map(function (rule, index) { return (index + 1) + ". " + rule; }).join("\n")
        ].concat(source ? ["", "目前的原始碼：", "```html", source, "```"] : []).join("\n");
    }

    function copyText(field) {
        function fallback() {
            field.focus();
            field.select();
            return document.execCommand("copy") ? Promise.resolve() : Promise.reject();
        }
        return navigator.clipboard && window.isSecureContext
            ? navigator.clipboard.writeText(field.value).catch(fallback)
            : fallback();
    }

    function openAiWindow() {
        var make = guide.make;
        var source = currentSource();
        var element = guide.makeWindow("page-guide-ai", "請 AI 協助排版");
        var body = make("div", "page-guide-window-body");

        var choice = make("div", "btn-group page-guide-choice");
        choice.setAttribute("role", "group");
        choice.setAttribute("aria-label", "要排版的內容");
        var useCurrent = !!source;
        var choices = [["整理這一頁", true], ["做新的版面", false]].map(function (item) {
            var option = make("button", "btn btn-outline-primary", item[0]);
            option.disabled = item[1] && !source;
            option.addEventListener("click", function () { useCurrent = item[1]; refresh(); });
            choice.append(option);
            return { option: option, value: item[1] };
        });

        var requestLabel = make("label", "", "想要什麼樣子？");
        var request = make("textarea", "form-control");
        request.id = "PageGuideAiRequest";
        requestLabel.htmlFor = request.id;
        request.rows = 3;

        var promptLabel = make("label", "", "這段話貼給 AI");
        var prompt = make("textarea", "form-control page-guide-prompt");
        prompt.id = "PageGuideAiPrompt";
        promptLabel.htmlFor = prompt.id;
        prompt.readOnly = true;
        prompt.rows = 7;

        var note = make("p", "page-guide-note");
        note.setAttribute("role", "status");
        var links = make("div", "page-guide-ai-links");
        [["ChatGPT", "https://chatgpt.com/"], ["Claude", "https://claude.ai/"], ["Gemini", "https://gemini.google.com/"]].forEach(function (item) {
            var link = make("a", "btn btn-outline-secondary btn-sm", item[0]);
            link.href = item[1];
            link.target = "_blank";
            link.rel = "noopener noreferrer";
            links.append(link);
        });

        var foot = make("div", "page-guide-window-foot");
        var copy = make("button", "btn btn-primary", "複製這段話");
        var paste = make("button", "btn btn-outline-primary", "拿到原始碼了，去貼上");
        foot.append(copy, paste);

        function refresh() {
            choices.forEach(function (item) {
                var active = item.value === useCurrent;
                item.option.classList.toggle("active", active);
                item.option.setAttribute("aria-pressed", String(active));
            });
            request.placeholder = useCurrent
                ? "例如：圖片放左邊，重點用卡片排成三欄"
                : "例如：咖啡豆介紹，要有特色、沖煮方式和常見問題";
            prompt.value = buildPrompt(request.value.trim(), useCurrent ? source : "");
            note.textContent = useCurrent && source.length > LONG_SOURCE ? "這一頁內容很多，貼回來後請檢查有沒有少。" : "";
        }

        request.addEventListener("input", refresh);
        copy.addEventListener("click", function () {
            copyText(prompt).then(function () {
                note.textContent = "已複製。貼給 AI，再把它給的原始碼全部複製回來。";
            }, function () {
                prompt.focus();
                prompt.select();
                note.textContent = "請按 Ctrl+C 複製。";
            });
        });
        paste.addEventListener("click", function () {
            guide.start({ id: "ai-import", steps: importSteps.concat(finish()) });
        });

        body.append(choice, requestLabel, request, promptLabel, prompt, note, links);
        element.append(body, foot);
        refresh();
        guide.openWindow(element, { opener: helpButton(), focus: request });
    }

    /* ---------- 帳號的學習紀錄 ---------- */

    // 讀不到紀錄時不主動詢問，「?」仍可使用。
    function shouldAsk() {
        return fetch("/api/GuideRecord/ShouldAsk?key=" + GUIDE_KEY, { credentials: "same-origin" })
            .then(function (response) { return response.ok ? response.json() : null; })
            .then(function (result) { return !!result && result.shouldAsk === true; })
            .catch(function () { return false; });
    }

    // status：Learned 學過、Later 24 小時後再問、Never 不再詢問。
    function record(status) {
        fetch("/api/GuideRecord/Save", {
            method: "POST",
            credentials: "same-origin",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ key: GUIDE_KEY, status: status })
        }).catch(function () { });
    }

    function remindHelp() {
        guide.start({
            id: "help",
            steps: [{ target: helpButton, look: true, text: "忘記時，點這裡的「?」就能再看。", next: "知道了" }]
        });
    }

    function onEnd(ended, finished) {
        if (ended.id !== "tour") return;
        if (finished) record("Learned");
        remindHelp();
    }

    function askFirstTime() {
        var make = guide.make;
        var element = guide.makeWindow("page-guide-ask", "第一次使用編輯器嗎？", false);
        var body = make("div", "page-guide-window-body");
        body.append(make("p", "", "帶你認識每個按鈕，約一分鐘。"));
        var foot = make("div", "page-guide-window-foot");
        [
            // 先記成下次再提醒，做完才算學過；中途離開的人隔天會再問。
            ["開始教學", "btn btn-primary", "Later", function () { guide.start(guides[0], onEnd); }],
            ["下次再提醒我", "btn btn-outline-primary", "Later", remindHelp],
            ["不需要提醒我", "btn btn-outline-secondary", "Never", remindHelp]
        ].forEach(function (item) {
            var choice = make("button", item[1], item[0]);
            choice.addEventListener("click", function () {
                guide.hideWindow();
                record(item[2]);
                item[3]();
            });
            foot.append(choice);
        });
        element.append(body, foot);
        guide.openWindow(element, { onDismiss: function () { record("Later"); remindHelp(); } });
    }

    // 等內容載入、訊息與其他視窗都關閉後才詢問，避免蓋住使用者正在做的事。
    function askWhenIdle() {
        var timer = window.setInterval(function () {
            var busy = guide.isBusy() || modalOpen() || editing() || !helpButton()
                || document.querySelector(".swal2-container, .modal.show, .offcanvas.show");
            if (busy) return;
            window.clearInterval(timer);
            askFirstTime();
        }, 800);
    }

    function attach(target) {
        var usable = guide.available(guides);
        if (!usable.length) return;
        target.Panels.addButton("options", {
            id: "cokerCanvasGuide",
            className: "someClass",
            label: '<i title="操作教學" class="fa fa-circle-question"></i>',
            attributes: { title: "操作教學" },
            togglable: false,
            command: function () {
                editor = target;
                guide.openList({ guides: usable, hint: "輸入想做的事，例如：圖片", onEnd: onEnd }, helpButton());
            }
        });
        editor = target;
        helpButton = button("options", "cokerCanvasGuide");
        target.on("block:drag:stop", function (component) { if (component) blockAdded = true; });

        // 編輯器可能先建立、之後才顯示，第一次看得到時才詢問。
        if (guide.isPhone() || !window.IntersectionObserver) return;
        var observer = new IntersectionObserver(function (entries) {
            if (!entries.some(function (entry) { return entry.isIntersecting; })) return;
            observer.disconnect();
            shouldAsk().then(function (ask) { if (ask) askWhenIdle(); });
        });
        observer.observe(target.getContainer());
    }

    document.addEventListener("coker:canvas-ready", function (event) {
        // 電子報的編輯器按鈕不同，另外製作。
        if (!event.detail.newsletter) attach(event.detail.editor);
    });
})(window.CokerPageGuide);
