var FileApi = (function () {
    const NOT_FOUND_IMG_STORAGE_KEY = "notFoundImgReported";
    const reportedNotFoundImgs = new Set();
    let imageReportValidation = null;

    function getNotFoundImgKey(data){
        return `${data.FK_WebsiteID}|${data.Url}`;
    }

    function readReportedNotFoundImgs(){
        try{
            const records = JSON.parse(localStorage.getItem(NOT_FOUND_IMG_STORAGE_KEY));
            return Array.isArray(records) ? records : [];
        }catch(e){
            return [];
        }
    }

    function hasReportedNotFound(key){
        return reportedNotFoundImgs.has(key) || readReportedNotFoundImgs().includes(key);
    }

    function saveReportedNotFound(key){
        try{
            const records = readReportedNotFoundImgs();
            if(records.includes(key))
                return;

            localStorage.setItem(NOT_FOUND_IMG_STORAGE_KEY, JSON.stringify([...records, key]));
        }catch{
            //localStorage無法使用時，僅靠記憶體去重
        }
    }

    function isKnownBot(){
        const device = window.Coker && window.Coker.util && window.Coker.util.device;
        return !!(device && typeof device.isKnownBot === "function" && device.isKnownBot());
    }

    function validateImageReporting(){
        if (imageReportValidation) return imageReportValidation;
        const deferred = $.Deferred();
        // Share both the pending check and its result for the lifetime of this page.
        imageReportValidation = deferred.promise();
        const probe = new Image();
        const timer = setTimeout(function () { finish(false); }, 5000);
        function finish(allowed) {
            if (deferred.state() !== "pending") return;
            clearTimeout(timer);
            probe.onload = probe.onerror = null;
            deferred.resolve(allowed);
        }
        probe.onload = function () {
            finish(probe.naturalWidth === 1 && probe.naturalHeight === 1);
        };
        probe.onerror = function () { finish(false); };
        // Avoid treating a previous page's cached image as a connectivity check.
        probe.src = "/images/image-check.gif?probe=" + Date.now() + "-" + Math.random().toString(36).slice(2);
        return imageReportValidation;
    }

    return {
        validateImageReporting: validateImageReporting,
        insertNotFondFile: function(data){
            const key = getNotFoundImgKey(data);
            if(isKnownBot() || !data.Url || hasReportedNotFound(key)){
                return $.Deferred().resolve({ success: true, skipped: true }).promise();
            }
            reportedNotFoundImgs.add(key);
            const from = location.href;
            return validateImageReporting().then(function(allowed){
                if(!allowed){
                    reportedNotFoundImgs.delete(key);
                    return { success: true, skipped: true };
                }
                return $.ajax({
                    url: "/api/File/insertNotFondFile",
                    type: "POST",
                    contentType: 'application/json; charset=utf-8',
                    data: JSON.stringify({ ...data, from: from }),
                    dataType: "json"
                }).done(function(){saveReportedNotFound(key)})
                  .fail(function(){reportedNotFoundImgs.delete(key)});
            });
        }
    };
})();
// Suppress duplicate reports and remember successful images for this page.
var imageCheckReported = new Set();
var imageCheckSucceeded = new Set();
function rememberImageCheck(cache, source) {
    if (cache.has(source)) return;
    if (cache.size >= 500) cache.delete(cache.values().next().value);
    cache.add(source);
}
function jqueryExtend() {
    $.fn.extend({
        imgCheck: function () {
            var $self = $(this);
            $self.each(function (i, item) {
                var $image = $(item);
                var previous = $image.data("cokerImageCheck");
                if (previous) {
                    clearTimeout(previous.timer);
                    if (previous.probe) previous.probe.onload = previous.probe.onerror = null;
                }
                var state = { timer: null, pending: null, retryKey: null, retries: 0, probe: null };
                $image.data("cokerImageCheck", state);
                function sourceKey(source) {
                    if (!source || /^(data|blob):/i.test(source)) return "";
                    try {
                        var url = new URL(source, document.baseURI);
                        if (!/^https?:$/.test(url.protocol) ||
                            /\/(noimg\.jpg|directory-loading\.svg)$/i.test(url.pathname)) return "";
                        return url.href;
                    } catch (_) { return ""; }
                }
                function stopProbe() {
                    if (!state.probe) return;
                    state.probe.onload = state.probe.onerror = null;
                    state.probe = null;
                }
                function cancel() {
                    clearTimeout(state.timer);
                    stopProbe();
                    state.timer = null;
                    state.pending = null;
                    state.retryKey = null;
                    state.retries = 0;
                }
                function report(source, key) {
                    // 同一個網址只回報一次
                    if (imageCheckReported.has(key)) return;
                    rememberImageCheck(imageCheckReported, key);
                    FileApi.insertNotFondFile({ Url: source, FK_WebsiteID: typeof (SiteId) == "undefined" ? 0 : SiteId });
                }
                // 一般圖片：失敗當下先換成 noImg，背景用 Image 物件重試原網址，成功才換回原圖。
                function retryBehindNoImg(pending) {
                    var swapped = (item.getAttribute("src") || "") === pending.source;
                    if (swapped) item.setAttribute("src", "/images/noImg.jpg");
                    function next() {
                        if (state.pending !== pending) return;
                        if (state.retries >= 2) {
                            state.pending = null;
                            report(pending.source, pending.key);
                            return;
                        }
                        state.timer = setTimeout(probe,
                            (state.retries === 0 ? 3000 : 6000) + Math.floor(Math.random() * 500));
                    }
                    function probe() {
                        state.timer = null;
                        if (state.pending !== pending || !item.isConnected) return;
                        if (navigator.onLine === false) {
                            state.timer = setTimeout(probe, 3000);
                            return;
                        }
                        state.retries++;
                        var tester = new Image();
                        state.probe = tester;
                        tester.onload = function () {
                            stopProbe();
                            if (tester.naturalWidth <= 0) { next(); return; }
                            if (state.pending !== pending) return;
                            state.pending = null;
                            if (swapped && item.getAttribute("src") === "/images/noImg.jpg") item.setAttribute("src", pending.source);
                        };
                        tester.onerror = function () {
                            stopProbe();
                            next();
                        };
                        tester.src = pending.source;
                    }
                    next();
                }
                function schedule(source, placeholder) {
                    var key = sourceKey(source);
                    var retries = state.retryKey === key ? state.retries : 0;
                    cancel();
                    if (!key || imageCheckSucceeded.has(key)) return;
                    // 同一個網址已確認失敗（例如多張卡片共用 /favicon.ico）：不再重試，直接換成 noImg。
                    if (imageCheckReported.has(key)) retries = 2;
                    state.retryKey = key;
                    state.retries = retries;
                    var pending = { key: key, source: source, placeholder: placeholder };
                    state.pending = pending;
                    if (placeholder == null) {
                        retryBehindNoImg(pending);
                        return;
                    }
                    // LazyImage 管理的圖片由 LazyImage 自己重試，這裡只負責最後回報。
                    function attempt() {
                        state.timer = null;
                        if (state.pending !== pending || !item.isConnected || imageCheckSucceeded.has(key)) return;
                        var current = sourceKey(item.currentSrc || item.getAttribute("src"));
                        var displayed = item.getAttribute("src") || "";
                        var isLazyFallback = displayed === placeholder;
                        if (current !== key && !isLazyFallback) return;
                        if (current === key && item.naturalWidth > 0) return;
                        if (!isLazyFallback && !item.complete) return;
                        if (navigator.onLine === false) {
                            state.timer = setTimeout(attempt, 3000);
                            return;
                        }
                        state.pending = null;
                        report(source, key);
                        if (!isLazyFallback && displayed === source) item.setAttribute("src", "/images/noImg.jpg");
                    }
                    state.timer = setTimeout(attempt, 0);
                }
                // Namespaced handlers make repeated imgCheck calls idempotent.
                $image.off(".cokerImageCheck")
                    .on("coker:image-reset.cokerImageCheck", cancel)
                    .on("coker:image-error.cokerImageCheck", function (event) {
                        var failure = event.originalEvent.detail;
                        schedule(failure.source, failure.placeholder);
                    })
                    .on("load.cokerImageCheck", function () {
                        var key = sourceKey(item.currentSrc || item.getAttribute("src"));
                        if (!key || item.naturalWidth <= 0) return;
                        rememberImageCheck(imageCheckSucceeded, key);
                        if (state.pending && state.pending.key === key) cancel();
                    })
                    .on("error.cokerImageCheck", function () {
                        if (item.cokerLazyImageManaged) return;
                        var declared = item.getAttribute("src") || "";
                        var actual = item.currentSrc || declared;
                        schedule(sourceKey(actual) === sourceKey(declared) ? declared : actual, null);
                    });
                if (item.complete && item.naturalWidth > 0) {
                    var loaded = sourceKey(item.currentSrc || item.getAttribute("src"));
                    if (loaded) rememberImageCheck(imageCheckSucceeded, loaded);
                }
            });
            return $self;
        }, changeTagName: function (newTag) {
            let newElements = [];
            this.each(function () {
                let $oldElement = $(this);
                let $newElement = $(`<${newTag}>`);

                // 複製所有屬性
                $.each(this.attributes, function () {
                    $newElement.attr(this.name, this.value);
                });

                // 複製內容
                $newElement.html($oldElement.html());

                // 替換舊的元素
                $oldElement.replaceWith($newElement);

                // 保存新元素以便返回
                newElements.push($newElement[0]);
            });

            // 返回新元素的 jQuery 物件
            return $(newElements);
        },
        getFormJson: function () {
            const form = $(this);
            const excludedNames = [];
            const handledNames = [];
            const formDataObject = $(form).serializeArray();

            $(formDataObject).each(function () {
                const obj = this;
                const field = $(form).find(`[name="${obj.name}"]`);
                const getTitleNearby = function(field) {
                    let wrapper = field.closest('.d-flex');

                    while (wrapper.length) {
                        const title = wrapper.prevAll('.title').first().text().trim();
                        if (title) return title;
                        wrapper = wrapper.parent().closest('.d-flex');
                    }

                    return '';
                }
                // 排除在隱藏容器（data-show-on + .d-none）中的欄位
                const hiddenContainer = field.closest('[data-show-on].d-none');
                if (hiddenContainer.length || !obj.name || excludedNames.includes(obj.name) || handledNames.includes(obj.name)) {
                    obj.ignore = true;
                    return;
                }
                obj.title = field.closest('.form-floating').find('.title').first().text().trim() ||
                    field.closest('.form-floating').find('label').first().text().trim() || "";
                // 控制 title 與 value
                switch (field.prop("tagName")) {
                    case "SELECT":
                        obj.value = field.find("option:selected").text().trim();
                        break;
                    case "INPUT":
                        switch (field.attr("type")) {
                            case "radio":
                                const checked = $(form).find(`input[name="${obj.name}"]:checked`);
                                const label = $(form).find(`label[for="${checked.attr("id")}"]`).text().trim();
                                obj.title = getTitleNearby(checked) || "";
                                obj.value = label;

                                // 若有補充輸入框（如 text 緊跟在 radio 後）
                                const extraInput = checked.closest('.form-check, .d-flex').find('input[type="text"]');
                                if (extraInput.length && extraInput.val().trim()) {
                                    obj.value += `：${extraInput.val().trim()}`;
                                    excludedNames.push(extraInput.attr("name"));
                                }
                                break;
                            case "checkbox":
                                obj.title = field.closest('.d-flex').prevAll('.title').first().text().trim() ||
                                    field.closest('.d-flex').prevAll('label').first().text().trim() || "";
                                obj.value = '';

                                $(form).find(`[name="${obj.name}"]:checked`).each(function () {
                                    const $checked = $(this);
                                    let lbl = $checked.nextAll("label").first().text().trim();
                                    const extraInput = $checked.closest('.form-check, .checkbox_input_text').find('input[type="text"]');

                                    if (extraInput.length && extraInput.val().trim()) {
                                        lbl += `：${extraInput.val().trim()}`;
                                        excludedNames.push(extraInput.attr("name"));
                                    }

                                    obj.value += lbl + " ,";
                                });

                                obj.value = obj.value.replace(/ ,$/, '');
                                break;

                            default:
                                obj.value = field.val().trim();
                                break;
                        }
                        break;
                    default:
                        obj.value = field.val().trim();
                        break;
                }
                if (obj.value === "captcha") obj.title = "";
                handledNames.push(obj.name);
            });
            return formDataObject.filter(f => !f.ignore);
        }
    });
    $.extend({
        htmlDecode: function (encodedString) {
            var textArea = document.createElement('textarea');
            textArea.innerHTML = encodedString;
            const isHtml = /<[^>/]+>/.test(textArea.value.replace(`<div class="container">`, ""));
            return isHtml ? textArea.value : textArea.value.replace(/\n/g, "<br />");
        },
        loadCss: function (src) {
            const _dfr = $.Deferred();
            let head = document.getElementsByTagName('HEAD')[0];

            // Create new link Element
            let link = document.createElement('link');

            // set the attributes for link element
            link.rel = 'stylesheet';

            link.type = 'text/css';

            link.href = src;
            link.onload = function () {
                _dfr.resolve();
            };
            // Append link element to HTML head
            head.appendChild(link);
            return _dfr.promise();
        },
        LoadJs: function (src) {
            const _dfr = $.Deferred();
            let head = document.getElementsByTagName('HEAD')[0];
            let link = document.createElement('script');
            link.type = 'text/javascript';
            link.src = src;

            if (/.mjs$/.test(src)) {
                link.type = "module";
            }
            link.onload = function () {
                _dfr.resolve();
            };
            link.onerror = function () {
                _dfr.reject(new Error(`Failed to load script: ${src}`));
            };
            // Append link element to HTML head
            head.appendChild(link);
            return _dfr.promise();
        }
    });
}

if (!String.prototype.format) {
    String.prototype.format = function () {
        var args = arguments;
        return this.replace(/{(\d+)}/g, function (match, number) {
            return typeof args[number] != 'undefined'
                ? args[number]
                : match
                ;
        });
    };
}
if (!Storage.prototype.isNullOrEmpty) {
    Storage.prototype.isNullOrEmpty = function (key) {
        const value = this.getItem(key);
        return value === null || value === "";
    };
}

if (window.jQuery && typeof jqueryExtend === "function") {
    jqueryExtend();
}
