// 商品頁的教學內容。步驟格式見 js/PageGuide/PageGuide.js。
//
// 下列畫面的按鈕、欄位、流程或文字異動時，這裡的教學要一起更新：
//   Views/ProductManagement/ProductList.cshtml、js/ProductManagement/ProductList.js（列表、編輯頁、規格）
(function (guide) {
    "use strict";
    if (!guide) return;

    // 與 ProductList.js 的 SPEC_COMPACT_QUERY 一致：這個寬度以下，規格改在側邊面板編輯。
    var COMPACT_SPEC = "(max-width: 1199px)";

    function shown(selector) { return !!guide.find(selector); }
    function checked(selector) {
        var input = document.querySelector(selector);
        return !!input && input.checked;
    }
    function editorReady() {
        var loading = typeof productEditLoadingHash !== "undefined" && productEditLoadingHash;
        return shown("#ProductContent") && /^#\d+$/.test(window.location.hash) && !loading;
    }
    function isCompactSpec() { return window.matchMedia(COMPACT_SPEC).matches; }
    function specEditorOpen() { return shown(".spec-compact-editor.show"); }

    function pickProduct() {
        return {
            target: "#devProdListGrid",
            // 操作欄只留鉛筆；新增、匯出、匯入也先變暗，搜尋和換頁仍可使用。
            dim: ".dx-command-edit, .dx-toolbar .dx-button",
            keep: ".dx-command-edit .dx-icon-edit",
            text: "找到要改的商品，按鉛筆。",
            until: editorReady,
            missing: "請先回到商品列表。"
        };
    }

    function publish() {
        return { target: "#ProductContent .btn_done", text: "按「發布」，再確認一次就完成。", click: true };
    }

    // 只有一個規格時直接指到那一格，多個時讓使用者自己選。
    function specTarget(selector) {
        return function () {
            return document.querySelectorAll("#Spec_Frame .spec_list").length > 1
                ? "#Spec_Frame"
                : "#Spec_Frame " + selector;
        };
    }

    // 多個規格時，只亮出每一列要改的那一格；規格名稱留著辨識，不能點。
    function specStep(selector, step) {
        return Object.assign({
            dim: true,
            keep: selector,
            show: ".spec_list > .specs, .spec-summary-heading, .spec-summary-price",
            side: "top"
        }, step);
    }

    function openSpecEditor() {
        return specStep(".spec-summary-edit", {
            target: specTarget(".spec-summary-edit"),
            text: "按「編輯」。",
            skip: function () { return !isCompactSpec(); },
            until: specEditorOpen
        });
    }

    function editPrice() {
        return [
            openSpecEditor(),
            specStep(".spec_list .input_price", {
                target: function () {
                    return specEditorOpen()
                        ? ".spec-compact-editor.show .spec-price-compact-button"
                        : specTarget(".input_price")();
                },
                text: "點「金額」。",
                until: function () { return shown("#PriceModal"); }
            }),
            {
                target: "#PriceModal .price_option .input_cash",
                text: "輸入價格。",
                focus: true,
                missing: "這個商品是「時價」，要先改成「現金」。"
            },
            {
                target: "#PriceModal .btn_price_save",
                text: "按「儲存」。",
                until: function () { return !shown("#PriceModal"); }
            }
        ];
    }

    function closeSpecEditor() {
        return {
            target: ".spec-compact-editor.show .btn-primary[data-bs-dismiss]",
            text: "按「完成編輯」。",
            skip: function () { return !isCompactSpec(); },
            until: function () { return !specEditorOpen(); }
        };
    }

    function addImage() {
        return [
            { target: "#ProdMedia .btn_upload_add button", text: "按「＋」新增圖片。", click: true },
            { target: "#ProdMedia .preview_frame", text: "選「圖片」，再挑一張圖。" }
        ];
    }

    function pickInModal(field, modal, saveButton, fieldText, listText) {
        return [
            { target: field, text: fieldText, until: function () { return shown(modal); } },
            { target: modal + " .modal-body", text: listText },
            { target: modal + " " + saveButton, text: "按「確認」。", until: function () { return !shown(modal); } }
        ];
    }

    guide.register([
        {
            id: "product-price",
            icon: "sell",
            title: "改價格",
            description: "調整商品的售價",
            keywords: "金額 售價 多少錢 調價 特價 現金",
            testing: true,
            steps: [pickProduct()].concat(editPrice(), closeSpecEditor(), publish())
        },
        {
            id: "product-shelf",
            icon: "storefront",
            title: "上架或下架",
            description: "開始賣或暫停販售",
            keywords: "停售 停賣 開賣 隱藏 關閉",
            testing: true,
            steps: [
                pickProduct(),
                { target: "label[for=RemovedFromShelves]", text: "藍色是上架，灰色是下架，點一下切換。" },
                publish()
            ]
        },
        {
            id: "product-add",
            icon: "add_box",
            title: "新增商品",
            description: "建立一個新的商品",
            keywords: "上新品 增加 建立 新產品",
            testing: true,
            steps: [
                {
                    target: function () {
                        var icon = guide.find("#devProdListGrid .dx-toolbar .dx-icon-plus");
                        return icon && icon.closest(".dx-button");
                    },
                    text: "按「新增商品」。",
                    until: function () { return editorReady() && window.location.hash === "#0"; },
                    missing: "請先回到商品列表。"
                },
                { target: "#InputName", text: "輸入商品名稱。", focus: true },
                { target: "#InputIntroduction", text: "輸入商品簡介。", focus: true }
            ].concat(addImage(), editPrice(), [
                specStep(".spec_list .input_stock_number", {
                    target: function () {
                        return specEditorOpen()
                            ? ".spec-compact-editor.show .input_stock_number"
                            : specTarget(".input_stock_number")();
                    },
                    text: "輸入可以賣的數量。",
                    focus: true,
                    skip: function () { return checked("#NoStockManagement"); }
                }),
                closeSpecEditor(),
                { target: "#ProductForm .date.input-group", text: "勾「永久上架」，或選上架期間。" },
                {
                    target: "label[for=RemovedFromShelves]",
                    text: "點一下，變成藍色就是上架。",
                    until: function () { return checked("#RemovedFromShelves"); }
                },
                {
                    target: "label[for=Visible]",
                    text: "點一下，變成藍色就會顯示。",
                    until: function () { return checked("#Visible"); }
                },
                publish()
            ])
        },
        {
            id: "product-text",
            icon: "edit",
            title: "改名稱或簡介",
            description: "修改商品的名稱與說明文字",
            keywords: "標題 說明 文字 描述 介紹",
            testing: true,
            steps: [
                pickProduct(),
                { target: "#InputName", text: "修改商品名稱。", focus: true },
                { target: "#InputIntroduction", text: "修改商品簡介。", focus: true },
                { target: "#InputIllustrate", text: "修改詳細說明，可以不填。", focus: true },
                publish()
            ]
        },
        {
            id: "product-image",
            icon: "image",
            title: "換商品圖片",
            description: "新增或刪除商品照片",
            keywords: "照片 相片 換圖 主圖 輪播",
            testing: true,
            steps: [pickProduct()].concat(
                addImage(),
                { target: "#ProdMedia > ul", text: "不要的圖片按垃圾桶。" },
                publish())
        },
        {
            id: "product-content",
            icon: "article",
            title: "改商品內文",
            description: "修改商品頁的圖文介紹",
            keywords: "文章 內容 介紹 文字 排版 編輯器 進階編輯",
            testing: true,
            desktopOnly: true,
            steps: [
                pickProduct(),
                {
                    target: "#ProductContent .btn_to_canvas",
                    text: "按「進階編輯」。",
                    until: function () { return shown("#ProductCanvas .gjs-cv-canvas"); }
                },
                { target: "#ProductCanvas .gjs-cv-canvas", text: "點兩下文字就能修改。" },
                {
                    target: function () {
                        var icon = guide.find("#ProductCanvas .fa-cloud-arrow-up");
                        return icon && icon.closest(".gjs-pn-btn");
                    },
                    text: "按這裡發布。",
                    click: true
                }
            ]
        },
        {
            id: "product-tag",
            icon: "label",
            title: "設定標籤",
            description: "讓商品出現在對應的分類",
            keywords: "分類 類別 品牌 目錄",
            testing: true,
            steps: [pickProduct()].concat(
                pickInModal("#InputTag", "#TagModal", ".btn_tag_save", "點「標籤」。", "勾選要用的標籤。"),
                publish())
        },
        {
            id: "product-techcert",
            icon: "workspace_premium",
            title: "加上技術證照",
            description: "顯示商品的認證或技術資料",
            keywords: "證書 認證 技術文件 檢驗",
            testing: true,
            steps: [pickProduct()].concat(
                pickInModal("#InputTechCert", "#TechCertModal", ".btn_techcert_save", "點「技術證照」。", "勾選要顯示的證照。"),
                publish())
        }
    ]);
})(window.CokerPageGuide);
