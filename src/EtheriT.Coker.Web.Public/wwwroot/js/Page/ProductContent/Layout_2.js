(function ($) {
    'use strict';

    const M = window.ProductContentModule;
    const NO_IMAGE_SRC = '/images/noImg.jpg';

    if (!M) {
        console.error('Layout_2: ProductContentModule 未載入，請確認 ProductContent.min.js 在本檔之前載入。');
        return;
    }

    const normalizeNullableInt = M.normalizeNullableInt;
    const normalizeNullableMoney = M.normalizeNullableMoney;
    const clampQuantity = M.clampQuantity;
    const isStockAvailable = M.isStockAvailable;
    const readMinQty = M.readMinQty;
    const isLoggedIn = M.isLoggedIn;
    const runBuyGuard = M.runBuyGuard;
    const submitCart = M.submitCart;
    const formatNumber = M.formatNumber;
    const formatMoney = M.formatMoney;
    const formatMoneyHtml = M.formatMoneyHtml;
    const escapeHtml = M.escapeHtml;
    const specName = M.specName;
    const specImageItems = M.specImageItems;

    // 沿用版型一的語系設定；額外保留舊 key（MarketPrice / ProdEmpty）的查詢，
    // 維持版型二原本「新 key 查不到就退回舊 key」的行為。
    const TEXT_OPTIONS = {
        texts: M.DEFAULT_TEXTS,
        i18n: function (key, fallback) {
            const legacyKeys = { marketPrice: 'MarketPrice', prodEmpty: 'ProdEmpty' };
            const legacyKey = legacyKeys[key];

            if (legacyKey && window.L && typeof window.L.get === 'function') {
                const value = window.L.get(key) || window.L.get(legacyKey);
                if (value) return value;
            }

            return M.defaultI18n(key, fallback);
        }
    };

    const COPY_FEEDBACK_MS = 1200;

    // 保存最近一次 render 的情境，供加購成功後重繪單列使用
    let renderContext = {
        vis: { showPrice: false, showBuy: false },
        noStockManagement: false,
        state: null,
        productTitle: '',
        gallerySpecs: [],
        gallerySpecIndexById: {}
    };

    let specSwiper = null;

    function t(key, fallback) {
        return M.resolveText(TEXT_OPTIONS, key, fallback);
    }

    function readState() {
        const s = window.ProductBuyState || {};
        return {
            storeBuyState: s.storeBuyState || '',
            isLogin: s.isLogin === true,
            loginEnable: s.loginEnable === true,
            shoppingEnable: s.shoppingEnable === true,
            hasShoppingCar: s.hasShoppingCar === true
        };
    }

    function resolveVisibility(state, product) {
        let showPrice = false;
        let showBuy = false;

        switch (state.storeBuyState) {
            case 'Pay':
                showPrice = true; showBuy = true; break;
            case 'menberPay':
                showPrice = state.isLogin; showBuy = state.isLogin; break;
            case 'noPay':
                showPrice = true; showBuy = false; break;
            case 'noPayNoShow':
                showPrice = false; showBuy = false; break;
            default:
                showPrice = false; showBuy = false; break;
        }

        showBuy = showBuy && state.shoppingEnable && state.hasShoppingCar;

        // 與版型一一致：狀態 2（停售）不開放購買
        if (product && normalizeNullableInt(product.status) === 2) {
            showBuy = false;
        }

        return { showPrice, showBuy };
    }

    // 顯示順序：非會員價（原價）在上，會員價在下。
    // 後端回傳是「目前角色的方案在前」，與畫面要的順序相反，這裡重排。
    // 同群組內維持後端原順序（現金價先於紅利價），用穩定排序不打亂。
    function sortPlans(prices) {
        const isGuestPrice = price => normalizeNullableInt(price.fK_RId ?? price.roleId) <= 1;

        return prices.slice().sort((a, b) => (isGuestPrice(a) ? 0 : 1) - (isGuestPrice(b) ? 0 : 1));
    }

    // 一個規格可能有多筆價格方案（非會員價 / 會員價 / 紅利價…），全部都要顯示。
    // 沒有 prices 時（例如時價規格）退回一筆假方案，讓版面仍有一列可畫。
    function getPlans(stock) {
        const prices = Array.isArray(stock.prices) ? stock.prices : [];
        if (prices.length > 0) return sortPlans(prices);

        return [{ id: 0, price: stock.price, bonus: 0 }];
    }

    // 已登入且紅利不足 → 該方案不可買（其他方案不受影響）。
    // 未登入的紅利方案不在這裡擋，交給 runBuyGuard 提示登入。
    function isBonusLack(price, state) {
        const bonus = normalizeNullableInt(price && price.bonus);
        if (bonus <= 0) return false;
        if (!isLoggedIn(state && state.isLogin)) return false;

        return normalizeNullableInt(window.totalBonus) < bonus;
    }

    // 建議售價是規格層級的值，整個規格只印一次。
    // 任何一列售價等於它就不印，避免「建議售價 $980 ／ 售價 $980」。
    function buildSuggestText(stock, plans) {
        if (stock.timePrice) return '';

        const suggest = normalizeNullableMoney(stock.suggestPrice);
        if (suggest <= 0) return '';
        if (plans.some(p => normalizeNullableMoney(p.price) === suggest)) return '';

        return formatMoneyHtml(suggest);
    }

    // 版型二的紅利文字不帶冒號。
    // 共用的 M.formatPriceText 版型一仍在用，不動它，這裡自己格式化。
    // 回傳 HTML（貨幣符號已拆成 span），注入時必須用 .html()
    function formatPlanPriceText(price, bonus) {
        const money = normalizeNullableMoney(price);
        const bonusValue = normalizeNullableInt(bonus);
        const bonusLabel = escapeHtml(local.Bonus);

        if (bonusValue <= 0) return formatMoneyHtml(money);
        if (money === 0) return bonusLabel + ' ' + formatNumber(bonusValue);

        return formatMoneyHtml(money) + ' + ' + bonusLabel + ' ' + formatNumber(bonusValue);
    }

    function resolveNoImageSrc() {
        const fallback = $("meta[property='og:image']").attr('content') ||
                         $('.logo-img').attr('src') ||
                         $("link[rel='icon']").attr('href');

        return fallback && fallback.trim() !== '' ? fallback : NO_IMAGE_SRC;
    }

    function buyGuardPassed(price, state) {
        return runBuyGuard({
            t: t,
            bonus: price ? price.bonus : 0,
            totalBonus: window.totalBonus,
            isLoginFallback: state.isLogin
        });
    }

    function buildCartPayload(stock, price, qty) {
        return M.createCartPayload(window.PageId, {
            priceId: price ? price.id : 0,
            s1id: stock.fK_S1id ?? stock.s1id,
            s2id: stock.fK_S2id ?? stock.s2id,
            quantity: qty
        });
    }

    function submitAddToCart($btn, stock, price, qty) {
        const $card = $btn.closest('.spec-card');
        let payload = buildCartPayload(stock, price, qty);
        if (window.ProductAddOnPurchase && typeof window.ProductAddOnPurchase.applyToPayload === 'function') {
            payload = window.ProductAddOnPurchase.applyToPayload(payload, qty);
        }

        $btn.prop('disabled', true);

        submitCart({
            t: t,
            payload: payload,
            onSuccess: function () {
                if (window.productContentPage && typeof window.productContentPage.load === 'function') {
                    window.productContentPage.load();
                }
                if (window.ProductAddOnPurchase?.refreshCart) window.ProductAddOnPurchase.refreshCart();
            },
            onAlways: function () { $btn.prop('disabled', false); }
        });
    }

    function bindCopyName($container) {
        $container.on('click', '.copy_btn', function () {
            const $btn = $(this);
            const text = $btn.attr('data-copy');
            if (!text)
                return;

            if (!navigator.clipboard || !window.isSecureContext) {
                Coker.sweet.error(local.Error, local.ErrorCopyNotSupported, null, true);
                return;
            }

            navigator.clipboard.writeText(text)
                .then(function () {
                    const $icon = $btn.find('.copy-icon');
                    $icon.text('check');
                    setTimeout(function () { $icon.text('content_copy'); }, COPY_FEEDBACK_MS);
                    Coker.sweet.success(local.CopySuccess, null, false);
                })
                .catch(function () {
                    Coker.sweet.error(local.Error, local.CopyFailed, null, true);
                });
        });
    }

    function bindAddToCart($container, state) {
        $container.on('click', '.btn_spec_add', function () {
            const $btn = $(this);
            const $plan = $btn.closest('.spec-plan');
            const $card = $btn.closest('.spec-card');
            const stock = $card.data('stock');
            const price = $plan.data('price');
            if (!stock) return;
            if (!buyGuardPassed(price, state)) return;

            const $qty = $plan.find('.spec-qty-input');
            const qty = clampQuantity(stock, $qty.val(), $card.data('noStockManagement') === true);
            $qty.val(qty);

            submitAddToCart($btn, stock, price, qty);
        });
    }

    function buildPlanRow(stock, price, options) {
        const $plan = $('<div class="spec-plan"></div>').data('price', price);
        const bonusLack = isBonusLack(price, options.state);

        const $priceCell = $('<div class="spec-plan-price"></div>')
            .append(stock.timePrice
                ? $('<span class="spec-price"></span>').text(local.MarketPrice)
                : $('<span class="spec-price"></span>').html(formatPlanPriceText(price.price, price.bonus))
            );

        if (bonusLack) {
            $priceCell.append($('<span class="spec-plan-badge"></span>').text(local.BonusInsufficient));
        }

        $plan.append($priceCell);

        if (!options.showBuy) return $plan;

        // 售完 / 時價是整個規格的狀態，只在第一列標一次，其餘列只留價格
        if (!options.stockBuyable) {
            if (!options.isFirst) return $plan;

            $plan.append($('<div class="emptyProd"></div>').text(stock.timePrice ? '-' : local.ProdEmpty));
            $plan.append($('<button type="button" class="btn_spec_add bg-secondary" disabled></button>').text(local.AddtoCart));

            return $plan;
        }

        if (bonusLack) {
            // 佔位，讓按鈕仍落在第三欄，跨列不歪
            $plan.append('<div class="spec-qty-placeholder"></div>');
        } else {
            const minQty = readMinQty(stock);
            const stockCount = normalizeNullableInt(stock.stock);
            const maxAttr = options.noStockManagement
                ? ''
                : ' max="' + (stockCount - (stockCount % minQty)) + '"';

            $plan.append($(
                '<div class="spec-qty">' +
                '<button type="button" class="spec-qty-minus">−</button>' +
                '<input type="number" class="spec-qty-input" value="' + minQty + '" min="' + minQty + '" step="' + minQty + '"' + maxAttr + ' />' +
                '<button type="button" class="spec-qty-plus">+</button>' +
                '</div>'
            ));
        }

        const $btn = $('<button type="button" class="btn_spec_add"></button>').text(local.AddtoCart);
        if (bonusLack) $btn.addClass('bg-secondary').prop('disabled', true);
        $plan.append($btn);

        return $plan;
    }

    function buildActions(stock, vis, noStockManagement, state) {
        const $actions = $('<div class="spec-actions"></div>');
        if (!vis.showPrice) return $actions;   // noPayNoShow：價格與購買都不顯示

        const plans = getPlans(stock);
        const suggestText = buildSuggestText(stock, plans);

        if (suggestText) {
            $actions.append(
                $('<div class="spec-suggest"></div>')
                    // 劃線由 CSS 的 .spec-suggest-value .money 背景漸層繪製
                    .append($('<span class="spec-suggest-value"></span>').html(suggestText))
            );
        }

        const stockBuyable = !stock.timePrice && isStockAvailable(stock, noStockManagement);

        plans.forEach((price, index) => {
            $actions.append(buildPlanRow(stock, price, {
                showBuy: vis.showBuy,
                stockBuyable: stockBuyable,
                noStockManagement: noStockManagement,
                state: state,
                isFirst: index === 0
            }));
        });

        if (!vis.showBuy) $actions.addClass('spec-actions-no-buy');

        return $actions;
    }

    function buildRow(stock, vis, noStockManagement, state, productTitle) {
        const $card = $('<div class="spec-card"></div>')
            .attr('data-stock-id', stock.id)
            .data('stock', stock)
            .data('noStockManagement', !!noStockManagement);

        const name = specName(stock);
        const imgItems = specImageItems(stock);
        const altParts = [productTitle, name].filter(Boolean);
        const hasImage = imgItems.length > 0;

        // 有圖沒圖都是同一顆可點的縮圖，差別只有 src 與 .spec-thumb-empty 的樣式
        const $thumb = $('<img class="spec-thumb" />')
            .toggleClass('spec-thumb-empty', !hasImage)
            .attr('src', hasImage ? imgItems[0].link[0] : resolveNoImageSrc())
            .attr('alt', imgItems[0]?.alt || altParts.join(' - '))
            // 燈箱以規格為單位切換，這裡記的是該規格在燈箱裡的位置
            .data('specIndex', renderContext.gallerySpecIndexById[stock.id] ?? -1);
        // 圖片 404 時回報死圖並換成 noImg（與目錄一致）
        if (typeof $thumb.imgCheck === 'function') $thumb.imgCheck();
        $card.append($thumb);

        const $body = $('<div class="spec-body"></div>');
        // 不用 Bootstrap 的 .text-primary：它帶 !important，而頁面編輯器存的自訂 CSS
        // （_Layout 最後注入的 #frameCss）會重新定義 primary 色系，讓這裡跟著變色。
        // 顏色改由 Layout_2.css 的 .spec-name 指定。
        $body.append(name
            ? $('<button type="button" class="spec-name copy_btn">')
                .attr('data-copy', name)
                .text(name)
                .append('<span class="material-symbols-outlined copy-icon">content_copy</span>') : $('<div class="spec-name"></div>'));

        // 描述固定佔一格（即使空的），否則沒描述的規格會整列往左位移
        $body.append($('<div class="spec-desc"></div>').html(stock.specDescription || ''));
        $card.append($body);

        const $actions = buildActions(stock, vis, noStockManagement, state);
        if ($actions.children().length) $card.append($actions);

        return $card;
    }

    function requestedStockId() {
        const value = new URLSearchParams(window.location.search).get('psid');
        const stockId = normalizeNullableInt(value, 0);
        return stockId > 0 ? stockId : null;
    }

    function activateStockCard($container, $card, updateUrl) {
        if (!$card || !$card.length) return;

        $container.find('.spec-card')
            .removeClass('is-selected')
            .removeAttr('aria-current');
        $card.addClass('is-selected').attr('aria-current', 'true');

        if (updateUrl && window.productContentPage && typeof window.productContentPage.setVariantUrl === 'function') {
            window.productContentPage.setVariantUrl($card.attr('data-stock-id'));
        }
    }

    function applyRequestedStock($container) {
        const stockId = requestedStockId();
        if (!stockId) return;

        const $card = $container.find(`.spec-card[data-stock-id="${stockId}"]`).first();
        if (!$card.length) return;

        activateStockCard($container, $card, false);
        window.requestAnimationFrame(() => {
            $card.get(0)?.scrollIntoView({ block: 'center', behavior: 'auto' });
        });
    }

    function bindVariantSelection($container) {
        $container.on('click focusin', '.spec-card', function () {
            activateStockCard($container, $(this), true);
        });
    }

    function stepQuantity($btn, direction) {
        const $input = $btn.siblings('.spec-qty-input');
        const $card = $btn.closest('.spec-card');
        const stock = $card.data('stock');
        const step = readMinQty(stock);
        const current = normalizeNullableInt($input.val(), step);

        const quantity = clampQuantity(stock, current + direction * step, $card.data('noStockManagement') === true);
        $input.val(quantity);
        if (window.ProductAddOnPurchase) window.ProductAddOnPurchase.updateQuantity(quantity);
    }

    function bindQtyStepper($container) {
        $container.on('click', '.spec-qty-minus', function () {
            stepQuantity($(this), -1);
        });

        $container.on('click', '.spec-qty-plus', function () {
            stepQuantity($(this), 1);
        });

        $container.on('change', '.spec-qty-input', function () {
            const $input = $(this);
            const $card = $input.closest('.spec-card');

            const quantity = clampQuantity($card.data('stock'), $input.val(), $card.data('noStockManagement') === true);
            $input.val(quantity);
            if (window.ProductAddOnPurchase) window.ProductAddOnPurchase.updateQuantity(quantity);
        });
    }

    // 燈箱只顯示價格，不放數量與加入購物車（那些留在規格列表操作）。
    // 計價邏輯與列表共用同一組函式，售價規則不會兩邊分岔。
    function buildSpecPriceBlock(stock) {
        const $box = $('<div class="spec-media-price"></div>');
        const vis = renderContext.vis;

        if (!vis.showPrice) return $box;          // noPayNoShow：價格不顯示

        const plans = getPlans(stock);
        const suggestText = buildSuggestText(stock, plans);

        if (suggestText) {
            // 劃線由 CSS 的 .spec-media-suggest .money 背景漸層繪製
            $box.append($('<div class="spec-media-suggest"></div>').html(suggestText));
        }

        plans.forEach(price => {
            const $row = $('<div class="spec-media-plan"></div>')
                .append(stock.timePrice
                    ? $('<span class="spec-price"></span>').text(local.MarketPrice)
                    : $('<span class="spec-price"></span>').html(formatPlanPriceText(price.price, price.bonus))
                );

            if (isBonusLack(price, renderContext.state)) {
                $row.append($('<span class="spec-plan-badge"></span>').text(local.BonusInsufficient));
            }

            $box.append($row);
        });

        // 售完標示與列表一致，只在開放購買時才有意義
        if (vis.showBuy && !stock.timePrice && !isStockAvailable(stock, renderContext.noStockManagement)) {
            $box.append($('<div class="spec-media-empty"></div>').text(local.ProdEmpty));
        }

        return $box;
    }

    function fillSpecSlides() {
        const template = $('#Template_Spec_Media_Slide').html();
        const $wrapper = $('#SpecSwiper > .swiper-wrapper').empty();

        renderContext.gallerySpecs.forEach(spec => {
            const $slide = $(template);
            const name = specName(spec.stock);

            $slide.find('.spec-media-preview').attr('src', spec.items[0].link[0]);
            // 與列表的名稱一樣可複製，data-copy 由 bindCopyName 讀取
            const $mediaName = $slide.find('.spec-media-name');
            if (name) {
                $mediaName.attr('data-copy', name).find('.spec-media-name-text').text(name);
            } else {
                // 沒設定規格名稱：換成不可點的空佔位（不掛 copy_btn，事件委派就不會命中），
                // 但保留原本的行高與下邊距，描述與價格才不會整塊往上移
                $mediaName.replaceWith('<div class="spec-media-name spec-media-name-empty"></div>');
            }
            $slide.find('.spec-media-price').replaceWith(buildSpecPriceBlock(spec.stock));
            // 與列表的 .spec-desc 一致，描述是後端已清洗的 HTML
            $slide.find('.spec-media-desc').html(spec.stock.specDescription || '');
            $wrapper.append($slide);
        });
    }

    // 媒體舞台全站只有一組（#Pro_Image 等 id 寫死），用搬家的方式掛到目前這張 slide。
    // media-viewer 每次都用全域 id 重抓節點、事件也委派在 modal 上，所以搬移不影響任何功能。
    function mountStage(viewer, specIndex) {
        const spec = renderContext.gallerySpecs[specIndex];
        if (!spec) return;

        const $modal = $('#ProDisplayModal');
        const $slides = $modal.find('.spec-media-slide').removeClass('is-stage-host');

        $slides.eq(specIndex)
            .addClass('is-stage-host')
            .find('.spec-media-figure')
            .append($modal.find('.spec-media-stage'));

        viewer.setItems(spec.items);   // 只放這個規格自己的圖，dots 一併重畫
        viewer.showByIndex(0);
    }

    // 關閉前一定要把舞台搬回 .modal-content，否則商品主圖的燈箱會找不到位置
    function restoreStage() {
        const $modal = $('#ProDisplayModal');
        $modal.find('.spec-media-stage').insertAfter($modal.find('.btn-tool.prev-btn'));
        $modal.find('.spec-media-slide').removeClass('is-stage-host');
    }

    function openSpecGallery(specIndex) {
        const page = window.productContentPage;
        const viewer = page && page.mediaViewer;
        if (!viewer || typeof bootstrap === 'undefined' || typeof Swiper === 'undefined') return;
        if (!renderContext.gallerySpecs[specIndex]) return;

        const original = viewer.items;                    // 先快照商品圖
        const $modal = $('#ProDisplayModal').addClass('has-spec-info');

        fillSpecSlides();
        viewer.setAutoFitModal(false);                    // 固定尺寸，不隨每張圖的比例縮放

        // 規格模式下，燈箱的左右大箭頭改成換規格；圖片切換交給 dots 與滑動
        viewer.navigateHandler = function (step) {
            if (!specSwiper) return false;

            if (step > 0) specSwiper.slideNext();
            else specSwiper.slidePrev();

            return true;
        };

        // swiper 在還沒顯示的 modal 裡量到的寬度是 0，必須等 shown 之後才建立
        $modal.one('shown.bs.modal', function () {
            specSwiper = new Swiper('#SpecSwiper', {
                a11y: true,
                initialSlide: specIndex,
                rewind: true,
                spaceBetween: 24,
                observer: true,
                observeParents: true,
                // 在圖片上拖曳是「換圖 / 轉 360」，不是換規格
                noSwipingClass: 'spec-media-stage',
                on: {
                    // 滑動途中舞台跟著舊 slide 移出、新 slide 用靜態預覽圖頂著，
                    // 轉場結束才把舞台搬進來，中途不會有空白
                    slideChangeTransitionEnd: sw => mountStage(viewer, sw.activeIndex)
                }
            });

            mountStage(viewer, specIndex);
        });

        $modal.one('hidden.bs.modal', function () {
            restoreStage();
            if (specSwiper) {
                specSwiper.destroy(true, true);
                specSwiper = null;
            }
            viewer.navigateHandler = null;
            viewer.setAutoFitModal(true);
            $modal.removeClass('has-spec-info');
            viewer.setItems(original);                    // 關閉後還原商品圖
        });

        bootstrap.Modal.getOrCreateInstance($modal.get(0)).show();
    }

    function bindSpecGallery($container) {
        $container.on('click', '.spec-thumb', function () {
            const index = normalizeNullableInt($(this).data('specIndex'), -1);
            if (index >= 0) openSpecGallery(index);
        });
    }

    function hasRealProductImage(result) {
        const imgs = result && Array.isArray(result.img_Medium) ? result.img_Medium : [];
        return imgs.some(img =>
            Array.isArray(img.link) && img.link[0] && img.link[0] !== NO_IMAGE_SRC
        );
    }

    function applyImageLayout(result) {
        const $image = $('#Product > .image');
        const $content = $('#Product > .content');

        if (hasRealProductImage(result)) {
            $image.removeClass('d-none');
            $content.removeClass('col-12').addClass('col-md-6 col-sm-12');
            return;
        }

        $image.addClass('d-none');
        $content.removeClass('col-md-6 col-sm-12').addClass('col-12');
    }
    // 每個規格都會進燈箱，陣列順序就是 swiper 的 slide 順序。
    // 沒圖的規格補一張佔位圖當唯一一張，讓它跟有圖的規格走完全相同的流程。
    function buildGallerySpecs(stocks, productTitle) {
        const specs = [];
        const indexById = {};

        stocks.forEach(stock => {
            const name = specName(stock);
            const altParts = [productTitle, name].filter(Boolean);
            const items = specImageItems(stock).map((item, index) => ({
                ...item,
                alt: item.alt || `${altParts.join(' - ')}${index > 0 ? ` - ${index + 1}` : ''}`
            }));

            // media-viewer 只認 fileType / link[0] / alt；fileType 1 會走一般圖片分支
            //（2=360、3=影片、4=外嵌影片），所以合成一筆就能當正常圖片播。
            if (!items.length) {
                items.push({
                    id: 0,
                    fileType: 1,
                    link: [resolveNoImageSrc()],
                    name: '',
                    alt: altParts.join(' - ')
                });
            }

            indexById[stock.id] = specs.length;
            specs.push({ stock: stock, items: items });
        });

        return { specs: specs, indexById: indexById };
    }

    function render($container, result, state) {
        const stocks = result && Array.isArray(result.stocks) ? result.stocks : [];
        const productTitle = result && result.title ? result.title : '';
        const gallery = buildGallerySpecs(stocks, productTitle);

        renderContext = {
            vis: resolveVisibility(state, result),
            noStockManagement: !!(result && result.noStockManagement),
            state: state,
            productTitle: productTitle,
            gallerySpecs: gallery.specs,
            gallerySpecIndexById: gallery.indexById
        };

        $container.empty();
        stocks.forEach(stock => $container.append(
            buildRow(
                stock,
                renderContext.vis,
                renderContext.noStockManagement,
                renderContext.state,
                renderContext.productTitle)
        ));
    }

    function refreshRow($card) {
        const stock = $card.data('stock');
        if (!stock) return;

        $card.replaceWith(buildRow(
            stock,
            renderContext.vis,
            renderContext.noStockManagement,
            renderContext.state,
            renderContext.productTitle));
    }

    function createLayout2(controller) {
        const specList = () => $('.spec-list');

        function bindEvents() {
            const $container = specList();
            if ($container.length === 0)
                return;

            const state = readState();
            bindQtyStepper($container);
            bindSpecGallery($container);
            bindAddToCart($container, state);
            bindCopyName($container);
            bindCopyName($('#ProDisplayModal'));
            bindVariantSelection($container);
        }

        function renderSelectionArea() {
            const $container = specList();
            const result = controller.state.product;
            if ($container.length === 0 || !result)
                return;
            render($container, result, readState());
            applyRequestedStock($container);
            applyImageLayout(result);
        }

        return { bindEvents, renderSelectionArea };
    }

    M.registerLayout(createLayout2);

})(window.jQuery);
