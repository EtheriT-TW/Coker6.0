// 頁面、文章、商品、檔案編輯畫面底下的舊網址對照（Views/Shared/_OldUrlEditor.cshtml）。
Coker.extend({
    OldUrl: (function () {
        const root = "/api/OldUrl/";
        // 快速切換編輯項目時，只顯示最後一次的結果。
        const sequences = {};

        function query(state, extra) {
            return "?" + new URLSearchParams({ websiteId: state.websiteId, kind: state.kind, targetId: state.id, ...extra });
        }

        async function post(state, action, extra, data) {
            const token = await _c.request.get(root + "RequestToken" + query(state));
            return _c.request.post(root + action + query(state, extra), data, { headers: { [token.headerName]: token.token } });
        }

        // 中文網址還原成看得懂的文字；舊站若用 Big5 編碼會解不開，照原樣顯示。
        function readable(url) {
            try {
                return decodeURI(url);
            } catch {
                return url;
            }
        }

        function element(tag, className, text) {
            const node = document.createElement(tag);
            node.className = className;
            if (text != null) node.textContent = text;
            return node;
        }

        function button(className, text, onClick) {
            const node = element("button", "btn btn-sm flex-shrink-0 " + className, text);
            node.type = "button";
            node.addEventListener("click", onClick);
            return node;
        }

        function setMessage(state, text, className) {
            const node = state.section.querySelector("[data-old-url-message]");
            node.textContent = text;
            node.className = "small mt-2 mb-0 " + (className ?? "");
        }

        const isCurrent = state => sequences[state.kind] === state.sequence;

        function row(state, item) {
            const node = element("li", "list-group-item d-flex align-items-start justify-content-between gap-2");
            const content = element("div", "text-break");
            const link = element("a", "", readable(item.oldUrl));
            link.href = item.oldUrl;
            link.target = "_blank";
            link.rel = "noopener noreferrer";
            content.append(link, item.newUrl
                ? element("div", "small text-body-secondary", "跳到 " + readable(item.newUrl))
                : element("div", "small text-danger", "目前已下架或不在上架期間，訪客會看到 404。"));
            // 在原地確認：檔案的引用視窗點到外面會關閉，不能用彈出的確認視窗。
            const remove = button("btn-outline-danger", "刪除", () => toggle(true));
            remove.setAttribute("aria-label", "刪除舊網址 " + readable(item.oldUrl));
            const confirm = element("div", "d-flex flex-wrap justify-content-end gap-1 flex-shrink-0 d-none");
            const cancel = button("btn-outline-secondary", "取消", () => toggle(false));
            const edit = button("btn-outline-primary", "編輯", () => {
                node.replaceChildren(editor(state, item, () => {
                    const restored = row(state, item);
                    node.replaceWith(restored);
                    restored.querySelector("button").focus();
                }));
                node.querySelector("input").focus();
            });
            edit.setAttribute("aria-label", "編輯舊網址 " + readable(item.oldUrl));
            const actions = element("div", "d-flex flex-wrap justify-content-end gap-1 flex-shrink-0");
            actions.append(edit, remove);
            confirm.append(button("btn-danger", "確定刪除", () =>
                void save(state, () => post(state, "Delete", { id: item.id }), "已刪除。")), cancel);
            function toggle(confirming) {
                actions.classList.toggle("d-none", confirming);
                confirm.classList.toggle("d-none", !confirming);
                (confirming ? cancel : remove).focus();
            }
            node.append(content, actions, confirm);
            return node;
        }

        function editor(state, item, cancel) {
            const box = element("div", "row g-2 flex-grow-1");
            const field = element("div", "col-12 col-sm");
            const input = element("input", "form-control");
            input.type = "text";
            input.maxLength = 2048;
            input.autocomplete = "off";
            // 用原始編碼，避免只改一部分卻讓其他字元的編碼跟著變。
            input.value = item.oldUrl;
            input.setAttribute("aria-label", "編輯舊網址");
            const submit = () => {
                const url = input.value.trim();
                if (url === item.oldUrl) return cancel();
                void save(state, () => post(state, "Save", { id: item.id }, { url }), "已更新。");
            };
            onEnter(input, submit);
            field.append(input);
            const actions = element("div", "col-12 col-sm-auto d-flex align-items-center justify-content-end gap-1");
            actions.append(button("btn-primary", "儲存", submit), button("btn-outline-secondary", "取消", cancel));
            box.append(field, actions);
            return box;
        }

        // 選單的區塊在表單裡，按 Enter 不能送出整張表單。
        function onEnter(input, action) {
            input.onkeydown = event => {
                if (event.key !== "Enter" || event.isComposing) return;
                event.preventDefault();
                action();
            };
        }

        async function load(state) {
            const result = await _c.request.get(root + "List" + query(state), null);
            if (!isCurrent(state)) return;
            state.section.classList.toggle("d-none", !result.rows);
            const rows = result.rows ?? [];
            state.section.querySelector("[data-old-url-rows]").replaceChildren(...(rows.length > 0
                ? rows.map(item => row(state, item))
                : [element("li", "list-group-item text-body-secondary", "還沒有舊網址。")]));
        }

        async function save(state, action, success) {
            if (state.saving) return false;
            state.saving = true;
            const controls = [...state.section.querySelectorAll("button, input")];
            controls.forEach(control => { control.disabled = true; });
            setMessage(state, "處理中…");
            try {
                const result = await action();
                await load(state);
                if (isCurrent(state)) setMessage(state, result?.warning || success, result?.warning ? "text-danger" : "text-success");
                return true;
            } catch (error) {
                if (isCurrent(state)) setMessage(state, error.message, "text-danger");
                return false;
            } finally {
                state.saving = false;
                // 已經切換到別的項目時，按鈕由那一次的 show 負責。
                if (isCurrent(state)) controls.forEach(control => { control.disabled = false; });
            }
        }

        async function add(state) {
            const input = state.section.querySelector("[data-old-url-input]");
            const url = input.value.trim();
            if (!url) {
                setMessage(state, "請輸入舊網址。", "text-danger");
                input.focus();
                return;
            }
            if (await save(state, () => post(state, "Save", {}, { url }), "已新增。") && isCurrent(state)) input.value = "";
        }

        return {
            // kind：Menu、Article、Product、File；id 為 0＝還沒存過，不顯示。
            show: async function (kind, id) {
                const section = document.querySelector(`[data-old-url="${kind}"]`);
                if (!section) return;
                const sequence = sequences[kind] = (sequences[kind] ?? 0) + 1;
                const state = { kind, id, sequence, section, websiteId: section.dataset.websiteId, saving: false };
                const input = section.querySelector("[data-old-url-input]");
                section.classList.add("d-none");
                section.querySelectorAll("button, input").forEach(control => { control.disabled = false; });
                input.value = "";
                setMessage(state, "");
                if (!(Number(id) > 0)) return;
                section.querySelector("[data-old-url-add]").onclick = () => void add(state);
                onEnter(input, () => void add(state));
                try {
                    await load(state);
                } catch (error) {
                    if (!isCurrent(state)) return;
                    section.querySelector("[data-old-url-rows]").replaceChildren();
                    section.classList.remove("d-none");
                    setMessage(state, error.message, "text-danger");
                }
            }
        };
    })()
});
