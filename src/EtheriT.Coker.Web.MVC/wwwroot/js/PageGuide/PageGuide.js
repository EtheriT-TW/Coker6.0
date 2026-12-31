// 每頁的「?」教學：清單加上遮罩，只亮出要操作的地方，由使用者直接操作原本的畫面。
// 各頁教學放在 js/PageGuide/Pages/{Controller}-{Action}.js，用 CokerPageGuide.register 登記。
// 畫布編輯器的教學放在 js/PageGuide/CanvasGuide.js，由編輯器工具列的「?」開啟。
//
// 功能異動（按鈕、欄位、選擇器、流程、文字）時，對應的教學要一起更新。
//
// 教學：{ id, icon, title, description, keywords, testing, desktopOnly, steps, run }
//   icon         Material Symbols 圖示名稱。
//   description  清單上的一句說明。
//   keywords     搜尋用的其他說法，不顯示在畫面上。
//   testing      測試中，只有系統人員看得到；測試完成後移除。
//   desktopOnly  手機不能操作，清單上顯示「請用電腦操作」。
//   run          不走步驟，點卡片時改執行這個函式。
// 步驟：{ target, text, until, skip, click, focus, look, also, before, ready, next, missing }
//   target   選擇器或函式，取第一個看得見的元素。
//   dim      目標裡也要變暗、不能點的地方（選擇器）；true 表示整個目標都變暗，只框出 keep。
//   keep     dim 範圍裡仍要亮著、可以點的項目（選擇器）。
//   show     dim 範圍裡只供辨識的內容（選擇器）：看得清楚，但不能點。
//   side     說明框的位置。有 keep 時貼在項目的 "left"（預設）或 "top"；
//            沒有 keep 時，"top" 優先放在目標上方或右側，"center" 放在畫面下方中間。
//   until    成立時自動到下一步；一進來就成立則略過這一步。
//   skip     成立時略過。
//   click    點了目標就到下一步。
//   focus    電腦上自動把游標放進目標。
//   look     只介紹位置：看得清楚，但不能點。
//   also     同時亮著、可以操作的另一塊（選擇器或函式）。
//   before   進到這一步時先執行，例如打開對應的面板。
//   ready    目標出現時執行一次，會收到目標元素。
//   next     「下一步」按鈕改用的文字。
//   missing  找不到目標時的提示。
(function (window, document) {
    "use strict";

    var root = document.getElementById("PageGuide");
    var openButton = document.querySelector("[data-page-guide-open]");
    if (!root) return;

    var PHONE_QUERY = "(max-width: 768px)";
    var GAP = 12;
    var MISSING_DELAY = 1500;
    var showTesting = root.getAttribute("data-show-testing") === "true";
    var pageSet = { guides: [], hint: "輸入想做的事，例如：價格" };
    var currentSet = pageSet;
    var tour = null;
    // 清單或其他視窗：{ opener, onClose }
    var panel = null;

    function make(tag, className, text) {
        var element = document.createElement(tag);
        if (className) element.className = className;
        if (text) element.textContent = text;
        if (tag === "button") element.type = "button";
        return element;
    }

    function isPhone() { return window.matchMedia(PHONE_QUERY).matches; }

    function isVisible(element) {
        if (!element || !element.getClientRects().length) return false;
        var rect = element.getBoundingClientRect();
        return rect.width > 0 && rect.height > 0 && window.getComputedStyle(element).visibility !== "hidden";
    }

    function findVisible(selector) {
        return Array.prototype.filter.call(document.querySelectorAll(selector), isVisible)[0] || null;
    }

    function resolveTarget(target) {
        var found = typeof target === "function" ? target() : target;
        if (typeof found === "string") return findVisible(found);
        return isVisible(found) ? found : null;
    }

    function holds(condition) { return typeof condition === "function" && !!condition(); }

    /* ---------- 視窗 ---------- */

    var backdrop = make("div", "page-guide-list-backdrop");

    // 有標題的視窗；closable 為 false 時不放關閉按鈕，由內容裡的按鈕決定。
    function makeWindow(className, title, closable) {
        var element = make("div", "page-guide-list" + (className ? " " + className : ""));
        element.setAttribute("role", "dialog");
        element.setAttribute("aria-modal", "true");
        element.setAttribute("aria-label", title);
        var head = make("div", "page-guide-list-head");
        head.append(make("h2", "", title));
        if (closable !== false) {
            var close = make("button", "btn-close");
            close.setAttribute("aria-label", "關閉");
            close.addEventListener("click", closeWindow);
            head.append(close);
        }
        element.append(head);
        return element;
    }

    // onDismiss：使用者按關閉、Esc 或旁邊空白處時執行；程式自己關閉時不執行。
    function openWindow(element, options) {
        if (tour) stop();
        panel = options || {};
        root.classList.remove("is-paused", "no-target");
        root.replaceChildren(backdrop, element);
        root.hidden = false;
        var first = panel.focus || element.querySelector("button, input, textarea");
        if (first) first.focus();
    }

    function hideWindow() {
        if (!panel) return;
        var opener = panel.opener;
        panel = null;
        root.hidden = true;
        root.replaceChildren();
        if (opener && opener.isConnected) opener.focus({ preventScroll: true });
    }

    function closeWindow() {
        var dismiss = panel && panel.onDismiss;
        hideWindow();
        if (dismiss) dismiss();
    }

    backdrop.addEventListener("click", closeWindow);

    /* ---------- 教學清單 ---------- */

    var list = makeWindow("", "想學哪一個？");
    var searchBox = make("div", "page-guide-search");
    var searchIcon = make("span", "material-symbols-outlined", "search");
    searchIcon.setAttribute("aria-hidden", "true");
    var searchInput = make("input", "form-control");
    searchInput.type = "search";
    searchInput.autocomplete = "off";
    searchInput.setAttribute("aria-label", "搜尋教學");
    searchBox.append(searchIcon, searchInput);
    var listItems = make("div", "page-guide-list-items");
    var listEmpty = make("p", "page-guide-list-empty", "找不到，換個說法試試。");
    listEmpty.setAttribute("role", "status");
    list.append(searchBox, listItems, listEmpty);

    // 空白隔開的每個詞都要符合，標題、說明與其他說法都會找。
    function matches(guide, terms) {
        var text = [guide.title, guide.description, guide.keywords].join(" ").toLowerCase();
        return terms.every(function (term) { return text.indexOf(term) >= 0; });
    }

    function createCard(guide) {
        var card = make("button", "page-guide-card");
        var icon = make("span", "page-guide-card-icon material-symbols-outlined", guide.icon || "help");
        icon.setAttribute("aria-hidden", "true");
        var body = make("span", "page-guide-card-body");
        body.append(make("strong", "", guide.title));
        if (guide.desktopOnly && isPhone()) {
            card.disabled = true;
            body.append(make("small", "", "請用電腦操作"));
        } else {
            if (guide.description) body.append(make("small", "", guide.description));
            if (guide.testing) body.append(make("small", "page-guide-testing", "測試中"));
        }
        card.append(icon, body);
        card.addEventListener("click", function () {
            var set = currentSet;
            hideWindow();
            if (guide.run) guide.run(); else start(guide, set.onEnd);
        });
        return card;
    }

    function renderList() {
        var terms = searchInput.value.toLowerCase().split(/\s+/).filter(Boolean);
        var found = currentSet.guides.filter(function (guide) { return matches(guide, terms); });
        listItems.replaceChildren.apply(listItems, found.map(createCard));
        listItems.scrollTop = 0;
        listEmpty.hidden = found.length > 0;
    }

    // set：{ guides, hint, onEnd }；hint 是搜尋框的提示，onEnd 會收到教學與是否做完。
    function openList(set, opener) {
        currentSet = set;
        searchInput.value = "";
        searchInput.placeholder = set.hint;
        renderList();
        // 手機不自動點進搜尋，避免一打開就跳出鍵盤。
        openWindow(list, { opener: opener, focus: isPhone() ? null : searchInput });
    }

    searchInput.addEventListener("input", renderList);
    if (openButton) openButton.addEventListener("click", function (event) {
        event.preventDefault();
        openList(pageSet, openButton);
    });

    /* ---------- 遮罩與說明 ---------- */

    // 整片遮罩用 clip-path 挖洞，挖掉的地方看得到也點得到。
    var shade = make("div", "page-guide-shade");
    // 透明的擋板，蓋住只供辨識、不能點的內容。
    var guard = make("div", "page-guide-guard");
    // 通常只有一個黃框；dim 為 true 時，每個 keep 項目各一個。
    var rings = make("div", "page-guide-rings");
    var tip = make("div", "page-guide-tip");
    tip.setAttribute("role", "dialog");
    tip.setAttribute("aria-label", "操作教學");
    var tipCount = make("span", "page-guide-count");
    var tipClose = make("button", "btn-close");
    tipClose.setAttribute("aria-label", "離開教學");
    var tipText = make("p", "page-guide-text");
    tipText.setAttribute("aria-live", "polite");
    var backButton = make("button", "btn btn-outline-secondary btn-sm", "上一步");
    var nextButton = make("button", "btn btn-primary btn-sm", "下一步");
    var tipHead = make("div", "page-guide-tip-head");
    var tipFoot = make("div", "page-guide-tip-foot");
    tipHead.append(tipCount, tipClose);
    tipFoot.append(backButton, nextButton);
    var arrow = make("div", "page-guide-arrow");
    tip.append(arrow, tipHead, tipText, tipFoot);

    // 只算這次會走到的步驟，略過的不列入步數。
    function isNeeded(step) { return !holds(step.skip) && !holds(step.until); }

    function nextIndex(from) {
        for (var i = from; i < tour.guide.steps.length; i++) if (isNeeded(tour.guide.steps[i])) return i;
        return -1;
    }

    function previousPosition() {
        for (var i = tour.history.length - 1; i >= 0; i--) {
            if (isNeeded(tour.guide.steps[tour.history[i]])) return i;
        }
        return -1;
    }

    // onEnd(guide, finished)：finished 為 false 表示中途離開。
    function start(guide, onEnd) {
        hideWindow();
        if (tour) stop();
        tour = { onEnd: onEnd, guide: guide, history: [], index: -1, target: null, missingSince: 0, frame: 0, layout: "" };
        root.replaceChildren(shade, guard, rings, tip);
        root.hidden = false;
        enter(nextIndex(0));
        if (tour) loop();
    }

    function stop(finished) {
        if (!tour) return;
        var ended = tour;
        window.cancelAnimationFrame(ended.frame);
        tour = null;
        root.hidden = true;
        root.replaceChildren();
        if (ended.onEnd) ended.onEnd(ended.guide, finished === true);
    }

    function enter(index) {
        if (index < 0) { stop(true); return; }
        tour.index = index;
        tour.target = null;
        tour.layout = "";
        tour.missingSince = Date.now();
        tip.classList.remove("is-missing");
        var step = tour.guide.steps[index];
        if (step.before) step.before();
        var remaining = tour.guide.steps.slice(index + 1).filter(isStepLikely).length;
        var current = tour.history.length + 1;
        // 只有一步的提醒不顯示步數。
        tipCount.textContent = current + remaining > 1 ? current + " / " + (current + remaining) : "";
        tipText.textContent = step.text;
        // 換步驟時閃一下，讓人注意到說明框。
        tip.classList.remove("is-new");
        void tip.offsetWidth;
        tip.classList.add("is-new");
        backButton.hidden = previousPosition() < 0;
        // 要靠操作才能往下的步驟不放「下一步」，避免沒做就跳過。
        nextButton.hidden = !!step.until || !!step.click;
        nextButton.textContent = step.next || (remaining ? "下一步" : "完成");
    }

    // 後面步驟的 until 要到當時才準，只有 skip 可以先判斷。
    function isStepLikely(step) { return !holds(step.skip); }

    function forward() {
        tour.history.push(tour.index);
        enter(nextIndex(tour.index + 1));
    }

    function back() {
        var position = previousPosition();
        if (position < 0) return;
        var index = tour.history[position];
        tour.history.length = position;
        enter(index);
    }

    function viewport() {
        // 手機鍵盤打開時，只使用鍵盤以外看得到的範圍。
        var visual = window.visualViewport;
        var top = visual ? visual.offsetTop : 0;
        return {
            top: top,
            width: document.documentElement.clientWidth,
            bottom: top + (visual ? visual.height : window.innerHeight)
        };
    }

    function setBox(element, left, top, width, height) {
        element.style.left = left + "px";
        element.style.top = top + "px";
        element.style.width = Math.max(0, width) + "px";
        element.style.height = Math.max(0, height) + "px";
    }

    // 取整數，避免相鄰的範圍之間露出細線。
    function clipBox(rect, pad, bounds) {
        return {
            left: Math.round(clamp(rect.left - pad, bounds.left, bounds.right)),
            top: Math.round(clamp(rect.top - pad, bounds.top, bounds.bottom)),
            right: Math.round(clamp(rect.right + pad, bounds.left, bounds.right)),
            bottom: Math.round(clamp(rect.bottom + pad, bounds.top, bounds.bottom))
        };
    }

    function innerBoxes(target, selector, pad, bounds) {
        if (!selector) return [];
        return Array.prototype.filter.call(target.querySelectorAll(selector), isVisible).map(function (element) {
            return clipBox(element.getBoundingClientRect(), pad, bounds);
        }).filter(function (box) { return box.right > box.left && box.bottom > box.top; });
    }

    // 同一欄上下相鄰的格子合成一塊；重疊的範圍會在 evenodd 下反而變亮。
    function mergeColumn(boxes) {
        return boxes.sort(function (a, b) { return a.left - b.left || a.top - b.top; }).reduce(function (merged, box) {
            var last = merged[merged.length - 1];
            if (last && Math.abs(last.left - box.left) <= 2 && Math.abs(last.right - box.right) <= 2 && box.top <= last.bottom + 2) {
                last.bottom = Math.max(last.bottom, box.bottom);
            } else {
                merged.push(box);
            }
            return merged;
        }, []);
    }

    // 只供辨識的內容讓出按鈕佔用的範圍，兩者重疊在 evenodd 下會變暗。
    function trimBoxes(boxes, buttons) {
        boxes.forEach(function (box) {
            buttons.forEach(function (button) {
                var x = Math.min(box.right, button.right) - Math.max(box.left, button.left);
                var y = Math.min(box.bottom, button.bottom) - Math.max(box.top, button.top);
                if (x <= 0 || y <= 0) return;
                if (x < y) {
                    if (box.left < button.left) box.right = button.left; else box.left = button.right;
                } else if (box.top < button.top) box.bottom = button.top; else box.top = button.bottom;
            });
        });
        return boxes.filter(function (box) { return box.right > box.left && box.bottom > box.top; });
    }

    function contains(outer, box) {
        return outer.left <= box.left && outer.top <= box.top && outer.right >= box.right && outer.bottom >= box.bottom;
    }

    function drawRings(boxes) {
        while (rings.children.length < boxes.length) rings.append(make("div", "page-guide-ring"));
        while (rings.children.length > boxes.length) rings.lastChild.remove();
        boxes.forEach(function (box, index) {
            setBox(rings.children[index], box.left, box.top, box.right - box.left, box.bottom - box.top);
        });
    }

    function boxPath(box) {
        return "M" + box.left + " " + box.top + "H" + box.right + "V" + box.bottom + "H" + box.left + "Z";
    }

    // side 是箭頭所在的邊，point 是箭頭要對準的螢幕位置；沒有給就不顯示箭頭。
    function setTip(left, top, side, point) {
        left = Math.round(left);
        top = Math.round(top);
        tip.style.left = left + "px";
        tip.style.top = top + "px";
        arrow.hidden = !side;
        if (!side) return;
        var horizontal = side === "top" || side === "bottom";
        var length = horizontal ? tip.offsetWidth : tip.offsetHeight;
        var offset = clamp(point - (horizontal ? left : top), 20, length - 20);
        arrow.className = "page-guide-arrow is-" + side;
        arrow.style.left = horizontal ? offset + "px" : "";
        arrow.style.top = horizontal ? "" : offset + "px";
    }

    function clamp(value, min, max) { return Math.max(min, Math.min(value, Math.max(min, max))); }

    function placeTip(box, view, buttons, side) {
        var width = tip.offsetWidth;
        var height = tip.offsetHeight;
        var left = clamp(box.left, GAP, view.width - width - GAP);
        var top = clamp(box.top, view.top + GAP, view.bottom - height - GAP);
        var centerY = (Math.max(box.top, view.top) + Math.min(box.bottom, view.bottom)) / 2;
        // 有指定要按的項目時對準第一個；沒有的話，很寬的欄位指在左側，不必跑到正中間。
        var centerX = (box.left + box.right) / 2;
        if (buttons.length) {
            centerX = (buttons[0].left + buttons[0].right) / 2;
            left = clamp(centerX - width / 2, GAP, view.width - width - GAP);
        } else if (centerX > left + width) {
            centerX = left + 32;
        }
        // 貼在看得到的第一個項目旁邊。手機太窄會蓋住名稱，所以放在目標外面。
        for (var i = 0; i < buttons.length && !isPhone(); i++) {
            var item = buttons[i];
            var middle = (item.top + item.bottom) / 2;
            var center = (item.left + item.right) / 2;
            if (side === "top") {
                if (item.top - GAP - height < view.top + GAP) continue;
                return setTip(clamp(center - width / 2, GAP, view.width - width - GAP), item.top - GAP - height, "bottom", center);
            }
            if (item.left - GAP - width >= box.left && middle - height / 2 >= box.top && middle + height / 2 <= box.bottom) {
                return setTip(item.left - GAP - width, middle - height / 2, "right", middle);
            }
        }
        if (!buttons.length && side === "top") {
            if (box.top - GAP - height >= view.top + GAP) return setTip(left, box.top - GAP - height, "bottom", centerX);
            if (box.right + GAP + width <= view.width - GAP) return setTip(box.right + GAP, top, "left", centerY);
        }
        if (side === "center") {
            return setTip(clamp((box.left + box.right - width) / 2, GAP, view.width - width - GAP), view.bottom - height - GAP * 3);
        }
        if (box.bottom + GAP + height <= view.bottom - GAP) return setTip(left, box.bottom + GAP, "top", centerX);
        if (box.top - GAP - height >= view.top + GAP) return setTip(left, box.top - GAP - height, "bottom", centerX);
        if (box.right + GAP + width <= view.width - GAP) return setTip(box.right + GAP, top, "left", centerY);
        if (box.left - GAP - width >= GAP) return setTip(box.left - GAP - width, top, "right", centerY);
        // 四邊都放不下（例如整個列表）時放左下角，列表右側的編輯按鈕才不會被蓋住。
        setTip(GAP, view.bottom - height - GAP);
    }

    // 固定在上方的頁首會蓋住捲動的內容；對話框與側邊面板在頁首之上，不受影響。
    function headerHeight(target) {
        var header = document.querySelector(".header.sticky-top");
        return header && !target.closest(".header, .modal, .offcanvas") ? header.offsetHeight : 0;
    }

    function scrollToTarget(target, view) {
        var tall = target.getBoundingClientRect().height > (view.bottom - view.top) * 0.6;
        // 太高的目標對齊上緣，並留出固定在上方的頁首，搜尋列才不會被蓋住。
        var margin = target.style.scrollMarginTop;
        target.style.scrollMarginTop = (headerHeight(target) + GAP) + "px";
        target.scrollIntoView({ block: tall ? "start" : "center", inline: "nearest" });
        target.style.scrollMarginTop = margin;
    }

    function update() {
        var step = tour.guide.steps[tour.index];
        if (holds(step.until)) { forward(); return; }

        // 系統的確認或錯誤訊息出現時讓開，關閉後再接著教學。
        var dialogOpen = !!document.querySelector("body:not(.swal2-toast-shown) .swal2-container");
        root.classList.toggle("is-paused", dialogOpen);
        if (dialogOpen) return;

        var target = resolveTarget(step.target);
        var view = viewport();
        if (!target) {
            if (tour.target) { tour.target = null; tour.missingSince = Date.now(); }
            tour.layout = "";
            root.classList.add("no-target");
            // 畫面載入中先等一下，真的沒有才提示。
            if (Date.now() - tour.missingSince > MISSING_DELAY && !tip.classList.contains("is-missing")) {
                tip.classList.add("is-missing");
                tipText.textContent = step.missing || "這裡目前沒有可以操作的項目。";
            }
            setTip(view.width - tip.offsetWidth - GAP, view.bottom - tip.offsetHeight - GAP);
            return;
        }

        root.classList.remove("no-target");
        if (tip.classList.contains("is-missing")) {
            tip.classList.remove("is-missing");
            tipText.textContent = step.text;
        }
        if (target !== tour.target) {
            tour.target = target;
            scrollToTarget(target, view);
            if (step.focus && !isPhone()) target.focus({ preventScroll: true });
            if (step.ready) step.ready(target);
        }

        var rect = target.getBoundingClientRect();
        var full = { left: 0, top: 0, right: view.width, bottom: Math.max(window.innerHeight, Math.round(view.bottom)) };
        var box = clipBox(rect, 6, { left: 0, top: headerHeight(target), right: view.width, bottom: view.bottom });
        var buttons = step.dim ? innerBoxes(target, step.keep, 4, box) : [];
        var shown = step.dim ? trimBoxes(innerBoxes(target, step.show, 0, box), buttons) : [];
        // 目標本身就是那一格（例如只有一個規格）時找不到 keep，照一般方式亮出目標。
        var onlyButtons = step.dim === true && buttons.length > 0;
        // 由外到內：整片遮罩、目標（亮）、目標裡要變暗的部分、其中仍要亮的項目。
        var inner = onlyButtons ? [] : [box].concat(step.dim && step.dim !== true ? mergeColumn(innerBoxes(target, step.dim, 0, box)) : []);
        var also = step.also ? resolveTarget(step.also) : null;
        var extra = also ? [clipBox(also.getBoundingClientRect(), 0, { left: 0, top: 0, right: view.width, bottom: view.bottom })] : [];
        // 目標就在另一塊裡面時，亮那一整塊就好，黃框仍指著目標。
        if (extra.length && contains(extra[0], box)) inner = []; else extra = trimBoxes(extra, [box]);
        var path = [full].concat(inner, buttons, shown, extra).map(boxPath).join("");
        var guardPath = (step.look ? [box] : shown).map(boxPath).join("");
        var layout = [path, view.top, tip.offsetHeight].join();
        if (layout === tour.layout) return;
        // 鍵盤打開或視窗縮小後，目標被擋住就再捲回來。
        var viewKey = view.width + "," + view.bottom;
        if (tour.viewKey && tour.viewKey !== viewKey && (rect.bottom > view.bottom || rect.top < view.top)) scrollToTarget(target, view);
        tour.viewKey = viewKey;
        tour.layout = layout;

        shade.style.clipPath = 'path(evenodd, "' + path + '")';
        guard.style.clipPath = 'path("' + (guardPath || "M0 0Z") + '")';
        drawRings(onlyButtons ? buttons : [box]);
        placeTip(box, view, buttons, step.side);
    }

    function loop() {
        if (!tour) return;
        var running = tour;
        update();
        // 結束時可能已接著開始另一個教學，它有自己的迴圈。
        if (tour === running) tour.frame = window.requestAnimationFrame(loop);
    }

    tipClose.addEventListener("click", function () { stop(); });
    backButton.addEventListener("click", back);
    nextButton.addEventListener("click", function () { forward(); });

    [shade, guard].forEach(function (cover) {
        cover.addEventListener("click", function () {
            rings.classList.remove("is-pulsing");
            void rings.offsetWidth;
            rings.classList.add("is-pulsing");
        });
    });

    document.addEventListener("click", function (event) {
        if (!tour || !tour.target || !tour.guide.steps[tour.index].click) return;
        if (tour.target.contains(event.target)) forward();
    }, true);

    // 對話框會把焦點拉回自己身上，教學的按鈕要能用鍵盤操作，所以不讓它收到。
    root.addEventListener("focusin", function (event) { event.stopPropagation(); });

    window.addEventListener("keydown", function (event) {
        if (event.key !== "Escape" || (!tour && !panel) || root.classList.contains("is-paused")) return;
        event.preventDefault();
        event.stopPropagation();
        if (panel) closeWindow(); else stop();
    }, true);

    // 測試中的教學只留給系統人員。
    function available(all) { return all.filter(function (guide) { return showTesting || !guide.testing; }); }

    window.CokerPageGuide = {
        isVisible: isVisible,
        isPhone: isPhone,
        isBusy: function () { return !!tour || !!panel; },
        find: findVisible,
        make: make,
        available: available,
        openList: openList,
        makeWindow: makeWindow,
        openWindow: openWindow,
        hideWindow: hideWindow,
        start: start,
        register: function (pageGuides) {
            pageSet.guides = pageSet.guides.concat(available(pageGuides));
            var item = openButton && openButton.closest("[data-page-guide-item]");
            if (item) item.classList.toggle("d-none", !pageSet.guides.length);
        }
    };
})(window, document);
