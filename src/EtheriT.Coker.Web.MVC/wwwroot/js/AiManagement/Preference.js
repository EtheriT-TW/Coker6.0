(function () {
    "use strict";
    function init() {
        var root = document.getElementById("AiPreferenceEditor");
        if (!root || root.dataset.initialized) return;
        root.dataset.initialized = "true";
        var session = null, busy = false, endpoint = root.dataset.endpoint;
        var fields = root.querySelector("#AiPreferenceFields"), status = root.querySelector("#AiPreferenceStatus");
        var tone = root.querySelector("#AiPreferenceTone"), detail = root.querySelector("#AiPreferenceDetail");
        function render() { fields.disabled = busy || !session || root.dataset.canEdit !== "true"; }
        async function read(response) {
            var data;
            try { data = await response.json(); } catch (_) { throw new Error("無法讀取偏好，請重新載入或檢查權限。"); }
            if (!response.ok) throw new Error(data.message || "偏好操作失敗，請確認權限並重試。");
            return data;
        }
        async function load() {
            if (busy) return;
            busy = true; session = null; render();
            try {
                var data = await read(await fetch(endpoint, { credentials: "same-origin", cache: "no-store" }));
                if (String(data.websiteId) !== document.querySelector('meta[name="coker-website-id"]').content) throw new Error("站台已切換，請重新整理。");
                tone.value = data.preference.tone; detail.value = data.preference.detail; session = data;
                status.textContent = "已載入。變更後請儲存；不會自動推測或學習新的偏好。";
            } catch (error) { status.textContent = error.message; }
            finally { busy = false; render(); }
        }
        root.querySelector("#AiPreferenceReload").addEventListener("click", load);
        root.querySelector("#AiPreferenceSave").addEventListener("click", async function () {
            if (busy || !session || root.dataset.canEdit !== "true") return;
            busy = true; render();
            try {
                var headers = { "Content-Type": "application/json" }; headers[session.header || "RequestVerificationToken"] = session.token;
                var data = await read(await fetch(endpoint, { method: "POST", credentials: "same-origin", headers: headers,
                    body: JSON.stringify({ websiteId: session.websiteId, revision: session.revision, preference: { tone: tone.value, detail: detail.value } }) }));
                session.revision = data.revision; status.textContent = "已儲存，接下來的對話會採用新設定。下方紀錄請重新整理頁面查看。";
            } catch (error) { status.textContent = error.message; }
            finally { busy = false; render(); }
        });
        load();
    }
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();
})();
