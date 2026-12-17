(function (w) {
    "use strict";

    var Coker = (w.Coker = w.Coker || {});

    Coker.extend({
        Product: {

            /** 取得會員瀏覽紀錄商品列表 */
            GetHistoryDisplay: function (page) {
                return Coker.api.get("/api/Product/GetHistoryDisplay/", {
                    page: page
                });
            },

            /** 取得商品頁推薦商品 */
            GetRecommendations:function(id, count){
                return Coker.api.get("/api/Product/GetRecommendations", {
                    id: id,
                    count: count
                });
            },

            /** 取得購物車推薦商品 */
            GetCartRecommendations: function (count) {
                return Coker.api.get("/api/Product/GetCartRecommendations", {
                    count: count
                });
            }

        }
    });

})(window);