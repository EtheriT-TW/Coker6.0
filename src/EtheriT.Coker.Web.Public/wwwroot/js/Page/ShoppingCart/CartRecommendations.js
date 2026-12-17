(function (w, $) {
    "use strict";

    if (!$) return;

    var ROOT_SELECTOR = "#CartRecommendations";

    // 購物車步驟用 Swiper autoHeight，推薦區顯示／隱藏後要重算 Step1 高度，否則下方會被裁掉
    function refreshStepHeight() {
        var state = w.ShoppingCart && w.ShoppingCart.State;
        var swiper = state && state.buy_step_swiper;
        if (swiper && typeof swiper.updateAutoHeight === "function") {
            swiper.updateAutoHeight(0);
        }
    }

    function load() {
        var $root = $(ROOT_SELECTOR);
        var shared = w.ProductRecommendations;

        // 後台關閉推薦時頁面沒有容器
        if (!$root.length) return;
        if (!shared || typeof shared.render !== "function") return;
        if (!w.Coker || !w.Coker.Product || typeof w.Coker.Product.GetCartRecommendations !== "function") return;

        w.Coker.Product.GetCartRecommendations(shared.COUNT)
            .done(function (result) {
                shared.render($root, result && Array.isArray(result.items) ? result.items : []);
                refreshStepHeight();
            })
            .fail(function () {
                shared.render($root, []);
                refreshStepHeight();
            });
    }

    $(load);
})(window, window.jQuery);
