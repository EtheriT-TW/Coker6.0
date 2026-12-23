(function (global, $) {
    "use strict";

    // 對應後端 PageTypeEnum。
    const PAGE = { general: 1, home: 2, redirect: 6, group: 7 };
    const SYSTEM_TYPES = [2, 3, 4, 5];

    const purposeNames = {
        page: "開啟這一頁",
        link: "前往其他網址",
        group: "只展開子選單",
        system: "開啟系統功能頁",
        redirect: "舊網址轉址"
    };

    // 「誰看得到」對應的三個儲存欄位；沒列出的欄位維持原值。
    const visibilityOptions = {
        menu: { text: "公開，並放在主選單", help: "訪客可以在主選單看到。", values: { isFromShelves: true, visible: true, showToMenu: true } },
        hidden: { text: "公開，但不放在主選單", help: "其他頁面仍可連過來，搜尋引擎也能收錄。", values: { isFromShelves: true, visible: true, showToMenu: false } },
        url: { text: "先不公開", help: "不出現在選單，也不讓搜尋引擎收錄；知道網址的人仍能開啟。", values: { isFromShelves: true, visible: false } },
        off: { text: "下架，任何人都打不開", help: "用原本的網址開啟會顯示找不到頁面。", values: { isFromShelves: false } }
    };
    // 轉址和購物車、會員、搜尋不會出現在主選單，只分啟用和停用。
    const statusOptions = {
        on: { text: "啟用", help: "", values: { isFromShelves: true } },
        off: { text: "停用", help: "", values: { isFromShelves: false } }
    };

    function CokerMenuEditorForm(options) {
        const settings = $.extend(true, {
            root: "#MenuEditorForm",
            offcanvas: "#offcanvasSite",
            form: "#frmEdit",
            pageType: "#pageType",
            routerName: "#routerName",
            linkUrl: "#linkUrl",
            popular: "#popular",
            popularDisplay: "#popularDisplay",
            buttons: {
                update: "#btnUpdate",
                add: "#btnAdd",
                refresh: "#btnRefresh"
            },
            uploads: {
                icon: "#IconImageUpload",
                image: "#ImageUpload",
                overImage: "#OverImageUpload"
            },
            getPageTypes: null
        }, options || {});

        const api = this;
        const $root = $(settings.root);
        const $form = $root.find(settings.form);
        let pageTypes = [];
        let initialized = false;
        let mode = "add";
        let purpose = null;
        let editingId = null;
        let hasContent = false;
        // 切換作用時暫時收起的網址，切回來時還原。
        let stash = {};

        function toBool(value) {
            return value === true || value === 1 || value === "true";
        }

        function find(selector) {
            return $root.find(selector);
        }

        function getPageTypeOption(value) {
            const pageType = parseInt(value ?? find(settings.pageType).val(), 10);
            return pageTypes.find(function (item) {
                return parseInt(item.value, 10) === pageType;
            }) || null;
        }

        function getUploadElement(slot) {
            const selector = settings.uploads[slot];
            return selector ? find(selector) : $();
        }

        function syncToggle($toggle) {
            const $input = $toggle.find('input[type="hidden"].item-menu').first();
            const enabled = toBool($input.val());
            const $button = $toggle.find(".menu-editor-toggle__button");
            const icon = enabled ? $toggle.data("icon-on") : $toggle.data("icon-off");
            const stateText = enabled
                ? ($toggle.attr("data-state-on") || "是")
                : ($toggle.attr("data-state-off") || "否");
            const labelText = $toggle.find(".menu-editor-toggle__label").text().trim();

            $toggle.toggleClass("is-active", enabled);
            $button
                .attr("aria-pressed", enabled.toString())
                .attr("title", `${labelText}：${stateText}`);
            $toggle.find("[data-menu-toggle-icon]").text(icon || (enabled ? "check" : "close"));
            $toggle.find("[data-menu-toggle-state]").text(stateText);
        }

        function bindToggles() {
            $root
                .off("click.menuEditorFormToggle", "[data-menu-toggle] .menu-editor-toggle__button")
                .on("click.menuEditorFormToggle", "[data-menu-toggle] .menu-editor-toggle__button", function () {
                    const $toggle = $(this).closest("[data-menu-toggle]");
                    const $input = $toggle.find('input[type="hidden"].item-menu').first();
                    $input.val((!toBool($input.val())).toString()).trigger("change");
                    syncToggle($toggle);
                });
        }

        this.initialize = function () {
            if (initialized) {
                return $.Deferred().resolve(pageTypes).promise();
            }

            initialized = true;
            this.clearUploads();
            this.syncPopularDisplay();
            bindToggles();
            bindPurpose();
            this.syncToggles();

            if (typeof settings.getPageTypes !== "function") {
                return $.Deferred().resolve(pageTypes).promise();
            }

            const self = this;
            let request;
            try {
                request = settings.getPageTypes();
            } catch (error) {
                initialized = false;
                return $.Deferred().reject(error).promise();
            }

            const loading = request.then(function (result) {
                if (!result.success) {
                    return $.Deferred()
                        .reject(result.error || "無法取得頁面類型")
                        .promise();
                }

                pageTypes = result.type || [];
                const $select = find("#SystemPageType").empty();
                pageTypes.forEach(function (item) {
                    if (SYSTEM_TYPES.includes(parseInt(item.value, 10)))
                        $select.append($("<option>", { value: item.value, text: item.key }));
                });

                self.updatePurposeUi();
                return pageTypes;
            });

            loading.fail(function () {
                initialized = false;
            });
            return loading;
        };

        function field(name) {
            return $form.find(`[name="${name}"]`);
        }

        function text(name) {
            return String(field(name).val() ?? "").trim();
        }

        function currentType() {
            return parseInt(find(settings.pageType).val(), 10);
        }

        // 依現有資料判斷選單的作用，判斷結果和前台目前的行為一致；資料不足時回傳原因，由使用者選擇。
        function detectPurpose() {
            const type = currentType();
            const router = text("routerName");
            const link = text("linkUrl");

            if (type === PAGE.group) return { purpose: "group" };
            if (SYSTEM_TYPES.includes(type)) return { purpose: "system" };
            if (type === PAGE.redirect) {
                if (router && link) return { purpose: "redirect" };
                return {
                    reason: link ? "這是轉址選單，但沒有填舊網址，請確認用途。"
                        : router ? "這是轉址選單，但沒有填要跳到的網址，請確認用途。"
                        : "這是轉址選單，但兩個網址都沒有填，請確認用途。"
                };
            }
            if (type === PAGE.general) {
                // 一般頁面只要有連結，前台就會直接跳轉。
                if (link) return { purpose: "link" };
                if (router) return { purpose: "page" };
                return { reason: "這個選單還沒有設定網址，請選擇用途。" };
            }
            return { reason: "無法判斷這個選單的用途，請選擇。" };
        }

        // 主選單只會放一般頁面、首頁和結構頁面。
        function currentVisibilityOptions() {
            const statusOnly = purpose === "redirect"
                || (purpose === "system" && currentType() !== PAGE.home);
            return statusOnly ? statusOptions : visibilityOptions;
        }

        function syncVisibility() {
            const options = currentVisibilityOptions();
            const onShelves = toBool(field("isFromShelves").val());
            let key;
            if (options === statusOptions) key = onShelves ? "on" : "off";
            else if (!onShelves) key = "off";
            else if (!toBool(field("visible").val())) key = "url";
            else key = toBool(field("showToMenu").val()) ? "menu" : "hidden";

            find("#MenuVisibility").empty().append(Object.keys(options).map(function (name) {
                return $("<option>", { value: name, text: options[name].text });
            })).val(key);
            find("#MenuVisibilityHelp").text(options[key].help);
            find('label[for="MenuVisibility"]').text(options === statusOptions ? "狀態" : "誰看得到");
        }

        function sitePrefix() {
            const orgName = typeof OrgName === "string" ? OrgName : "";
            return orgName ? `/${orgName}/` : "/";
        }

        function updateRouterHelp() {
            if (purpose === "redirect") {
                find("#RouterNameHelp").text("例如 /tw/index.asp?au_id=1，可以包含參數。");
                return;
            }
            const router = text("routerName");
            const site = typeof defaultUrl === "string" ? defaultUrl.replace(/\/+$/, "") : "";
            find("#RouterNameHelp").text(router
                ? `完整網址：${site}${sitePrefix()}${router}`
                : "只填網址的最後一段，例如 About，不要貼整串網址。");
        }

        function updateLinkHelp() {
            const router = text("routerName");
            let help = "貼上完整網址，或站內路徑，例如 /站台名稱/About。";
            if (purpose === "link" && router) {
                help = `這一頁自己的網址「${router}」也會轉到這裡。` + (hasContent ? "這一頁編輯過的內容不會顯示。" : "");
            } else if (purpose === "system") {
                help = "目前已設定連結，點選單時會前往這個網址；清空就會開啟功能頁。";
            }
            find("#LinkUrlHelp").text(help);
        }

        function updateAdvancedSummary() {
            const icon = text("icon");
            const configured = [
                [icon && icon !== "empty", "圖示"],
                [text("subTitle"), "子標題"],
                [text("imgUrl"), "選單圖片"],
                [text("overImgUrl"), "滑鼠覆蓋圖片"],
                [toBool(field("lanBar").val()), "語言列"],
                [purpose !== "link" && toBool(field("target").val()), "另開視窗"]
            ];
            if (purpose === "page" || purpose === "system") {
                configured.push(
                    [!toBool(field("visibleHeader").val()), "不顯示版頭"],
                    [!toBool(field("visibleFooter").val()), "不顯示頁尾"],
                    [!toBool(field("visibleTitle").val()), "不顯示標題"],
                    [text("description"), "頁面描述"],
                    [toBool(field("noIndex").val()), "禁止收錄"]
                );
            }
            const names = configured.filter(item => item[0]).map(item => item[1]);
            find("#MenuAdvancedSummary").text(names.length ? "已設定：" + names.join("、") : "一般情況不用調整");
        }

        this.updatePurposeUi = function () {
            const isPage = purpose === "page";
            const isRedirect = purpose === "redirect";
            const showLink = purpose === "link" || isRedirect
                || (purpose === "system" && (text("linkUrl") !== "" || stash.systemLink));

            find("#MenuPurposeCurrent").text(purpose ? purposeNames[purpose] : "尚未選擇");
            find("[data-menu-purpose]").each(function () {
                const selected = $(this).data("menuPurpose") === purpose;
                $(this).toggleClass("is-active", selected).attr("aria-pressed", selected.toString());
            });

            find("#LinkSettingsBlock").toggleClass("d-none", !purpose || purpose === "group");
            find("#SystemPageBlock").toggleClass("d-none", purpose !== "system");
            find("#RouterNameBlock").toggleClass("d-none", !isPage && !isRedirect);
            find("#LinkUrlBlock").toggleClass("d-none", !showLink);
            find("#RouterNamePrefix").toggleClass("d-none", !isPage).text(sitePrefix());
            find('label[for="routerName"]').text(isRedirect ? "訪客開啟的舊網址" : "這一頁的網址");
            find('label[for="linkUrl"]').text(isRedirect ? "自動跳到的新網址"
                : purpose === "system" ? "點選單時前往的網址" : "要前往的網址");
            if (purpose === "system") find("#SystemPageType").val(String(currentType()));

            find("#MenuTarget").toggleClass("d-none", isRedirect || purpose === "group")
                .appendTo(find(purpose === "link" ? "#TargetSlotMain" : "#TargetSlotAdvanced"));
            find("[data-menu-page-only]").toggleClass("d-none", !!purpose && !isPage && purpose !== "system");

            updateRouterHelp();
            updateLinkHelp();
            syncVisibility();
            updateAdvancedSummary();
        };

        function togglePurposeOptions(open) {
            find("#MenuPurposeOptions").toggleClass("d-none", !open);
            find("#btnMenuPurposeChange")
                .toggleClass("d-none", mode === "add" || !purpose)
                .attr("aria-expanded", open.toString())
                .text(open ? "收起" : "變更");
        }

        function showReason(reason) {
            find("#MenuPurposeReason").text(reason || "").toggleClass("d-none", !reason);
        }

        function systemRouterName(type) {
            return getPageTypeOption(type)?.routerName || "";
        }

        // 使用者改選作用：只在這裡改寫頁面類型和網址，單純開啟編輯不會動到原本的資料。
        function applyPurpose(next) {
            const previousType = currentType();
            const wasSystem = SYSTEM_TYPES.includes(previousType);
            const router = text("routerName");
            const link = text("linkUrl");
            if (router && !wasSystem) stash.router = router;
            if (link) stash.link = link;

            const type = next === "group" ? PAGE.group
                : next === "redirect" ? PAGE.redirect
                : next === "system" ? (wasSystem ? previousType : parseInt(find("#SystemPageType option").first().val(), 10))
                : PAGE.general;
            find(settings.pageType).val(type);
            field("routerName").val(next === "group" ? ""
                : next === "system" ? systemRouterName(type)
                : stash.router || "");
            field("linkUrl").val(next === "link" || next === "redirect" ? stash.link || "" : "");
            stash.systemLink = false;
            purpose = next;
        }

        function bindPurpose() {
            $root.off(".menuPurpose")
                .on("click.menuPurpose", "[data-menu-purpose]", function () {
                    const next = $(this).data("menuPurpose");
                    if (next !== purpose) applyPurpose(next);
                    showReason("");
                    api.updatePurposeUi();
                    togglePurposeOptions(mode === "add");
                })
                .on("click.menuPurpose", "#btnMenuPurposeChange", function () {
                    togglePurposeOptions(find("#MenuPurposeOptions").hasClass("d-none"));
                })
                .on("change.menuPurpose", "#SystemPageType", function () {
                    const type = parseInt($(this).val(), 10);
                    find(settings.pageType).val(type);
                    field("routerName").val(systemRouterName(type));
                    api.updatePurposeUi();
                })
                .on("change.menuPurpose", "#MenuVisibility", function () {
                    const values = currentVisibilityOptions()[$(this).val()].values;
                    Object.keys(values).forEach(name => field(name).val(values[name].toString()));
                    syncVisibility();
                })
                .on("click.menuPurpose", settings.buttons.refresh, function () {
                    // 等編輯器先清空表單。
                    setTimeout(function () {
                        if (mode === "add") api.resetToDefaults();
                    });
                })
                .on("input.menuPurpose", "#routerName", updateRouterHelp)
                .on("input.menuPurpose change.menuPurpose", ".item-menu", updateAdvancedSummary);
        }

        this.open = function () {
            $(settings.offcanvas).addClass("offcanvas-lg");
            $root.removeClass("d-none");
        };

        this.close = function () {
            $(settings.offcanvas).removeClass("offcanvas-lg");
            $root.addClass("d-none");
        };

        // data：選單的完整資料，由編輯器先填入表單後才呼叫。
        this.prepareEdit = function (data) {
            const id = String(field("id").val());
            // 儲存後會重新載入同一筆，展開中的進階設定維持展開。
            if (id !== editingId) find("details").prop("open", false);
            mode = "edit";
            editingId = id;
            hasContent = toBool(data?.hasContan);

            this.open();
            find(settings.buttons.update).removeClass("d-none");
            find(settings.buttons.refresh + "," + settings.buttons.add).addClass("d-none");
            this.loadImagesFromForm();

            const detected = detectPurpose();
            purpose = detected.purpose || null;
            stash = { systemLink: purpose === "system" && text("linkUrl") !== "" };
            this.syncToggles();
            this.syncPopularDisplay();
            this.updatePurposeUi();
            showReason(detected.reason);
            togglePurposeOptions(!purpose);
            void co.OldUrl.show("Menu", field("id").val());
        };

        // 清空只還原可見欄位，隱藏欄位會留著上一筆編輯的值，所以新增時逐一設回預設值。
        this.resetToDefaults = function () {
            const defaults = {
                pageType: PAGE.general, visible: false, isFromShelves: true, showToMenu: true,
                visibleHeader: true, visibleFooter: true, visibleTitle: true, popularVisible: true,
                noIndex: false, lanBar: false, target: false, icon: "empty"
            };
            Object.keys(defaults).forEach(name => field(name).val(String(defaults[name])));
            purpose = "page";
            hasContent = false;
            stash = {};
            showReason("");
            this.syncToggles();
            this.updatePurposeUi();
            togglePurposeOptions(true);
        };

        this.prepareAdd = function () {
            mode = "add";
            editingId = null;
            find("details").prop("open", false);
            this.clearUploads();
            this.open();
            $form.removeClass("was-validated").find('[name="id"]').val(0);
            find(settings.buttons.refresh + "," + settings.buttons.add).removeClass("d-none");
            find(settings.buttons.update).addClass("d-none");
            find(settings.buttons.refresh).trigger("click");
            find(settings.popular).val(0);
            this.resetToDefaults();
            this.syncPopularDisplay();
            $root.find(".card-header>a").addClass("d-none");
            void co.OldUrl.show("Menu", 0);
        };

        this.clearUploads = function () {
            Object.keys(settings.uploads).forEach(function (slot) {
                const $upload = getUploadElement(slot);
                if ($upload.length && typeof $upload.ImageUploadModalClear === "function") {
                    $upload.ImageUploadModalClear();
                }
            });
        };

        this.loadImagesFromForm = function () {
            this.clearUploads();

            const imageBindings = [
                { slot: "icon", id: "#iconId", url: "#iconUrl", name: null },
                { slot: "image", id: "#imgId", url: "#imgUrl", name: "#imgName" },
                { slot: "overImage", id: "#overImgId", url: "#overImgUrl", name: "#overImgName" }
            ];

            imageBindings.forEach(function (binding) {
                const $upload = getUploadElement(binding.slot);
                if (!$upload.length || typeof global.ImageUploadModalDataInsert !== "function") return;

                global.ImageUploadModalDataInsert(
                    $upload,
                    find(binding.id).val(),
                    find(binding.url).val(),
                    binding.name ? find(binding.name).val() : ""
                );
            });
        };

        this.getUploadInput = function (slot) {
            return getUploadElement(slot).find(".img_input_frame > .img_input");
        };

        this.getDeleteList = function (slot) {
            return getUploadElement(slot).find(".img_input_frame").data("delectList");
        };

        this.syncToggles = function () {
            $root.find("[data-menu-toggle]").each(function () {
                syncToggle($(this));
            });
        };

        this.syncPopularDisplay = function () {
            const value = Number(find(settings.popular).val() || 0);
            find(settings.popularDisplay).text(
                Number.isFinite(value) ? value.toLocaleString("zh-TW") : "0"
            );
        };

        this.validate = async function (data) {
            const showError = message => {
                co.sweet.error("資料錯誤", message);
                return false;
            };
            const router = (data.routerName || "").trim();
            const link = (data.linkUrl || "").trim();

            if (!purpose) return showError("請先選擇訪客點這個選單時要做什麼。");
            if (purpose === "system" && !getPageTypeOption(data.pageType))
                return showError("無法取得頁面類型設定，請重新整理後再試。");
            if (purpose === "page") {
                if (!router) return showError("請填寫這一頁的網址。");
                if (/^https?:\/\//i.test(router))
                    return showError("這一頁的網址只填最後一段。若要連到別的網址，請改選「前往其他網址」。");
            }
            if (purpose === "link" && !link) return showError("請填寫要前往的網址。");
            if (purpose === "redirect" && (!router || !link)) return showError("請填寫舊網址和要跳到的新網址。");

            return true;
        };
    }

    global.CokerMenuEditorForm = CokerMenuEditorForm;
})(window, jQuery);
