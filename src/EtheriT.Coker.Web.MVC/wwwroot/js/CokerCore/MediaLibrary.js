(function (window) {
    "use strict";

    // 媒體庫共用元件。
    // Coker.MediaLibrary.choose({ anchor, kind: "image", onUpload, onPick })：點擊上傳處時，讓使用者選「新增檔案」或「從媒體庫選擇」。
    // Coker.MediaLibrary.open({ kind: "image", multiple: false })：直接開啟媒體庫，回傳 Promise<檔案陣列>，取消時為空陣列。
    // Coker.MediaLibrary.toFile(item)：轉成可放進既有上傳流程的檔案代號；co.File.Upload 看到代號會改為綁定既有檔案，不重新上傳。
    // kind：image 圖片、video 影片、media 圖片與影片、file 其他檔案。

    const ReferenceType = "application/x-coker-media-library";
    const PageSize = 24;
    let activeMenu = null;
    let activeDialog = null;
    // 同一頁面再次開啟時，回到上次選的分類或資料夾。
    const lastViews = {};

    function toFile(item) {
        // 內容不是圖片，類型也不在允許清單內；若有流程沒經過 co.File.Upload，伺服器會拒收，不會存成壞檔。
        return new File([String(item.id)], item.name || "file", { type: `${ReferenceType};id=${item.id}` });
    }

    function idOf(file) {
        const match = file instanceof File && file.type.indexOf(ReferenceType) === 0
            ? /;id=(\d+)$/.exec(file.type)
            : null;
        return match ? Number(match[1]) : 0;
    }

    function findReference(formData) {
        if (!formData || typeof formData.getAll !== "function") return 0;
        return formData.getAll("files").map(idOf).find(id => id > 0) || 0;
    }

    function bind(fileUploadId, formData) {
        const text = name => {
            const value = formData.get(name);
            return value === null || value === "undefined" ? "" : String(value);
        };
        return $.ajax({
            url: "/api/FileUpload/BindMediaLibraryFile",
            type: "POST",
            contentType: "application/json; charset=utf-8",
            headers: _c.Data.Header,
            dataType: "json",
            data: JSON.stringify({
                FileUploadId: fileUploadId,
                Type: Number(text("type")) || 0,
                Sid: Number(text("sid")) || 0,
                SerNo: Number(text("serno")) || 0,
                FileName: text("filename"),
                AreaKey: text("areakey"),
                IsVisible: text("isVisible") !== "false",
                IsEncryption: text("isEncryption") === "true"
            })
        });
    }

    function formatSize(size) {
        const value = Number(size) || 0;
        return value < 1024
            ? `${value} B`
            : value < 1048576
                ? `${(value / 1024).toFixed(1)} KB`
                : value < 1073741824
                    ? `${(value / 1048576).toFixed(1)} MB`
                    : `${(value / 1073741824).toFixed(1)} GB`;
    }

    function element(tag, className, text) {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (text !== undefined) node.textContent = text;
        if (tag === "button") node.type = "button";
        return node;
    }

    // Bootstrap 視窗開啟時會把焦點搶回去，造成搜尋欄無法輸入。
    function keepFocus(node) {
        node.addEventListener("focusin", event => event.stopPropagation());
    }

    function closeMenu() {
        if (!activeMenu) return;
        activeMenu.dispose();
        activeMenu = null;
    }

    function choose(options) {
        closeMenu();
        const anchor = options.anchor;
        const menu = element("div", "media_library_menu");
        const upload = element("button", "media_library_menu_item", "新增檔案");
        const library = element("button", "media_library_menu_item", "從媒體庫選擇");
        menu.setAttribute("role", "menu");
        [upload, library].forEach(button => {
            button.setAttribute("role", "menuitem");
            menu.appendChild(button);
        });
        keepFocus(menu);
        document.body.appendChild(menu);

        const box = anchor.getBoundingClientRect();
        const left = Math.min(Math.max(8, box.left), window.innerWidth - menu.offsetWidth - 8);
        const below = Math.max(8, box.bottom + 4);
        const top = below + menu.offsetHeight > window.innerHeight - 8
            ? Math.max(8, Math.min(box.top - 4, window.innerHeight - 8) - menu.offsetHeight)
            : below;
        menu.style.left = `${left}px`;
        menu.style.top = `${top}px`;

        const outside = event => { if (!menu.contains(event.target)) closeMenu(); };
        const keydown = event => {
            if (event.key === "Escape") {
                event.preventDefault();
                event.stopPropagation();
                closeMenu();
                anchor.focus?.();
            } else if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                (document.activeElement === upload ? library : upload).focus();
            }
        };
        const moved = event => { if (!menu.contains(event.target)) closeMenu(); };
        document.addEventListener("mousedown", outside, true);
        document.addEventListener("keydown", keydown, true);
        window.addEventListener("scroll", moved, true);
        window.addEventListener("resize", closeMenu);
        activeMenu = {
            dispose: function () {
                document.removeEventListener("mousedown", outside, true);
                document.removeEventListener("keydown", keydown, true);
                window.removeEventListener("scroll", moved, true);
                window.removeEventListener("resize", closeMenu);
                menu.remove();
            }
        };

        upload.addEventListener("click", function () {
            closeMenu();
            options.onUpload();
        });
        library.addEventListener("click", function () {
            closeMenu();
            open(options).then(items => { if (items.length) options.onPick(items); });
        });
        upload.focus({ preventScroll: true });
    }

    function open(options) {
        activeDialog?.close();
        const settings = Object.assign({ kind: "image", formats: "", multiple: false }, options);
        const labels = { image: "圖片", video: "影片", media: "圖片或影片", file: "檔案" };
        const label = labels[settings.kind] || labels.file;

        return new Promise(function (resolve) {
            const dialog = element("dialog", "media_library");
            const header = element("div", "media_library_header");
            const title = element("h2", "media_library_title", `從媒體庫選擇${label}`);
            const close = element("button", "btn-close");
            const search = element("input", "form-control media_library_search");
            const main = element("div", "media_library_main");
            const folderList = element("nav", "media_library_folders");
            const content = element("div", "media_library_content");
            const heading = element("div", "media_library_heading");
            const body = element("div", "media_library_body");
            const grid = element("div", "media_library_grid");
            const message = element("div", "media_library_message");
            const searchAll = element("button", "btn btn-outline-secondary btn-sm d-none", "改找全部檔案");
            const pager = element("div", "media_library_pager");
            const previous = element("button", "btn btn-outline-secondary btn-sm", "上一頁");
            const pageText = element("span");
            const next = element("button", "btn btn-outline-secondary btn-sm", "下一頁");
            const footer = element("div", "media_library_footer");
            const status = element("span", "media_library_status");
            const cancel = element("button", "btn btn-outline-secondary", "取消");
            const confirm = element("button", "btn btn-primary", "使用");
            const selected = new Map();
            // usage：用在哪裡的分類；folder：資料夾。兩者都空白就是全部。
            let view = lastViews[settings.kind] || { usage: "", folder: "" };
            let foldersLoaded = false;
            let page = 1;
            let request = 0;
            let timer = null;
            let result = [];

            close.setAttribute("aria-label", "關閉");
            search.type = "search";
            search.placeholder = "搜尋原始檔名、編碼檔名，或貼上圖片網址、資料夾路徑";
            search.setAttribute("aria-label", search.placeholder);
            folderList.setAttribute("aria-label", "分類與資料夾");
            message.setAttribute("role", "status");
            dialog.setAttribute("aria-label", title.textContent);
            header.append(title, close);
            body.append(grid, message, searchAll);
            pager.append(previous, pageText, next);
            content.append(heading, body, pager);
            main.append(folderList, content);
            footer.append(status, cancel, confirm);
            dialog.append(header, search, main, footer);
            keepFocus(dialog);
            document.body.appendChild(dialog);

            function syncSelection() {
                confirm.disabled = selected.size === 0;
                const single = selected.size === 1 ? selected.values().next().value : null;
                status.textContent = single
                    ? `已選：${single.name}（${single.path}）`
                    : selected.size ? `已選 ${selected.size} 個` : settings.multiple ? "可選擇多個" : "請選擇一個";
                status.title = Array.from(selected.values(), item => item.path).join("\n");
                grid.querySelectorAll(".media_library_item").forEach(node =>
                    node.setAttribute("aria-pressed", String(selected.has(Number(node.dataset.id)))));
            }

            function finish() {
                if (!selected.size) return;
                result = Array.from(selected.values());
                dialog.close();
            }

            function syncView() {
                folderList.querySelectorAll(".media_library_folder").forEach(node => {
                    const current = node.dataset.usage === view.usage && node.dataset.folder.toLowerCase() === view.folder.toLowerCase();
                    if (current) {
                        node.setAttribute("aria-current", "true");
                        node.scrollIntoView({ block: "nearest" });
                    } else node.removeAttribute("aria-current");
                });
            }

            function viewButton(name, count, usage, folder, title) {
                const node = element("button", "media_library_folder");
                node.dataset.usage = usage;
                node.dataset.folder = folder;
                node.title = title;
                node.style.paddingLeft = `${0.5 + (folder.split("/").length - 1)}rem`;
                node.append(element("span", "media_library_folder_name", name));
                if (count !== null) node.append(element("span", "media_library_folder_count", count));
                node.addEventListener("click", function () {
                    search.value = "";
                    openView(usage, folder);
                });
                return node;
            }

            function renderViews(usages, folders) {
                const nodes = [viewButton("全部", null, "", "", "全部檔案")];
                if (usages.length) nodes.push(element("div", "media_library_folder_heading", "用在哪裡"));
                usages.forEach(item => nodes.push(viewButton(item.name, item.count, item.key, "", item.name)));
                if (folders.length) nodes.push(element("div", "media_library_folder_heading", "其他資料夾"));
                folders.forEach(item => nodes.push(viewButton(item.name, item.count, "", item.path, `/upload/${item.path}`)));
                folderList.replaceChildren(...nodes);
            }

            function openView(usage, folder) {
                window.clearTimeout(timer);
                view = { usage, folder };
                load(1);
            }

            function render(item) {
                const node = element("button", "media_library_item");
                const preview = element("span", "media_library_preview");
                const isImage = item.contentType.indexOf("image/") === 0;
                const usageText = item.usageCount ? `用在${item.usageNames.join("、")}（${item.usageCount} 處）` : "尚未使用";
                node.dataset.id = item.id;
                node.title = `原始檔名：${item.name}\n編碼檔名：${item.storedName}\n路徑：${item.path}\n${usageText}`;
                if (isImage) {
                    const image = element("img");
                    image.alt = "";
                    image.loading = "lazy";
                    image.addEventListener("error", function () {
                        // 部分格式沒有縮圖，改讀原圖；原圖也讀不到就標示。
                        if (!image.dataset.original) {
                            image.dataset.original = "true";
                            image.src = item.path;
                        } else image.replaceWith(element("span", "media_library_missing", "無法預覽"));
                    });
                    image.src = `/api/FileManagement/Thumbnail?path=${encodeURIComponent(item.relativePath)}`;
                    preview.appendChild(image);
                } else {
                    preview.appendChild(element("span", "material-symbols-outlined",
                        item.contentType.indexOf("video/") === 0 ? "movie" : "description"));
                }
                node.append(preview, element("span", "media_library_name", item.name));
                if (item.storedName !== item.name) node.append(element("span", "media_library_meta", item.storedName));
                if (item.size) node.append(element("span", "media_library_meta", formatSize(item.size)));
                node.append(element("span", "media_library_meta", usageText));
                node.addEventListener("click", function () {
                    const wasSelected = selected.has(item.id);
                    if (!settings.multiple) selected.clear();
                    if (wasSelected && settings.multiple) selected.delete(item.id);
                    else selected.set(item.id, item);
                    syncSelection();
                });
                if (!settings.multiple) node.addEventListener("dblclick", finish);
                grid.appendChild(node);
            }

            function load(targetPage) {
                const current = ++request;
                const keyword = search.value.trim();
                message.textContent = "載入中…";
                grid.replaceChildren();
                heading.textContent = "";
                searchAll.classList.add("d-none");
                pager.classList.add("d-none");
                syncView();
                $.ajax({
                    url: "/api/FileUpload/MediaLibrary",
                    type: "GET",
                    headers: _c.Data.Header,
                    dataType: "json",
                    data: {
                        Kind: settings.kind,
                        Formats: settings.formats || "",
                        Usage: view.usage,
                        Folder: view.folder,
                        Keyword: keyword,
                        IncludeFolders: !foldersLoaded,
                        Page: targetPage,
                        PageSize: PageSize
                    }
                }).done(function (response) {
                    if (current !== request) return;
                    if (response.folders) {
                        foldersLoaded = true;
                        renderViews(response.usages, response.folders);
                    }
                    page = response.page;
                    // 貼上路徑時切換到所在的資料夾；只有資料夾路徑時不留在搜尋欄。
                    view = { usage: response.usage, folder: response.folder };
                    if (response.isFolderPath) search.value = "";
                    syncView();
                    if (folderList.querySelector('[aria-current="true"]')) lastViews[settings.kind] = view;
                    response.items.forEach(render);
                    body.scrollTop = 0;

                    const isSearch = keyword && !response.isFolderPath;
                    heading.textContent = `${response.title}${isSearch ? "・搜尋結果" : ""}，共 ${response.total} 個`;
                    message.textContent = response.total ? ""
                        : isSearch ? `找不到符合「${keyword}」的${label}`
                            : view.usage || view.folder ? `「${response.title}」沒有可用的${label}` : `媒體庫目前沒有可用的${label}`;
                    // 貼上網址時本來就會找全部檔案，不需要再提供。
                    searchAll.classList.toggle("d-none", response.total > 0 || !(view.usage || view.folder) || (isSearch && /[\\/]/.test(keyword)));
                    searchAll.textContent = isSearch ? "改找全部檔案" : "看全部檔案";
                    pager.classList.toggle("d-none", response.pageCount <= 1);
                    pageText.textContent = `第 ${page} / ${response.pageCount} 頁`;
                    previous.disabled = page <= 1;
                    next.disabled = page >= response.pageCount;
                    syncSelection();
                }).fail(function () {
                    if (current !== request) return;
                    message.textContent = "媒體庫載入失敗，請再試一次";
                    searchAll.textContent = "重新載入";
                    searchAll.classList.remove("d-none");
                });
            }

            search.addEventListener("input", function () {
                window.clearTimeout(timer);
                timer = window.setTimeout(() => load(1), 300);
            });
            search.addEventListener("keydown", function (event) {
                if (event.key !== "Enter") return;
                event.preventDefault();
                window.clearTimeout(timer);
                load(1);
            });
            searchAll.addEventListener("click", () => openView("", ""));
            previous.addEventListener("click", () => load(page - 1));
            next.addEventListener("click", () => load(page + 1));
            confirm.addEventListener("click", finish);
            [close, cancel].forEach(button => button.addEventListener("click", () => dialog.close()));
            dialog.addEventListener("close", function () {
                window.clearTimeout(timer);
                request += 1;
                dialog.remove();
                if (activeDialog === dialog) activeDialog = null;
                resolve(result);
            });

            activeDialog = dialog;
            dialog.showModal();
            search.focus();
            syncSelection();
            load(1);
        });
    }

    const cokerRoot = typeof Coker !== "undefined" ? Coker : (window.Coker || {});
    cokerRoot.MediaLibrary = { choose, open, toFile, idOf, findReference, bind, formatSize };
    window.Coker = cokerRoot;
})(window);
