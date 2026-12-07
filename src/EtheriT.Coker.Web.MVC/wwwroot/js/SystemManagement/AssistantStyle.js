(function () {
    "use strict";
    function init() {
        var root = document.getElementById("AssistantStyleSettings");
        if (!root || root.dataset.initialized) return;
        root.dataset.initialized = "true";
        var base = root.dataset.apiBase, session, busy = false;
        var fields = root.querySelector("#AssistantStyleFields"), status = root.querySelector("#AssistantStyleStatus");
        var enabled = root.querySelector("#AssistantEnabled"), tone = root.querySelector("#AssistantTone"), detail = root.querySelector("#AssistantDetail");
        function render() { fields.disabled = busy || !session || root.dataset.canEdit !== "true"; }
        async function read(response) {
            var data = await response.json();
            if (!response.ok) throw new Error(data.message || "無法處理助理設定，請確認權限並重試。");
            return data;
        }
        async function load() {
            if (busy) return;
            busy = true; session = null; render();
            try {
                session = await read(await fetch(base + "/Style", { cache: "no-store", credentials: "same-origin" }));
                if (String(session.websiteId) !== document.querySelector('meta[name="coker-website-id"]').content) throw new Error("站台已切換，請重新整理。");
                enabled.checked = session.style.enabled; tone.value = session.style.tone; detail.value = session.style.detail;
                status.textContent = "助理設定獨立儲存，不會變更原有匯入或畫布的開關。";
            } catch (error) { session = null; status.textContent = error.message; }
            finally { busy = false; render(); }
        }
        root.querySelector("#AssistantStyleReload").addEventListener("click", load);
        root.querySelector("#AssistantStyleSave").addEventListener("click", async function () {
            if (busy || !session || root.dataset.canEdit !== "true") return;
            busy = true; render();
            try {
                var headers = { "Content-Type": "application/json" }; headers[session.header || "RequestVerificationToken"] = session.token;
                var result = await read(await fetch(base + "/Style", { method: "POST", credentials: "same-origin", headers: headers,
                    body: JSON.stringify({ websiteId: session.websiteId, revision: session.revision,
                        style: { enabled: enabled.checked, tone: tone.value, detail: detail.value } }) }));
                session.revision = result.revision;
                status.textContent = "已儲存助理設定；接下來的對話會使用新語氣。";
                window.dispatchEvent(new Event("assistant-settings-changed"));
            } catch (error) { status.textContent = error.message; }
            finally { busy = false; render(); }
        });
        load();
    }
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();
})();
