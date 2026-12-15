/***************
 * 左右分割入口（畫布元件 .split_doors）前台拖曳
 * - 由 coker.page.init.js 看到 .split_doors 時呼叫 SplitDoorsInit($root)
 * - 比例只切換 .split-ratio-{34～66} class（每 2% 一段），不寫 inline style
 * - 畫布（GrapesJS，元素帶 data-gjs-type）裡不啟用：只顯示初始比例，也不會把把手存進內容
 * - 手機（≤760px）由 CSS 改成上下堆疊並隱藏把手
 ***************/
//# sourceURL=SplitDoors.js
(function (w) {
    "use strict";

    var ROOT_SELECTOR = ".split_doors";
    var RATIO_CLASS_PREFIX = "split-ratio-";
    var RATIO_PATTERN = /^split-ratio-(\d+)$/;
    var RATIO_MIN = 34;
    var RATIO_STEP = 2;
    var RATIO_DEFAULT = 50;
    var MIN_PANEL_PX = 310;
    var MOBILE_QUERY = "(max-width: 760px)";
    var READY_ATTR = "data-split-doors-ready";
    var READY_CLASS = "is-ready";
    var DRAGGING_CLASS = "is-dragging";

    function readRatio(el) {
        for (var i = 0; i < el.classList.length; i++) {
            var match = RATIO_PATTERN.exec(el.classList[i]);
            if (match) return Number(match[1]);
        }
        return RATIO_DEFAULT;
    }

    // 每邊至少 34%，且至少 310px；換算後往上取到 2 的倍數
    function getBounds(el) {
        var width = el.clientWidth || 1;
        var min = Math.max(RATIO_MIN, Math.ceil(MIN_PANEL_PX / width * 100));
        min = Math.min(RATIO_DEFAULT, Math.ceil(min / RATIO_STEP) * RATIO_STEP);
        return { min: min, max: 100 - min };
    }

    function getTitle(el, side, fallback) {
        var title = el.querySelector(".split_door--" + side + " .split_door_title");
        var text = title ? title.textContent.trim() : "";
        return text || fallback;
    }

    function applyRatio(el, divider, value) {
        var bounds = getBounds(el);
        var snapped = Math.round(value / RATIO_STEP) * RATIO_STEP;
        var ratio = Math.max(bounds.min, Math.min(bounds.max, snapped));
        var current = readRatio(el);

        el.classList.remove(RATIO_CLASS_PREFIX + current);
        el.classList.add(RATIO_CLASS_PREFIX + ratio);

        divider.setAttribute("aria-valuemin", bounds.min);
        divider.setAttribute("aria-valuemax", bounds.max);
        divider.setAttribute("aria-valuenow", ratio);
        divider.setAttribute(
            "aria-valuetext",
            getTitle(el, "left", "左側") + " " + ratio + "%，" +
            getTitle(el, "right", "右側") + " " + (100 - ratio) + "%"
        );
        return ratio;
    }

    function createDivider(el) {
        var divider = document.createElement("div");
        var icon = document.createElement("span");

        divider.className = "split_divider";
        divider.setAttribute("role", "separator");
        divider.setAttribute("tabindex", "0");
        divider.setAttribute("aria-orientation", "vertical");
        divider.setAttribute("aria-label", "拖曳調整左右寬度");
        icon.setAttribute("aria-hidden", "true");
        icon.textContent = "↔";
        divider.appendChild(icon);
        el.appendChild(divider);
        return divider;
    }

    function initOne(el) {
        if (el.getAttribute(READY_ATTR) === "1") return;
        if (el.closest("[data-gjs-type]")) return;
        el.setAttribute(READY_ATTR, "1");

        var mobile = w.matchMedia(MOBILE_QUERY);
        var divider = createDivider(el);
        var ratio = applyRatio(el, divider, readRatio(el));
        var drag = null;

        function finishDrag(event) {
            if (!drag || drag.id !== event.pointerId) return;
            drag = null;
            el.classList.remove(DRAGGING_CLASS);
        }

        divider.addEventListener("pointerdown", function (event) {
            if (!event.isPrimary || event.button !== 0 || drag) return;
            drag = { id: event.pointerId, x: event.clientX, ratio: ratio };
            divider.setPointerCapture(event.pointerId);
            el.classList.add(DRAGGING_CLASS);
        });

        divider.addEventListener("pointermove", function (event) {
            if (!drag || drag.id !== event.pointerId) return;
            var delta = (event.clientX - drag.x) / (el.clientWidth || 1) * 100;
            ratio = applyRatio(el, divider, drag.ratio + delta);
        });

        divider.addEventListener("pointerup", finishDrag);
        divider.addEventListener("pointercancel", finishDrag);
        divider.addEventListener("lostpointercapture", finishDrag);

        divider.addEventListener("keydown", function (event) {
            var positions = {
                ArrowLeft: ratio - RATIO_STEP,
                ArrowRight: ratio + RATIO_STEP,
                Home: 0,
                End: 100
            };
            if (!Object.prototype.hasOwnProperty.call(positions, event.key)) return;
            event.preventDefault();
            ratio = applyRatio(el, divider, positions[event.key]);
        });

        w.addEventListener("resize", function () {
            if (!mobile.matches) ratio = applyRatio(el, divider, ratio);
        });

        el.classList.add(READY_CLASS);
    }

    function SplitDoorsInit(root) {
        var scopes = root && root.jquery ? root.toArray() : [root || document];

        scopes.forEach(function (scope) {
            if (!scope || typeof scope.querySelectorAll !== "function") return;
            if (scope.matches && scope.matches(ROOT_SELECTOR)) initOne(scope);
            Array.prototype.forEach.call(scope.querySelectorAll(ROOT_SELECTOR), initOne);
        });
    }

    w.SplitDoorsInit = SplitDoorsInit;
})(window);
