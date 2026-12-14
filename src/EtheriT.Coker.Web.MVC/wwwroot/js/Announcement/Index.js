/**
 * 後台「公告」列表頁與詳細頁共用：
 * 列表頁標出未讀；詳細頁一打開就算已讀。
 */
(function () {
    "use strict";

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
