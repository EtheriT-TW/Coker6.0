/**
 * 系統公告：API 與「已讀」狀態。
 * 已讀只存在瀏覽器 localStorage（不進資料庫、不做統計），每個後台帳號一把 key。
 */
(function () {
    "use strict";

    const STORAGE_PREFIX = "coker.announcement.read.";
    const MAX_READ_IDS = 500;
    const READ_EVENT = "coker:announcement-read";
    // 登入成功時留下的記號；sessionStorage 只活在這個分頁，關掉就沒了
    const LOGIN_POPUP_KEY = "coker.announcement.loginPopup";

    function storageKey() {
        const meta = document.querySelector('meta[name="coker-user-id"]');
        const userId = meta ? meta.getAttribute("content") : "";
        return userId && userId !== "0" ? STORAGE_PREFIX + userId : null;
    }

    function loadReadIds() {
        const key = storageKey();
        if (!key) return [];
        try {
            const parsed = JSON.parse(localStorage.getItem(key) || "[]");
            return Array.isArray(parsed) ? parsed.filter(Number.isInteger) : [];
        } catch (error) {
            console.warn("讀取公告已讀紀錄失敗", error);
            return [];
        }
    }

    Coker.extend({
        Announcement: {
            ReadEventName: READ_EVENT,
            StorageKey: storageKey,

            GetSummaries: function () {
                return _c.request.get("/api/Announcement/GetSummaries");
            },

            GetReadIds: function () {
                return new Set(loadReadIds());
            },

            /** 新標記的放最前面，超過上限時丟掉最早標記的 */
            MarkRead: function (ids) {
                const key = storageKey();
                if (!key) return;
                const newIds = (ids || []).filter(Number.isInteger);
                const merged = [...new Set([...newIds, ...loadReadIds()])].slice(0, MAX_READ_IDS);
                try {
                    localStorage.setItem(key, JSON.stringify(merged));
                } catch (error) {
                    console.warn("寫入公告已讀紀錄失敗", error);
                }
                window.dispatchEvent(new CustomEvent(READ_EVENT));
            },

            /** 通知按鈕、登入 modal 點某一則時要去的詳細頁 */
            DetailUrl: function (id) {
                return "/Announcement/Detail/" + encodeURIComponent(id);
            },

            /** "2026-12-02T00:00:00" → "2026/12/02" */
            FormatDate: function (value) {
                const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(value || "");
                return match ? `${match[1]}/${match[2]}/${match[3]}` : "";
            },

            /** 登入成功時呼叫：登入後第一個頁面要跳公告 modal */
            FlagLoginPopup: function () {
                try {
                    sessionStorage.setItem(LOGIN_POPUP_KEY, "1");
                } catch (error) {
                    console.warn("寫入登入公告記號失敗", error);
                }
            },

            /** 取出並清掉登入記號，同一次登入只跳一次 */
            ConsumeLoginPopup: function () {
                try {
                    const flagged = sessionStorage.getItem(LOGIN_POPUP_KEY) === "1";
                    sessionStorage.removeItem(LOGIN_POPUP_KEY);
                    return flagged;
                } catch (error) {
                    console.warn("讀取登入公告記號失敗", error);
                    return false;
                }
            }
        }
    });
})();
