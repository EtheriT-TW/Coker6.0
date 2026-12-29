/**
 * 後台「公告」列表頁與詳細頁共用：
 * 列表頁標出未讀；詳細頁一打開就算已讀。
 */
(function () {
    "use strict";

    /** 公告內容在 iframe 裡，高度要跟著內容走，才不會出現兩條捲軸 */
    function fitFrame(frame) {
        const content = frame.contentDocument;
        if (!content || !content.body) return;

        // 先縮成 0 再量：內容若用 100vh，直接量會一直沿用目前的高度。外層暫時撐住，頁面才不會跳動
        const holder = frame.parentElement;
        holder.style.minHeight = holder.offsetHeight + "px";
        frame.style.height = "0px";
        frame.style.height = content.documentElement.scrollHeight + "px";
        holder.style.minHeight = "";
    }

    function watchFrame(frame) {
        let width = 0;

        function start() {
            fitFrame(frame);
            // 展開 details 會改變內容高度
            frame.contentDocument.addEventListener("toggle", function () { fitFrame(frame); }, true);
        }

        frame.addEventListener("load", start);
        // 內容可能在這支程式執行前就已載入完成
        if (frame.contentDocument && frame.contentDocument.readyState === "complete"
            && frame.contentDocument.body && frame.contentDocument.body.childNodes.length > 0) start();

        // 只在寬度改變時重新量測；高度是這裡自己改的，不能再觸發一次
        new ResizeObserver(function () {
            if (frame.clientWidth === width) return;
            width = frame.clientWidth;
            fitFrame(frame);
        }).observe(frame);
    }

    const contentFrame = document.querySelector("[data-announcement-frame]");
    if (contentFrame) watchFrame(contentFrame);

    if (!window.Coker || !Coker.Announcement) return;

    const announcement = Coker.Announcement;

    const detail = document.querySelector("[data-announcement-detail]");
    if (detail) {
        announcement.MarkRead([Number(detail.dataset.announcementId)]);
        return;
    }

    const list = document.querySelector("[data-announcement-list-page]");
    if (!list) return;

    function refreshUnreadMarks() {
        const readIds = announcement.GetReadIds();
        list.querySelectorAll("[data-announcement-id]").forEach(function (row) {
            const isUnread = !readIds.has(Number(row.dataset.announcementId));
            row.classList.toggle("is-unread", isUnread);
            row.querySelector("[data-announcement-unread]").classList.toggle("d-none", !isUnread);
        });
    }

    window.addEventListener(announcement.ReadEventName, refreshUnreadMarks);
    window.addEventListener("storage", function (event) {
        if (event.key === announcement.StorageKey()) refreshUnreadMarks();
    });

    // 從詳細頁按「上一頁」回來時，瀏覽器可能直接拿快取的頁面，要重新標一次
    window.addEventListener("pageshow", function (event) {
        if (event.persisted) refreshUnreadMarks();
    });

    refreshUnreadMarks();
})();
