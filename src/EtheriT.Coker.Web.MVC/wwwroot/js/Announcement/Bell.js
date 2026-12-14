/**
 * 後台導覽列「系統公告」通知按鈕，以及登入後跳出的公告 modal。
 * 下拉與 modal 最多列 5 筆未讀；未讀數超過 9 顯示「9+」。
 */
(function () {
    "use strict";

    const MAX_ITEMS = 5;
    const BADGE_LIMIT = 9;
    const LOAD_ERROR_TEXT = "公告載入失敗，請重新整理再試。";

    const root = document.querySelector("[data-announcement-bell]");
    if (!root || !window.Coker || !Coker.Announcement) return;

    const announcement = Coker.Announcement;
    const toggle = root.querySelector("[data-announcement-toggle]");
    const badge = root.querySelector("[data-announcement-badge]");
    const list = root.querySelector("[data-announcement-list]");
    const empty = root.querySelector("[data-announcement-empty]");
    const readAll = root.querySelector("[data-announcement-read-all]");

    const loginModal = document.querySelector("[data-announcement-login-modal]");
    const loginSummary = loginModal ? loginModal.querySelector("[data-announcement-login-summary]") : null;
    const loginList = loginModal ? loginModal.querySelector("[data-announcement-login-list]") : null;
    const loginReadAll = loginModal ? loginModal.querySelector("[data-announcement-login-read-all]") : null;

    // 一進頁面就取出記號，就算公告載入失敗也不會留到下一頁才跳
    const shouldShowLoginModal = announcement.ConsumeLoginPopup();

    let summaries = [];

    function createItem(item, className) {
        const link = document.createElement("a");
        link.className = className;
        link.href = announcement.DetailUrl(item.id);
        link.dataset.announcementId = String(item.id);

        const title = document.createElement("span");
        title.className = "announcement-bell__title";
        title.textContent = item.title;

        const date = document.createElement("span");
        date.className = "announcement-bell__date";
        date.textContent = announcement.FormatDate(item.publishDate);

        link.append(title, date);
        return link;
    }

    function getUnread() {
        const readIds = announcement.GetReadIds();
        return summaries.filter(item => !readIds.has(item.id));
    }

    function render() {
        const unread = getUnread();
        const hasUnread = unread.length > 0;

        list.replaceChildren(...unread.slice(0, MAX_ITEMS)
            .map(item => createItem(item, "dropdown-item announcement-bell__item")));
        empty.classList.toggle("d-none", hasUnread);
        readAll.classList.toggle("d-none", !hasUnread);
        badge.classList.toggle("d-none", !hasUnread);
        badge.textContent = unread.length > BADGE_LIMIT ? `${BADGE_LIMIT}+` : String(unread.length);
        toggle.setAttribute("aria-label", hasUnread ? `系統公告，${unread.length} 則未讀` : "系統公告");
    }

    function showLoginModal() {
        const unread = getUnread();
        if (!loginModal || unread.length === 0 || !window.bootstrap) return;

        loginSummary.textContent = unread.length > MAX_ITEMS
            ? `您有 ${unread.length} 則未讀公告，以下列出最新 ${MAX_ITEMS} 則。`
            : `您有 ${unread.length} 則未讀公告。`;
        loginList.replaceChildren(...unread.slice(0, MAX_ITEMS)
            .map(item => createItem(item, "announcement-bell__item announcement-login__item")));
        // modal 寫在 Header 元件裡，外層 header 是 sticky-top（z-index 1020），
        // 留在裡面會被 body 上的遮罩（1050）蓋住而無法點擊，所以顯示前搬到 body 底下
        if (loginModal.parentElement !== document.body) document.body.appendChild(loginModal);
        bootstrap.Modal.getOrCreateInstance(loginModal).show();
    }

    function markClickedRead(event) {
        const link = event.target.closest("[data-announcement-id]");
        if (link) announcement.MarkRead([Number(link.dataset.announcementId)]);
    }

    // 點某一則：先記已讀，連結本身會帶到該則公告的詳細頁
    list.addEventListener("click", markClickedRead);

    readAll.addEventListener("click", function () {
        announcement.MarkRead(summaries.map(item => item.id));
    });

    if (loginModal) {
        loginList.addEventListener("click", markClickedRead);
        loginReadAll.addEventListener("click", function () {
            announcement.MarkRead(summaries.map(item => item.id));
            bootstrap.Modal.getOrCreateInstance(loginModal).hide();
        });
    }

    window.addEventListener(announcement.ReadEventName, render);

    // 其他分頁標為已讀時同步更新
    window.addEventListener("storage", function (event) {
        if (event.key === announcement.StorageKey()) render();
    });

    announcement.GetSummaries()
        .then(function (result) {
            summaries = Array.isArray(result) ? result : [];
            render();
            if (shouldShowLoginModal) showLoginModal();
        })
        .catch(function (error) {
            console.error("系統公告載入失敗", error);
            empty.textContent = LOAD_ERROR_TEXT;
            empty.classList.remove("d-none");
        });
})();
