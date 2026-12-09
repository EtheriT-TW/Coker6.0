(function ($) {
    "use strict";
    $(function () {
        var stopped = false, timer = null, polling = false, requests = new Set();
        function closed(status) { return ["resolved", "human-confirmed", "verified", "dismissed"].indexOf(status) >= 0; }
        function track(request) { requests.add(request); request.always(function () { requests.delete(request); }); return request; }
        function apply(node, result) {
            if (stopped || !node.isConnected || !result || result.key !== node.dataset.key || typeof result.status !== "string" ||
                typeof result.revision !== "string" || !/^[0-9a-f-]{36}$/i.test(result.revision)) return false;
            var form = node.querySelector("form");
            if (form) {
                form.elements.revision.value = result.revision;
                if (typeof result.featureKey === "string") form.elements.feature.value = result.featureKey;
                if (typeof result.topic === "string") form.elements.topic.value = result.topic;
                if (typeof result.note === "string") form.elements.note.value = result.note;
            }
            node.dataset.status = result.status;
            if (typeof result.featureName === "string" && typeof result.topic === "string") node.querySelector("strong").textContent = result.featureName + " · " + result.topic;
            if (closed(result.status)) {
                var history = document.querySelector(".js-knowledge-history"), item = document.createElement("p"), description = document.createElement("span");
                item.className = "mt-2"; item.textContent = node.querySelector("strong").textContent;
                description.className = "text-secondary"; description.textContent = result.validation || result.statusTitle;
                item.appendChild(document.createElement("br")); item.appendChild(description);
                if (history) { history.hidden = false; history.querySelector(".js-knowledge-history-items").prepend(item); }
                node.remove();
            } else {
                node.querySelector(".js-knowledge-status").textContent = result.statusTitle;
                node.querySelector(".js-knowledge-description").textContent = result.validation || "系統正在比對最新來源。";
            }
            var empty = document.querySelector(".js-knowledge-empty");
            if (empty) empty.hidden = !!document.querySelector(".js-knowledge-gap");
            return true;
        }
        function status(node) { return track(Coker.AiManagement.KnowledgeGapStatus({ websiteId: node.dataset.site, key: node.dataset.key })); }
        function schedule(delay) { clearTimeout(timer); if (!stopped) timer = setTimeout(poll, delay); }
        function poll() {
            if (stopped || polling) return;
            if (document.hidden) { schedule(5000); return; }
            var pending = Array.from(document.querySelectorAll(".js-knowledge-gap")).filter(function (node) {
                return node.dataset.busy !== "true" && ["queued", "verifying", "pending", "needs-review", "needs-manual"].indexOf(node.dataset.status) >= 0;
            });
            if (!pending.length) return;
            polling = true;
            var calls = pending.map(function (node) {
                var form = node.querySelector("form"), revision = form ? form.elements.revision.value : null;
                return status(node).done(function (result) {
                    if (node.dataset.busy === "true" || (form && form.elements.revision.value !== revision)) return;
                    apply(node, result);
                }).fail(function (xhr) {
                    if (stopped || xhr.status === 0 || node.dataset.busy === "true") return;
                    node.dataset.status = "unavailable";
                    node.querySelector(".js-knowledge-description").textContent = "暫時無法取得最新狀態，可稍後按重新比對。";
                });
            });
            $.when.apply($, calls).always(function () { polling = false; schedule(5000); });
        }
        document.querySelectorAll(".js-knowledge-actions").forEach(function (form) {
            var node = form.closest(".js-knowledge-gap");
            form.addEventListener("submit", function (event) {
                event.preventDefault();
                if (node.dataset.busy === "true") return;
                var command = event.submitter && event.submitter.value === "ignore" ? "ignore" : "verify";
                var data = $(form).serialize() + "&command=" + command;
                node.dataset.busy = "true";
                form.querySelectorAll("button").forEach(function (button) { button.disabled = true; });
                try {
                    track(Coker.AiManagement.UpdateKnowledgeGap(data)).done(function (result) {
                        if (!apply(node, result)) { Coker.sweet.toast("回應不完整，請重新整理確認處理結果。", "warning"); return; }
                        Coker.sweet.toast(command === "ignore" ? "已排除此項" : "已安排重新比對");
                    }).fail(function (xhr, resultStatus) {
                        if (stopped || resultStatus === "abort") return;
                        if (xhr.status === 409) {
                            var conflictRevision = form.elements.revision.value;
                            status(node).done(function (result) {
                                if (node.dataset.busy !== "true" && form.elements.revision.value === conflictRevision) apply(node, result);
                            });
                            Coker.sweet.toast("這筆狀態剛剛已更新，請確認最新結果後再操作。", "warning");
                        } else Coker.sweet.toast(Coker.AiManagement.errorMessage(xhr, resultStatus), "error");
                    }).always(function () {
                        node.dataset.busy = "false";
                        form.querySelectorAll("button").forEach(function (button) { button.disabled = false; });
                        schedule(500);
                    });
                } catch (_) {
                    node.dataset.busy = "false";
                    form.querySelectorAll("button").forEach(function (button) { button.disabled = false; });
                    Coker.sweet.toast("操作元件尚未載入，請確認前端資產已更新。", "error");
                }
            });
        });
        poll();
        window.addEventListener("pagehide", function () { stopped = true; clearTimeout(timer); requests.forEach(function (request) { request.abort(); }); });
    });
})(jQuery);
