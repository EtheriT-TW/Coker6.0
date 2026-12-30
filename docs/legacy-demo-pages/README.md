# 舊前台展示頁（僅供參考）

2026-12-30 從 src/EtheriT.Coker.Web.Public 移出，不再發布。
原本網址 /{org}/ProductDemo、Favorites、Catalog、ExhibitionCenter、Terms、ColumnarSearch 會套用這些寫死的展示版型（假商品、假連結），
造成 SEO 掃描出 404 與失效圖片。現在這些網址：網站有建同名選單頁就照一般頁面顯示，沒建則 404。

- Views/：原 Views/Page/*.cshtml
- js/：原 wwwroot/js/Page/（Product.js 只有 ProductDemo 使用）
- css/：原 wwwroot/css/Page/

ColumnarSearch 使用的 Search.js／Search.css 仍在 Public（/DemoSearch 還在用），沒有搬。
