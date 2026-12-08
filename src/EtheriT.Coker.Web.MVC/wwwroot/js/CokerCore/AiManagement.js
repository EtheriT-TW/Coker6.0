Coker.extend({
    AiManagement: {
        formHeaders: function () {
            var headers = $.extend({}, _c.Data.Header);
            // Form posts carry AntiforgeryField. Do not override it with a token captured when the shared bundle loaded.
            Object.keys(headers).forEach(function (name) {
                if (name.toLowerCase() === "x-xsrf-token") delete headers[name];
            });
            return headers;
        },
        errorMessage: function (xhr, status) {
            var body = xhr.responseJSON;
            if (body && typeof body.message === "string") return body.message;
            if (body && typeof body.error === "string") return body.error;
            if (status === "parsererror") return "服務回傳的不是預期結果，請確認登入狀態及後端已重新編譯並啟動；請先確認儲存結果再重送。";
            if (status === "timeout") return "等待儲存結果逾時，內容已保留；請先確認結果，避免重複送出。";
            if (xhr.status === 400) return "請求驗證未通過（400），請保留內容並重新整理後再試。";
            if (xhr.status === 401) return "登入已失效（401），請重新登入。";
            if (xhr.status === 403) return "目前沒有操作權限（403），請確認帳號權限。";
            if (xhr.status === 409) return "紀錄或站台已變更（409），請保留內容並重新整理。";
            if (xhr.status === 404) return "找不到儲存服務（404），請確認後端版本與站台部署設定。";
            if (xhr.status >= 500) return "伺服器處理失敗（" + xhr.status + "），內容已保留；請確認伺服器紀錄及儲存結果。";
            return "未能確認處理結果，內容已保留。請確認連線及登入狀態後查看結果。";
        },
        postKnowledgeForm: function (action, data, timeout) {
            var deferred = $.Deferred(), request = null, aborted = false;
            var params = new URLSearchParams(data), site = params.get("websiteId");
            function reject(xhr, status, error) { deferred.reject(xhr, status, error); }
            request = $.ajax({
                url: "/AiManagement/KnowledgeFormToken", type: "GET",
                headers: Coker.AiManagement.formHeaders(), data: { websiteId: site },
                dataType: "json", cache: false, timeout: 15000
            }).done(function (result) {
                if (aborted) return;
                if (!result || String(result.websiteId) !== site || typeof result.token !== "string" || !result.token ||
                    typeof result.field !== "string" || !result.field || typeof result.header !== "string" || !result.header) {
                    reject({ status: 400, responseJSON: { message: "無法取得有效的安全驗證，內容已保留。請確認登入與後端版本。" } }, "error"); return;
                }
                // Replace the stale form token in this request only; do not change other forms or shared headers.
                params.set(result.field, result.token);
                var headers = Coker.AiManagement.formHeaders(); headers[result.header] = result.token;
                request = $.ajax({
                    url: "/AiManagement/" + action, type: "POST", headers: headers,
                    contentType: "application/x-www-form-urlencoded; charset=UTF-8",
                    data: params.toString(), dataType: "json", timeout: timeout
                }).done(function (value) { deferred.resolve(value); }).fail(reject);
            }).fail(reject);
            return deferred.promise({ abort: function () {
                aborted = true; if (request) request.abort();
            } });
        },
        KnowledgeGapStatus: function (data) {
            return $.ajax({ url: "/AiManagement/KnowledgeGapStatus", type: "GET", headers: Coker.AiManagement.formHeaders(),
                data: data, dataType: "json", cache: false, timeout: 15000 });
        },
        UpdateKnowledgeGap: function (data) {
            return Coker.AiManagement.postKnowledgeForm("UpdateKnowledgeGap", data, 30000);
        },
        SuggestKnowledgeGap: function (data) {
            return Coker.AiManagement.postKnowledgeForm("SuggestKnowledgeGap", data, 130000);
        }
    }
});
