/***************
 * 表格（畫布元件 .coker-table）寬度不夠時改變排法
 * - data-ct-width：需要的寬度，由後台表格編輯視窗算好；表格所在的寬度小於它就加上 .is-narrow
 * - 看的是表格所在的寬度，不是螢幕寬度，所以放在兩欄排版裡也會正確處理
 * - 樣式在 Shared/css/Table.css；沒有 data-ct-width 的表格不處理
 * - 前台由 coker.page.init.js 呼叫，畫布由 GrapesJS 的表格外掛呼叫，可以重複呼叫
 ***************/
//# sourceURL=Table.js
(function (w) {
    "use strict";

    var ROOT_SELECTOR = ".coker-table[data-ct-width]";
    var NARROW_CLASS = "is-narrow";
    var observer = null;

    function update(el) {
        var width = el.clientWidth;
        // 收合或分頁裡還沒顯示時寬度是 0，等顯示後再判斷
        if (!width) return;
        var needed = Number(el.getAttribute("data-ct-width")) || 0;
        el.classList.toggle(NARROW_CLASS, width < needed);
    }

    function TableInit(root) {
        var scopes = root && root.jquery ? root.toArray() : [root || document];

        if (!observer && w.ResizeObserver) {
            observer = new w.ResizeObserver(function (entries) {
                entries.forEach(function (entry) { update(entry.target); });
            });
        }

        scopes.forEach(function (scope) {
            if (!scope || typeof scope.querySelectorAll !== "function") return;
            var list = Array.prototype.slice.call(scope.querySelectorAll(ROOT_SELECTOR));
            if (scope.matches && scope.matches(ROOT_SELECTOR)) list.push(scope);
            list.forEach(function (el) {
                update(el);
                if (observer) observer.observe(el);
            });
        });
    }

    w.CokerTableInit = TableInit;
})(window);
