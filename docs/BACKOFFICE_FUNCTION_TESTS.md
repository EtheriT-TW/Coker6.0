## 2026-12-31 還原畫布歷程找不到舊內容

歷程只記錄在編輯器按過的儲存與發布，沒有紀錄的頁面第一次儲存就會蓋掉舊內容。畫布的儲存與發布 API 加上 KeepCanvasOriginal：這一頁還沒有歷程時，先把目前的內容寫入 AuditLogs（CustomData 為 CanvasOriginal），失敗不影響儲存。歷程另列「目前網站上的版本」（元件沒有草稿，不列）。AuditLogs 的每日清除改為每一頁保留最後 5 筆成功的畫布紀錄（DatabaseRetention:CanvasHistoryKeepPerPage，0 為不保留）；讀取保留清單失敗時整次不刪除。沒有更早的紀錄或搜尋不到時直接說明。技術證照的歷程原本漏列發布，一併修正。

新增人工規格 Page.Index.canvas-history-browser，更新編輯器「改錯了，想復原」教學。後端以替代的資料庫在專案外編譯、試跑，SQL 只檢查語法，未在 SQL Server 執行；專案本身未編譯，未在真實頁面測試。需重新編譯 MVC 與產生 bundle。無 schema 或 Migration 變更。

## 2026-12-31 編輯頁的「?」教學與請 AI 協助排版

有引導模式權限時，畫布工具列最右側多一個「?」，點開是編輯器的教學清單，各頁畫布共用（js/PageGuide/CanvasGuide.js），電子報除外。js/Grapes/index.js 建立編輯器後以 coker:canvas-ready 事件通知。

第一次進入時詢問要不要教學，結果依帳號存在新的資料表 UserGuideRecords（Application/Guides、api/GuideRecord），不分網站：走完為學過，下次再提醒與中途離開在 24 小時後再問，不需要提醒就不再問。讀不到紀錄時不詢問，不影響編輯。

「請 AI 協助排版」產生一段話供複製，內含需求、排版規則與目前的原始碼，由使用者自己貼給 ChatGPT、Claude、Gemini 或其他 AI，系統不連線到任何 AI。再引導把原始碼貼到「匯入原始碼」。

AGENTS.md 新增規則：修改已有教學的功能時，教學要一起更新。

新增人工規格 Page.Index.canvas-guide-browser。以實際的編輯器模組搭配假 API 在專案外的瀏覽器試跑，後端以替代的資料庫在專案外編譯、試跑；專案本身未編譯，未在真實頁面與 SQL Server 測試。需重新啟動 npm run create-bundles 並重新編譯 MVC。需要新的 Migration，只新增一張表與索引，不改既有資料；請先更新資料庫再執行新版程式：

```powershell
Add-Migration AddUserGuideRecords -Project EtheriT.Coker.Migrations -StartupProject EtheriT.Coker.Migrations -Context CokerDbContext
Update-Database -Project EtheriT.Coker.Migrations -StartupProject EtheriT.Coker.Migrations -Context CokerDbContext
```

## 2026-12-31 引導模式權限與商品頁「?」教學

「系統管理」新增「引導模式」權限（PageName GuideMode，只有執行權限），預設關閉，要先在網站權限開啟，再給角色。關閉時不載入任何教學檔案，畫面與原本相同。

有教學的頁面在右上角顯示「?」，點開是教學清單（圖示、標題、說明與搜尋，keywords 是搜尋用的其他說法），選一個後用遮罩只亮出要操作的地方，由使用者直接操作原本的畫面，不使用 AI。共用程式在 js/PageGuide/PageGuide.js；各頁教學放在 js/PageGuide/Pages/{Controller}-{Action}.js，新增頁面只要加這個檔案。標示 testing 的教學只有系統人員看得到，測試完成後移除標示即開放。

第一頁是商品列表，共 8 個教學，目前都是測試中。改商品內文要用畫布，手機只顯示「請用電腦操作」。

新增人工規格 PowerManagement.Index.guide-mode、ProductManagement.ProductList.page-guide-browser。以模擬的商品畫面在專案外的瀏覽器試跑過 360、820、1366 寬度；專案本身未編譯、未產生 bundle、未在真實頁面測試。需執行 npm run create-bundles 並重新編譯 MVC。無 schema 或 Migration 變更。

## 2026-12-30 畫布整塊內容轉成連結

卡片等一般區塊可在右側設定按「整塊轉成連結」（packages/EtheriT.Coker.GrapesJS/src/plugins/link/blockLinkPlugin.js）。做法是在區塊最後放一個蓋住整塊的連結，不改區塊的標籤、原有 class 與排版；區塊裡原有的連結與按鈕仍可個別點選。前台樣式在 Shared/css/BlockLink.css，已加入 shared.min.css。輪播、目錄、表格等有自己點擊行為的元件不提供，電子報也不提供。

新增人工規格 Page.Index.block-link-browser。以實際模組在專案外的隔離瀏覽器試跑；專案本身未重建模組、未產生 bundle、未在真實頁面測試。無 schema 或 Migration 變更。

## 2026-12-30 畫布原始碼搜尋

「匯入原始碼」視窗的標題列右側加上搜尋（Ctrl+F、上一個、下一個），開啟時跳到畫布上選取的區塊並標示範圍。編輯器只畫出看得到的幾行，瀏覽器內建搜尋找不到其餘內容。程式在 packages/EtheriT.Coker.GrapesJS 的 plugins/sourceSearch/sourceSearchPlugin.js 與 styles/sourceSearch.css，電子報的匯入視窗也適用。新增人工案例 Page.Index.canvas-source-search-browser；需執行 npm run build:mvc 後才會生效。

## 2026-12-29 我的表格（多頁共用）

新增資料表 SharedTables，同一個表格可以放在多個頁面。頁面只存 `<div data-coker-block="table" data-coker-table="Key">`，前台輸出時由 PreparedHtmlContent 填入已發布的內容，商品頁沿用的父選單由 CokerSafeInheritedContentTagHelper 填入。表格內容列入頁面產物的版本，發布後不必重新發布頁面。沒有引用的頁面不查詢資料庫，產物也不變。表格的樣式變數只接受 --ct- 開頭的顏色、數字與單字，輸出成帶 nonce 的 style。

後台：Application/SharedTables 的 SharedTableAppService（清單、草稿、發布、改名、刪除、使用位置）與 api/SharedTable。第一次存入只填名稱，直接是發布過的狀態；存好後原頁面的表格馬上共用這一份，頁面還沒儲存時由畫布補上使用位置；點兩下時先用畫布已載入的內容開啟編輯視窗，最新內容與使用位置在背景讀取；畫布不加說明區塊，名稱與狀態顯示在選取框的標籤，選取框以表格的實際寬度為準；套用、放入後在畫面下方提醒還要儲存頁面，編輯視窗的「換成我的表格」可以改選已有的表格；之後在畫布修改只有「完成」，表格跟著畫布的儲存、發布按鈕一起存草稿或發布（grapesjs-Coker6.js 的 withSharedTables），以 co.sweet.progress 的等待視窗顯示目前的步驟，再換成完成或錯誤訊息；發布時還有別的已發布頁面在用，才列出頁面確認「一起更新」，不能只更新這一頁（一份表格只有一個發布版本，要分開就改成獨立表格）；只存草稿時，其他頁面開啟時提示並載入新的內容；別的地方也在用時，「?」旁的鈴鐺顯示數量，使用位置以 Source、Id 排除目前這一頁；「改成獨立表格」在編輯視窗的工具列，同樣只在別的地方也在用時出現。從「我的表格」清單修改則直接儲存，共用的頁面一起更新前同樣先問。只有發布過的表格能共用，使用中的表格不能刪除。權限和各畫布的儲存 API 相同，只能存取目前的網站，並比對 X-Coker-Website-Id。文章、選單、商品發布與表格發布時，PageText 都會補上表格文字。檔案使用位置、搬移改名、網站清除與還原、匯入後改網址都已納入這張表。

畫布：sharedTablePlugin.js、sharedTablePicker.js、sharedTableApi.js。元件庫與技術證照的內容不會經過前台填入，所以只能複製（canLinkSharedTables: false）；電子報不啟用。

新增 sandbox/shared-tables（Page.Index.shared-tables）與人工規格 Page.Index.shared-tables-browser。後端類別以實際的清洗、產物程式與替代的資料庫在專案外編譯、試跑；編輯畫面以實際模組在隔離瀏覽器搭配假 API 試跑。專案本身未編譯，未產生 bundle、未在真實頁面與 SQL Server 測試。

需要新的 Migration（建議名稱 AddSharedTables），只新增一張表與索引，不改既有資料。先更新資料庫再執行新版程式，否則檔案管理等功能會因為找不到資料表而出錯：

```powershell
Add-Migration AddSharedTables -Project EtheriT.Coker.Migrations -StartupProject EtheriT.Coker.Migrations -Context CokerDbContext
Update-Database -Project EtheriT.Coker.Migrations -StartupProject EtheriT.Coker.Migrations -Context CokerDbContext
```

## 2026-12-29 畫布表格編輯視窗

原本的表格元件不好增減列欄，AI 排版的表格客戶也不會改。畫布的「表格」改為開啟編輯視窗（packages/EtheriT.Coker.GrapesJS/src/plugins/table），一次編輯一個表格：貼上 Excel、合併、移動、隱藏列欄、常用選項、外觀與文字顏色，以及寬度不夠時改成卡片、左右捲動或上下排列。舊表格開啟時預設「自訂」，沿用原本的樣式；沒有編輯過的表格不會改變。

前台樣式與判斷寬度的程式在 Shared/css/Table.css、Shared/js/Table.js，只對 .coker-table 生效。看的是表格所在的寬度，不是螢幕寬度。隱藏的列欄與常用選項存在 .backstageType 裡，沿用既有的發布與前台清洗流程移除，不需要改伺服器程式。電子報畫布不啟用，因為信件不會載入前台樣式。

從 Excel 貼上會保留合併儲存格；空的表格直接換成貼上的內容，已有內容時詢問要取代整個表格，還是從選到的儲存格開始；工具列的「清空儲存格」只清選到的格子，「清空表格」回到新表格的列數與欄數，只留下樣式；點圖片可以更換或移除；「匯入 Excel」讀取 .xlsx（plugins/table/tableImport.js），檔案只在瀏覽器裡讀取，不上傳，也沒有新增套件。只帶入顯示的文字、連結與合併，不帶入顏色、圖片，以及 Excel 裡隱藏的列欄。舊版 .xls、有密碼的檔案與超過 3000 格的工作表會提示原因。

後台的 GrapesOutsiteCss.less 會隱藏畫布頁面上所有的 header 與 footer，編輯視窗因此改用 div。除電子報外，畫布不再載入 grapesjs-blocks-table；資料表格（含舊表格）整個選取、點兩下編輯，用表格排版且裡面有其他元件的仍可個別編輯。表格描述寫在 caption 的 .ct-desc。欄寬以 % 存成 #id 的 --ct-w1 到 --ct-w24，由 Table.css 套到 col；加上 .is-narrow 後不套用，「自訂」外觀沿用原本的欄寬。整個表格可選滿版、依內容或自訂 %、px（--ct-tw、--ct-tn、--ct-tm），改變顯示方式後回到滿版。寬度、欄寬、位置、文字與顏色可分裝置設定，平板用 --ct-t-*（991.98px 以下）、手機用 --ct-p-*（767.98px 以下），沒有設定時沿用較大的裝置；寬度例外，手機預設滿版、欄寬自動。文字內容、合併、隱藏、標題位置與外觀樣式各裝置共用。標題與第一欄的短文字不折行（.ct-nw）；沒有標示標題的舊表格，第一列有空格且第一欄都有字時，預設為標題在左。表格在手機寬度也放得下、又選「放不下時」改變時，顯示方式不能選；「第一欄的欄名」只在指定卡片，或上下排列，而且標題不是在左邊時出現。標題在左的卡片，標題維持在左邊：多欄內容一欄一張（--flip）；只有一欄內容時和原本的表格一樣，所以不能選卡片，原本選了卡片的改用上下排列。手機放得下的表格不能選左右捲動。畫布顯示框線時（.gjs-dashed）會把 div 撐高，GrapesCss.less 排除了表格，編輯視窗的預覽也不帶這個狀態。滑鼠移到儲存格時變色並標示所在的列與欄，移到列、欄名稱時標示整列、整欄。開啟後先選好一格並顯示游標（觸控裝置除外），空格提示「輸入文字」，沒有直線的外觀或淺色線條在編輯格畫虛線，都只在編輯視窗出現。視窗配色取自 --gjs-* 變數，編輯格與預覽維持白底。

新增人工規格 Page.Index.table-editor-browser。以實際模組、Frame.css 與相同版本的 less、clean-css 在專案外的隔離瀏覽器試跑；專案本身未重建模組、未產生 bundle、未在真實頁面測試。無 schema 或 Migration 變更。

## 2026-12-29 商品列表小螢幕欄位排列

商品名稱欄沒有最小寬度，品牌欄又不會自動收起，1600 以下的視窗會把名稱擠到只剩幾個字。名稱改為至少 240px，中等寬度收窄其他欄位，放不下時依優先順序收起；同時修正收起的欄位把列撐高、搜尋框與按鈕重疊。新增 ProductManagement.ProductList.responsive-columns（人工檢視）。

## 2026-12-29 畫布自動轉換前台檔案網址

從前台複製的圖片與檔案網址是 /upload/檔案，後台要多一層站台代號才讀得到。畫布現在會自動補上（packages/EtheriT.Coker.GrapesJS/src/plugins/frontPaths/frontUploadPathPlugin.js），包含相對路徑、srcset、背景圖、影片封面與檔案連結，開啟舊內容時也會處理。只轉換後台確實存在的檔案；一般頁面連結是給前台用的，維持原樣。發布時沿用既有流程換回前台網址。外部圖片視窗與本頁圖片清單會等轉換完成再列出。元件管理的畫布不轉換，因為元件會給不同網站使用，存檔時也不會換回前台網址。

新增人工規格 Page.Index.front-upload-path-browser。以實際模組與替身檔案在專案外的隔離瀏覽器試跑；專案本身未重建模組、未產生 bundle、未在真實頁面測試。無 schema 或 Migration 變更。

## 2026-12-29 登入後跳到報表錯誤畫面

最後停留頁面的 Cookie 會記到 DevExpress 報表的背景請求（/DXXRDV），重新登入後便開啟這個網址並顯示「找不到文件」。改為只記錄瀏覽器實際開啟的頁面，並排除 /DXX 開頭的網址；已記錄錯誤網址的 Cookie 會被略過，登入後進入歡迎頁。

新增人工規格 Account.Index.last-location-report。僅做靜態檢查；未編譯、未執行後台檢測。無 bundle、schema 或 Migration 變更。

## 2026-12-29 公告編輯器的裝置檢視

公告編輯器新增電腦、平板、手機檢視，直接改變編輯區寬度，內容的 @media 會跟著套用，不影響內容。登入後的未讀公告提醒只列標題與日期，沒有顯示公告內容，不需要 iframe。

後台公告頁改用 announcement-content（Helpers/AnnouncementContentTagHelper.cs）輸出，不再於 View 拼接 HTML；比照 Public 的 coker-safe-html，輸出前在伺服器端再清理一次，資料庫內容被竄改時 script 與事件也會移除。AnnouncementHtml 與 HtmlSanitizer 套件由 Web.Platform 移到 Application.Shared，兩站共用同一份規則。

更新人工規格 Announcement.Detail.custom-style-browser。以替身資料在專案外的隔離環境試跑；專案本身未編譯、未執行後台檢測。無 schema 或 Migration 變更。

## 2026-12-29 公告圖片上傳與文字大小改用 rem

公告編輯器可用按鈕、貼上或拖曳上傳圖片，Platform 與 MVC 以 VirtualDirectory:Announcements 指向同一個資料夾，內容只存 /announcement-files/ 相對網址。只接受 JPG、PNG、GIF、WebP、AVIF，依檔案內容判斷格式，檔名為內容雜湊。存檔時內嵌圖片轉成檔案；內嵌 SVG 與其他網站的圖片不能儲存，並說明是第幾張與改法。文字大小選單改用 rem，存檔時 font-size 的 px、pt 也換算成 rem。後台公告頁的 iframe 以 CSP 限制圖片只能來自本站。

MVC 新增每日排程 AnnouncementImageCleanup（03:45），刪除沒有任何公告使用且超過 7 天的圖片；相同圖片可能由多則公告共用，所以編輯時不刪檔。重複上傳或存檔會重新起算 7 天。新增 Announcement.Detail.sandbox-image-cleanup，綁定 sandbox/announcement-image-cleanup。

修改 VirtualDirectory:Announcements 後，讀取圖片會直接改用新資料夾，不必重新啟動；既有圖片要自行複製過去。圖片屬性的上傳小窗加寬。

新增人工規格 Announcement.Detail.images-browser，並更新 custom-style-browser。以替身資料在專案外的隔離環境試跑；專案本身未編譯、未執行後台檢測、未產生 bundle。無 schema 或 Migration 變更。

## 2026-12-29 公告改用 Jodit 編輯並以 iframe 顯示

Platform 的公告編輯器由 DevExtreme HtmlEditor 換成 Jodit 4.22.5（ClientApp/src/components/HtmlEditor.vue），可視化與 HTML 原始碼改由工具列按鈕切換，標籤、class 與 style 不再流失。AnnouncementHtml 允許 style、id、@media、@supports、@keyframes 與 CSS 變數，script、事件、危險連結、圖片與外部樣式仍移除。後台公告內容改放在不能執行 script 的 iframe，公告的 CSS 不影響後台畫面，高度依內容調整。

新增人工規格 Announcement.Detail.custom-style-browser。編輯器、清理規則與公告頁以替身資料在專案外的隔離環境試跑；專案本身未編譯、未執行後台檢測、未產生 bundle。無 schema 或 Migration 變更。

## 2026-12-24 圖片編輯放大檢視

套件的放大只在縮圖大小的範圍內放大，長圖幾乎看不到內容。改為放大整張圖片的顯示尺寸，並以捲軸或「拖曳畫布」查看其餘部分（imageEditorZoom.js）；圖片本身的尺寸不變。開啟工具時，工具列不再蓋住圖片下方。新增人工規格 Page.Index.image-editor-zoom-browser。以實際套件在隔離瀏覽器試跑，未重建模組、未在真實頁面測試。

## 2026-12-24 存檔時詢問是否移除編輯留下的舊圖片

圖片編輯每次儲存都會產生新圖片。頁面編輯器會記下這次開啟期間被換掉的版本，在儲存草稿或發布成功後，以 POST /api/FileUpload/UnusedImages 即時掃描引用，只詢問已沒有任何使用處的圖片；確認後移到資源回收桶。文章原本就會詢問更新後不再使用的圖片，兩者合併成一次。電子報寄出後收件人仍會讀取舊圖，因此不詢問。待詢問的圖片依資料記在瀏覽器 30 天：沒有存檔就離開，或只存草稿、之後才發布時，再次開啟同一筆資料時，沒有用到的圖片會放回右側圖片清單並立即詢問，仍被已發布內容使用的則到發布後再詢問。同一筆資料同時開在兩個分頁時，另一個分頁尚未存檔的圖片也會列入詢問。換電腦或不再開啟時，由檔案管理的未使用檔案清單處理。

擴充 sandbox/file-shared-usage，新增人工規格 Page.Index.image-editor-old-versions-browser。前端流程以實際圖片編輯套件與替身資料試跑，後端新方法以替身資料表試跑；專案未編譯、未執行後台檢測、未產生 bundle。無 schema 或 Migration 變更。

## 2026-12-24 圖片編輯增加打碼

圖片編輯新增「打碼」：框選矩形或圓形區塊、調整格子大小，放開滑鼠就直接寫進圖片，不留下可移動的區塊，同一處可重複打碼並逐次復原（packages/EtheriT.Coker.GrapesJS/src/imageEditorMosaic.js）。未使用套件內建的馬賽克填滿，因為它會沿用先前開啟的圖片。被框到的文字與圖形會一起併入圖片。拖曳到編輯視窗外才放開滑鼠時，不再關閉視窗。存檔前先結束放大檢視，避免只輸出目前看到的範圍。含打碼的圖片存檔後，只提示打碼完成並記得儲存頁面；是否移除原圖在頁面存檔後才詢問。

新增人工規格 Page.Index.image-editor-mosaic-browser。以相同版本的套件在專案外的隔離瀏覽器試跑框選、復原、旋轉、翻轉、濾鏡、調整尺寸、裁切、放大與存檔；未重建 GrapesJS 模組、未產生 bundle、未在真實頁面測試。

## 2026-12-24 以網址開啟畫布時重複載入

商品列表每次觸發 contentReady 都會依網址重新開啟畫面，直接開啟畫布網址時內容與圖片清單因此讀取兩次，較晚的那次也可能蓋掉已開始的編輯。商品改為只在列表第一次就緒時依網址開啟，並略過已開啟的同一畫布；技術證照與電子報同樣略過已開啟的同一畫布。更新人工規格 ProductManagement.ProductList.canvas。僅做語法檢查與隔離的函式試跑，未產生 bundle、未在真實頁面測試。

## 2026-12-24 檔案搬移、改名時同步更新路徑

檔案管理的搬移與改名原本只更新編碼檔名的檔案紀錄，資料夾搬移與內容中的路徑都不會更新。改為先以 POST /api/FileManagement/PathUsage 查詢使用處，使用中就列出並請使用者確認；執行時由 FilePathChange 一起更新檔案紀錄、使用紀錄、站內草稿與已發布內容、版型及設定中的路徑，再更新站台快取版本並寫入操作紀錄。FilePathRewriter 支援網址編碼、HTML 編碼與 JSON 跳脫，只替換本站路徑。資料儲存失敗會把檔案放回原位；同一站台依序執行，避免同一篇內容互相覆蓋。網站以固定位置讀取的檔案不能搬移。FilePathChange 讀取的欄位須與 FileReferenceScanner 相同。

不會更新：已寄出的電子報、其他網站的連結、操作歷程中的舊畫布，以及正在編輯而尚未存檔的內容。改名仍只開放 PDF 與 DWG。

同一輪修正頁面編輯器連續編輯多筆時，圖片清單累積前一筆圖片的問題：換一筆就清空，晚到的清單與上傳結果不再加入；技術證照、元件與電子報改由畫布列出圖片。

新增 FileManagement.Index.sandbox-file-path-change → sandbox/file-path-change，以及內部人工規格 file-path-change-browser，並擴充 grapes-site-assets。路徑替換、資料更新、搬移指令與確認視窗以替身資料表和假資料在專案外的隔離環境試跑；專案本身未編譯、未執行後台檢測、未產生 bundle。無 schema 或 Migration 變更。

## 2026-12-24 共用媒體庫與「從媒體庫選擇」

新增 CokerCore/MediaLibrary.js 共用選單與視窗，以及 GET /api/FileUpload/MediaLibrary（本站可重複使用的檔案）與 POST /api/FileUpload/BindMediaLibraryFile（綁定既有檔案，不複製）。選到的檔案以代號放進既有上傳流程，由 co.File.Upload 改為綁定，各頁存檔流程不變。接入 ImageUploadModal、FileListManager、自訂廣告與頁首輪播。清單排除加密檔、大頭貼、網站圖示、縮圖、360 影格與外部連結；網站圖示與個人大頭貼只能上傳新檔案，電子報限 JPG／PNG／GIF，分享圖不使用 AVIF。fileSortChange 增加選填 Type，避免同一檔案用在編號相同的商品與規格時改錯排序。

依使用者試用回饋，視窗左側改為依實際使用處分類（商品、文章、頁面內容、廣告、尚未使用等），系統上傳資料夾以外的資料夾列在「其他資料夾」並顯示原名，另加分頁，同時顯示原始與編碼檔名；搜尋支援編碼檔名、壓縮圖檔名、完整網址與資料夾路徑，壓縮圖會對應回原圖。

頁面編輯器的圖片視窗新增「選擇站內其他圖片」，依用途改為影片或檔案；單選直接套用，相簿與輪播批次新增可多選。選入的檔案不帶 guid；按「×」時以網址查詢引用（POST /api/FileUpload/UnusedImages 的 Paths），完全沒有使用才詢問是否移到回收桶。清單的「×」一律代表刪除檔案，刪除成功才移出清單，使用中則提示並留在清單。檔案引用掃描與「使用處」查詢改為認得外嵌影片的自訂封面（路徑只存在影片關聯的 AreaKey），避免清理使用中的封面。新增人工規格 grapes-site-assets。

商品圖、規格圖與技術證照從媒體庫選用時，缺少中圖或小圖會依上傳規則補上並存在原圖的資料夾，已有的沿用；補圖失敗仍可選用並先使用原圖。sandbox/file-media-library 增加這項檢查，尚未執行。

檔案引用掃描補上檔名含空白或括號、JSON 跳脫與重複編碼的比對，並加入文章連結與自訂欄位、商店設定、跑馬燈連結、行銷活動說明與規格說明；文章匯入取消時，已放進內容的圖片也會保留。sandbox/file-media-library 增加這些檢查，尚未執行。

頁面編輯器的「本頁圖片」原本只列出編碼檔名且查得到紀錄的圖片，讀取失敗時也沒有提示。改為同時比對完整路徑，並從畫布補上其餘站內圖片；失敗原因寫入瀏覽器主控台。

新增 FileManagement.Index.sandbox-media-library → sandbox/file-media-library，以及內部人工規格 media-library-browser。前端以固定假資料在獨立瀏覽器試跑選單、視窗、單圖、多圖、檔案清單、數量上限及 Bootstrap 視窗內的搜尋；自訂廣告、頁首輪播與真實頁面未試跑。未編譯、未執行後台檢測、未產生 bundle。無 schema 或 Migration 變更。

## 2026-12-24 同一檔案多處使用時的刪除與讀圖

deleteFile(Guid) 改為仍有引用就保留；自訂廣告換圖與文章既有檔案加密改用 deleteFileById，只解除該筆資料的關聯；360 影格移除一次掃描引用後再回收；頁首輪播改為新版存檔後才清理舊圖。getImgsFiles 對所有類型都讓每筆資料取得自己的圖片。GrapesJS 圖片「×」先檢查目前畫面，並顯示未刪除原因。

新增 FileManagement.Index.sandbox-file-shared-usage → sandbox/file-shared-usage，以及內部人工規格 file-shared-usage-browser。僅做靜態閱讀、JSON／唯一 ID、JS 語法與 diff 檢查；未編譯、未執行檢測、未產生 bundle。無 schema 或 Migration 變更。

## 2026-12-18 處理等待時間與成功自動關閉

圖庫目前依序進行大圖／中圖／640px動畫縮圖的編碼及解碼驗證，HTTP上傳傳送完成不代表轉檔完成；未量測實際伺服器耗時，不能宣稱卡在特定編碼階段。本輪維持壓縮參數、影格與尺寸，僅在File.js補每秒等待秒數，30秒說明動畫逐影格處理、120秒明確顯示仍等待伺服器回覆且尚未確認完成；這是前端等候計時，不是伺服器心跳或處理百分比。重複傳送完成事件不重設時鐘，終態及銷毀清除定時器。

依使用者指示，全部成功直接移除提示，不增加確認操作，也不關閉輪播／圖片編輯視窗；僅失敗或部分失敗保留可關閉結果。沿用Page.Index.upload-feedback → browser/upload-feedback，隔離時鐘新增35／125秒、單一定時器、重複事件、成功自動移除與清理斷言；原ID與scope保留。人工規格同步更新。

只做JS語法、JSON／ID與diff靜態檢查；未build、test、restore、實際上傳、瀏覽器或bundle，亦未量測轉檔時間。需手動編譯MVC納入檢測（可能還原相依並寫bin/obj，耗時依環境），並於src/EtheriT.Coker.Web.MVC執行npm run create-bundles；已確認授權檢查後執行yarn && gulp buildDev，可能下載相依、改lock與大量產物、啟動監看且耗時較長。無套件、schema或Migration變更。

## 2026-12-18 GrapesJS 上傳進度與處理提示

維持目前GIF／AVIF壓縮、尺寸、影格及既有10MB驗證邏輯。CokerCore/File.Upload新增選用XHR傳送事件callback，既有呼叫不帶callback時保持原設定；CreateUploadFeedback提供百分比、不定進度、圖片處理等待、成功／部分失敗／失敗結果及關閉。Grapes/index.js每個編輯器維護單一上傳狀態，傳送完成不當作伺服器成功；暫停選檔及拖放、阻止重複請求，所有終態先釋放控制再通知既有資產／圖片編輯器完成事件，資產或XHR同步例外也恢復；編輯器銷毀清除面板與鎖定。

新增Page.Index.upload-feedback → browser/upload-feedback，BackofficeBrowserUploadChecks以無網路瀏覽器載入正式兩份JS，使用固定編輯器與XHR替身執行正式上傳callback，斷言50%、傳送後等待、重複提交、成功／拒絕／無效回應／網路與同步失敗／資產例外／部分成功／無總長、原控制狀態恢復、原始檔與header不變、關閉及銷毀。此為JS整合與DOM隔離，不宣稱實際GrapesJS、HTTP、轉檔或資料庫端到端通過；未啟動或執行。新增upload-feedback-browser內部人工規格，涵蓋大GIF／多檔、限速、關閉視窗、401/403與圖片編輯器儲存；未綁executor、不計自動通過數。沿用Page本站功能篩選，保留其他ID。

僅做來源、JS語法、JSON／ID／executor與diff靜態檢查，未build、test、restore、bundle、資料庫或實際上傳。需手動編譯MVC以納入檢測程式（可能還原相依及寫bin/obj，耗時依環境），並在src/EtheriT.Coker.Web.MVC執行npm run create-bundles。已確認package.json的授權檢查後接yarn && gulp buildDev，可能下載相依、修改lock、產生大量資產與啟動監看，可能耗時較長。此輪不修改generated assets、套件或資料庫，無Migration；壓縮邏輯沒有變更。

## 2026-12-18 動畫檢測編譯引用修正

BackofficeSandboxAnimatedImageChecks 原引用檔案所在資料夾名稱對應的 namespace，但 FileBindTypeEnum 實際宣告於 EtheriT.Coker.Application.Dto，導致 CS0103。改為引用實際命名空間，保留 Page.Index.animated-images 與 sandbox/animated-images 及全部斷言，不修改業務流程或新增通過數。已靜態核對宣告、引用與 diff；未編譯或執行檢測。請在 Visual Studio 重新編譯 MVC，再執行原動畫圖片檢測；編譯可能還原套件並寫入 bin/obj，耗時依環境。本修正不需重新 bundle 或 Migration。

## 2026-12-18 動畫 AVIF 全流程複查與相簿列表補漏

確認相簿 imageListPlugin 使用 thumbnailSrc 作為正式列表 img 的 src/data-src，因此原靜態640px縮圖會讓前台列表無動畫。FileUploadAppService 改為動畫來源的大圖／中圖／640px縮圖全部使用多影格流程，ensure 同時檢查縮圖與中圖的影格／時間／循環並重建舊靜態版本。一般圖片查詢僅讀壓縮圖片關聯，避免相簿管理衍生圖混入以檔案容量排序的展示候選。補齊後端及 Grapes 上傳 AVIF MIME／副檔名對應。

沿用 Page.Index.animated-images → sandbox/animated-images，新增實際4200px動畫AVIF上傳、4096縮放、相簿2048／1600／640三版本、合規尺寸靜態中圖／縮圖重建與size=2/3展示查詢隔離斷言。保留原案例ID與scope，不列為已通過。人工規格補前台列表、桌面燈箱／手機中圖、圖庫挑選為一般圖片與管理縮圖界線。

前台靜態檔服務直接回傳AVIF並已有image/avif對應；ContentImageLoadingHtml只調整HTML載入屬性，Swiper燈箱優先大／中圖，不另轉碼。檔案管理ThumbnailGeneratorService仍產生獨立靜態PNG供管理預覽，不覆寫原圖。另確認TUI裁切／濾鏡編輯器會以toDataURL輸出單張圖片；此為明確的影像編輯操作，仍可能使動畫靜態化，本輪未改造為多影格編輯器，人工規格明列限制。SaveCanvasImageAsync的單張讀取僅辨識格式，實際將原buffer送入已保留動畫的SaveFile，不會在辨識時覆寫影格。

僅靜態閱讀、JSON／唯一ID與diff、JavaScript語法檢查；未編譯、執行案例、SQL、HTTP、瀏覽器或bundle。使用者請編譯MVC/Public後執行隔離檢測，並在src/EtheriT.Coker.Web.MVC手動執行npm run create-bundles以套用Grapes/index.js的MIME對應。此流程先檢查授權，接著yarn && gulp buildDev，可能下載套件、修改lock與大量產物、啟動監看且耗時較長。編譯可能還原套件並寫bin/obj；沒有套件升級或Migration。既有內容需在圖庫重新處理後保存發布，原檔本身已靜態化時須重傳原動畫。

## 2026-12-18 動畫 GIF／AVIF 上傳、圖庫與下載

維持 Magick.NET-Q8-AnyCPU 15.1.2。新增 AnimatedRasterImage 共用多影格處理：先讀 metadata 限制最多 200 影格、總畫布像素一億、播放 120 秒，同時最多兩份解碼／編碼；Coalesce 還原局部與清除方式，統一時間基準後縮放並輸出動畫 AVIF。重新解碼核對影格、逐張時間與尺寸，編碼失敗保留動畫；有限循環及零延遲保留來源格式，避免目前 AVIF writer 改變播放語意。未縮放且 AVIF 不較小時回原始位元組；需縮放時保存多影格版本，無法保留則回報失敗，不退回超尺寸或靜態圖。

FileUploadAppService 的一般轉檔、關閉轉檔的解析度限制、圖庫大／中圖及 ensure 靜態中圖修復共用此流程；圖庫縮圖依下方全流程複查修正為保留動畫。ProductImageVariants 增加非同步動畫尺寸版本；FileListManager 將 GIF/WebP/AVIF 原檔送後端，避免 Canvas 先丟掉影格。ImageDownloadAppService 在舊靜態快取查詢前辨識動畫 AVIF/WebP，直接下載原檔並提供正確 MIME。現有站台／路徑政策沿用，沒有 schema 變更。

新增 Page.Index.animated-images → sandbox/animated-images，實作 BackofficeSandboxAnimatedImageChecks，僅用獨立 InMemory 與暫存根目錄，斷言20影格、透明／局部／清除方式、不同時間、4096／2048／1600縮放、再上傳、靜態中圖重建、三份媒體版本、有限循環／零延遲保留、過量影格與損壞拒絕、異站圖庫來源／下載跳脫拒絕、動畫下載與靜態下載回歸。新增 animated-images-browser 內部人工規格，包含前端原檔傳送、保存／發布、權限撤銷、站台隔離、瀏覽器與循環；人工規格不綁 executor、不計入自動通過數。另新增 ProductManagement.ProductList.animated-images-browser 商品／規格圖內部人工規格，依商品功能自身範圍篩選，不擴大 Page 的功能依賴。保留其他案例 ID，依目前站台適用範圍執行。

尚未編譯、執行隔離案例、SQL、HTTP 或瀏覽器驗收，不宣稱通過。使用者需於 Visual Studio 編譯並重新啟動 MVC 與 Public（可能還原套件、寫入 bin/obj，耗時依環境），再執行目前站台適用的後台功能檢測。前端需在 src/EtheriT.Coker.Web.MVC 手動執行 npm run create-bundles；已確認 package.json 先檢查授權，再 yarn && gulp buildDev，可能下載套件、改動 lock／大量產物並啟動監看，可能耗時較長。此次未執行任何上述流程，未修改 generated assets／套件版本，無需 Migration。舊檔已失去的影格無法從靜態圖還原，請重新上傳原始動畫。

## 2026-12-15 誤報清單排除與重掃去重

沿用 SecurityMonitoring.Index.contracts → sandbox/security-monitoring：新增正式 Query／Job／Lifecycle 的獨立 InMemory 斷言，NotApplicable 從追蹤與含已關閉兩種清單／風險計數排除但保留單一 ID 供去重；相同判定不重複事件，Unknown 不重開已排除或已修補項目，有正面受影響證據才重開同 ID，Fixed 歷史仍保留。browser 內部人工規格同步驗收兩次掃描的明細／通知、排除與修補區別。案例已實作未執行，不列通過。

新增 AssessmentKind 持久欄位及 DB 預設值；須使用者產生並套用 ClassifySecurityFindingAssessments Migration，完整 CLI／PMC 指令、資料相容性、副作用及可能耗時見 SECURITY_MONITORING.md 最新段落。本輪未執行 build、test、Migration、SQL 或部署；沒有 bundle。

## 2026-12-15 資安明細分頁與重掃整理

沿用 SecurityMonitoring.Index.contracts → sandbox/security-monitoring，增加獨立 InMemory 的正式 SecurityFindingQuery 斷言：空清單、51 筆追蹤／1 筆關閉、每頁 50 筆與連續項次、不同 CVE 計數、超界校正、評估時間改變不重排。正式掃描假 HTTP 情境追加來源失敗仍依有效 Windows 盤點關閉舊 Linux 誤報，未回報主機仍保留。既有 browser 人工規格補 pageNumber、篩選及重掃計數驗收。案例尚未執行。

本輪 MVC 加入目前篩選、追蹤／已關閉、不同漏洞數及頁面範圍；重掃紀錄顯示新增、關閉、重新開啟、仍追蹤及未重新判定筆數。既有明細預載字典避免逐筆查詢。只關閉有正面盤點依據的誤報，不以來源缺項或失敗當成安全；保留歷史，不需清資料。本輪不需新增 Migration 或 bundle。僅做靜態、JSON 與 diff 檢查，未執行 build、test、SQL 或部署。

## 2026-12-15 已停止站台與部分盤點失敗

沿用 SecurityMonitoring.Index.contracts → sandbox/security-monitoring，新增正式共用 SecurityInventoryScope 的 XML／即時站台狀態斷言：ksp、epluse、ar-game 停止時不收集根目錄；啟用站台只取每個 application 的 '/' vdir，排除 /.well-known 與 upload 等輔助 vdir，保留真實子應用；不以 serverAutoStart 推測即時狀態，未知與格式缺失保留不完整。另用獨立 InMemory 呼叫正式 Recorder／Assess／掃描流程，驗證應用盤點失敗仍保存新 OS 與必要欄位、Runtime／套件不完整不因缺項關閉舊風險、真正 OS 失敗保留最後有效資料。未執行。

Worker 沿用既有 IisMetricsCollector 的 SiteBindings.State，不執行停止／啟動 IIS；成功每小時盤點，未完整每五分鐘重試。畫面區分整體失敗沿用舊資料與 OS 已更新但元件未完整，不再把舊資料缺欄位一律說成 Worker 未更新。實際目錄問題只寫內部 Logger，使用者畫面不顯示原始碼／實體路徑。此修改只新增 JSON 契約欄位，沒有新增 DB schema、Migration、套件或 generated assets；無需為本輪再建 Migration 或 bundle。詳見 SECURITY_MONITORING.md 的同日修訂，仍需更新 MVC／Platform／Worker 並由使用者編譯、驗收，可能還原套件與寫入 bin／obj，耗時依環境。未執行 build、test、IIS 操作、實際 HTTP、資料庫寫入或部署。

## 2026-12-15 資安誤報、結案與 Platform 公告分離

保留 SecurityMonitoring.Index.contracts → sandbox/security-monitoring，新增固定資料斷言：MSRC FixedBuild／KB、Windows 不匹配 Linux／Mac OS、Server／Server Core、20348.6019 已達 20348.5622 門檻、同分支版本比較、待重啟／缺必要資訊／缺修補版本不關閉、Runtime 實際與宣告版區別、兩主機同 CVE 合併目前提醒、修補關閉與重新出現事件、來源失敗或未回報主機不自動關閉、完整 OSV 回應不再受影響時結案；Platform 一般公告讀取與編輯共用政策排除所有資安提醒。只使用獨立 InMemory 與假 HTTP handler，不接觸客戶 DB 或主機。

新增 FindingHistory 子頁來源與明確歸屬 Index 的排除說明；一般角色拒絕、關閉歷程、分頁篩選、待重啟、舊 Worker、Platform GET／PUT、MVC 鈴鐺及重新通知列入原 browser 內部人工規格，不列自動通過數。需使用者產生 ReconcileSecurityFindings Migration，完整指令與檔案對照見 docs/SECURITY_MONITORING.md 的 2026-12-15 修訂。本次僅靜態、JSON／來源／diff 檢查，未編譯、執行測試／隔離案例、Migration、實際 HTTP、SQL 或瀏覽器驗收。沒有 bundle 變更。

## 2026-12-14 指定站台短期頁面耗時觀測

新增預設關閉的PageDiagnostics：僅設定網域、有效最長一小時及最多100次GET／HEAD請求啟用；其他站台不建立計時器或明細、不寫檔，關閉時不掛SQL攔截器。以請求專屬Feature保存最多128筆，追蹤Controller／Razor、站台前置、選單、舊內容修復、清洗、SEO、目錄預載、發布資源與產物讀取／等待／重建／寫入。SQL只沿用EF既有執行時間，不記命令或參數。

以Server-Timing／X-Page-Trace及完成後的私有App_Data JSONL與ILogger對照；回應起始近似伺服器TTFB，不包含IIS／代理／網路，巢狀階段不可相加。紀錄無Query／Cookie／帳號／HTML／Base64，寫檔拒絕不阻斷頁面。未修改清洗、快取或資料庫行為，尚未定位線上catalog的實際瓶頸。

新增Page.Index.request-timing綁sandbox/page-request-timing，實作獨立記憶體的關閉、網域／期限／額度與並行、無狀態配置、請求隔離與上限斷言；另記request-timing-browser人工規格，不計自動通過。設定、檔案對照及限制見docs/PAGE_TIMING_DIAGNOSTICS.md。尚未編譯或執行案例、SQL、HTTP與瀏覽器驗收，也未改部署設定。使用者手動編譯Public與MVC可能還原套件、寫bin／obj且耗時較久；此次不需bundle／Migration。

## 2026-12-14 選單畫布內嵌圖片轉存與客製版型回歸

WebMenuApplication.SaveContenInternal 在確認本站、未刪除選單、登入者與 CanEditMenuAsync 後，沿用 NormalizeInlineImageSourcesAsync 轉存 HTML src 中的內嵌圖片，並使用既有檔案引用寫入器。importConten 僅在草稿成功後，以轉換後的 dto 建立正式內容；草稿失敗立即停止，不發布原始 data URI。修正修改人與時間於 SaveChangesAsync 之前設定。沿用原圖格式、大小、去重與暫存來源拒絕限制，不處理 CSS 背景與 blob 上傳。

新增 Page.Index.inline-images → sandbox/menu-inline-images，於既有獨立 InMemory 與暫存上傳根目錄實作實際選單儲存、重開、去重、發布、實體檔與草稿／正式引用、無效資料及跨站／刪除／不存在選單拒絕斷言；未執行，不宣稱 SQL 或瀏覽器通過。新增 canvas-inline-images-browser 內部人工規格，涵蓋匯入與重開、權限撤銷、HTTP／無效圖片失敗及等待狀態；Page/Index.js 的儲存與發布回呼在服務或 HTTP 失敗時 reject，不保留永久等待。

新增 custom-layout-browser 內部人工規格，記錄本次獨立客製 HTML／CSS 檔的頁尾背景滿版、1320px 內容、選單 CSS 限定範圍與手機第三層操作；未修改共用網站頁首／頁尾原始碼。人工規格均不綁 executor、不計入自動通過數。保留其他既有案例 ID。

本次僅靜態閱讀、JSON／案例 ID／executor 與來源差異檢查；未執行 build、test、bundle、Migration、資料庫或正式站操作。請使用者於 Visual Studio 編譯 MVC（會連同相依專案處理，可能還原套件及寫入 bin/obj，耗時依環境），並在 src/EtheriT.Coker.Web.MVC 手動執行 npm run create-bundles。已確認 package.json 的 precreate-bundles 先檢查授權，主流程 yarn && gulp buildDev，可能下載相依、變更 lock、產生大量檔案並啟動監看，可能耗時較長。客製 HTML／CSS 本身直接貼到後台，不需 bundle；上述 bundle 是套用畫布失敗回呼的來源修改。

## Local 開發工具靜態資產 404 修正

確認 SDK 已產生 HotReload/BrowserTools.Config.js 並登錄於 staticwebassets.development.json，但 Local 啟動設定未啟用開發資產載入。Program.cs 僅在 IsEnvironment("Local") 呼叫 UseStaticWebAssets，保留既有 Development 預設及其他環境行為；不關閉 Hot Reload，不複製 SDK 產物，不變更登入權限或 unload 政策。新增 Welcome.Index.local-development-assets 內部人工驗收，核對 Local／Development 的 SDK JS 回應、一般靜態檔、登入／站台保護及 Production 不啟用開發資產。無 executor、不列自動通過數；僅來源／既有產物清單／JSON／diff 靜態檢查，未編譯、啟動 Visual Studio、測試或執行 bundle。

## 2026-12-14 第一階段資安監控

新增系統維護角色限定的 SecurityMonitoring.Index，沿用伺服器監聽與系統公告。新增 contracts → sandbox/security-monitoring，使用獨立 InMemory 與不連外 HTTP handler，實際呼叫盤點儲存、MSRC／OSV 解析、發現與公告儲存、公告查詢、Controller 與完整掃描工作；斷言雙主機／版本變更／同版不重複／盤點失敗保留、產品版本匹配、已知不受影響、風險門檻、公告重複及重大修訂、舊來源不覆蓋新版、HTML 編碼、一般角色與平台角色不因此取得資安內容、公告總數及直接內容、各操作拒絕與資料庫防重複模型，以及來源失敗不得顯示成功。

browser 人工規格涵蓋兩 AP 同時要求與排程、Worker 盤點權限／啟動與定期回報、改版歷程、佇列與服務中止、HTTP 防偽、撤權、MVC 與 Platform 公告存取、來源格式／分頁／失敗與 RWD；不綁 executor、不列自動通過數。Check 與 InventoryHistory 為同功能操作與子頁，其驗收納入 Index 並明確記錄入口歸屬。

此功能為全平台系統維護工作，不依客戶網站方案放寬權限；一般站台管理者及只有平台管理者角色者不能讀取。DB Server、KB 適用性驗證及修補安裝不在本階段。通知僅沿用系統公告，沒有新增寄信。完整檔案對照、限制、Migration／編譯指令及操作影響見 [SECURITY_MONITORING.md](SECURITY_MONITORING.md)。本次只做靜態／JSON／XML／diff 檢查，未執行 build、test、隔離案例、bundle、Migration、SQL 寫入、外部來源實測、部署或瀏覽器驗收。新增案例仍為尚未檢測。

## 2026-12-11 無 API Key 的 AI 額度停用與恢復檢測

沿用 `sandbox/ai-usage`，以隔離 HTTP handler 模擬 OpenAI 限速、餘額耗盡、探測仍不足及補足後成功。經正式 `AiClient` 驗證停用、停用時零外送及錯誤金鑰遮蔽，再執行 Hangfire 註冊的 `AiQuotaJob.RecoverAsync` 工作方法驗證復原、失效估算及生成。斷言恢復後下一輪略過已開放站台，並保留批次續跑檢查。隔離執行範圍為記憶體及模擬排程。

## 2026-12-11 AI 用量頁顯示估算餘額

沿用本站額度服務，有校正餘額時，在用量篩選上方顯示餘額、預估可用天數、平均期間、缺價或尚無估算的原因。未填餘額時整個估算區隱藏，校正為 0 美元時照常顯示。手機版上下排列，較寬畫面並排。人工驗收另核對未滿 72 小時或日均花費為零時顯示資料不足。人工驗收核對與 AI 設定頁一致，並確認改變用量日期、功能及分頁時餘額不變。隔離執行器補上本站額度讀取斷言。

## 2026-12-11 AI 設定頁隱藏模型價格

移除獨立的價格顯示區與額度 API 的價格清單。設定頁人工檢查選擇供應商／模型後仍可儲存設定、校正餘額和門檻。估算維持缺價提示，既有 `sandbox/ai-usage` 涵蓋官方價格版本和歷史替代價隔離。

## 2026-12-11 移除 AI 自訂價格

AI 設定頁僅顯示官方模型價格與核對時間，移除自訂價格的輸入與儲存 API。沿用 `sandbox/ai-usage` 驗證既有站台價格和舊的站台價格版本都不參與估算，官方改價仍依用量時間生效。保留原有資料表與歷史資料，由應用程式停止使用舊值。

## 2026-12-11 AI 官方價格每日同步與版本

沿用 `sandbox/ai-usage` 驗證三家官方 Markdown 擷取標準費率、忽略 Batch 及不同計價單位、未變價及抓取失敗不增加版本、改價時間邊界、本站自訂版本優先與異站隔離。人工驗收包含每日排程、價格同步時間、自訂改價與移除後改用官方價，以及來源格式變更時保留前版。新表 `AiModelPriceVersion` 由使用者另行產生 Migration。

## 2026-12-11 AI 模型帶入官方單價

AI 設定選擇已收錄的供應商及模型時，帶入核對過的官方標準單價與日期。估算以本站自訂價格優先，否則使用已收錄的單價。未知模型保留缺價提示。沿用 `sandbox/ai-usage` 斷言無自訂價仍能估算，以及本站自訂價優先；人工驗收另覆蓋供應商切換、自訂模型 ID、缺價、Gemini 模型 ID 前綴和自訂價格移除後恢復官方值。

## 2026-12-11 AI 額度校正、停用與恢復

擴充既有 `sandbox/ai-usage` executor，使用獨立記憶體資料庫驗證明確額度錯誤、一般錯誤與限速的區別，以及本站校正時間、最近七天視窗、缺價、Claude 快取與推理 token 的計價。保留原案例 ID。新增內部人工驗收 `SystemManagement.AiSettings.quota-recovery`，涵蓋校正、門檻去重、台灣時區、雙站隔離、各入口防護、文章匯入及網站偵測命名的續跑、助理背景驗證、真實供應商錯誤、寄送與 RWD。本次以獨立記憶體資料庫、假供應商及記錄式排程執行 `sandbox/ai-usage`，結果通過。新的回歸斷言涵蓋重複評估只建立一次警示、重新校正可再次警示、恢復後只排入原匯入批次一次，以及只處理待處理列。SQL Server、實際寄信與 Hangfire 伺服器驗收仍待執行。

## 2026-12-09 LINE Pay 稽核型別編譯衝突修正

LinePayDiagnostics 位於 Application.ThirdParty，未限定的 AuditLog 被解析為同層 Application.AuditLog 命名空間，造成 CS0118。改用 AuditLogEntity = EtheriT.Coker.Core.Models.AuditLog 明確指定既有 Entity，不改資料表或金流流程。MVC 已引用 Application 且檢測檔已有正確 ThirdParty using；畫面其餘新增型別找不到的錯誤可能為 Application 編譯失敗後的連帶結果，不在 MVC 複製型別。原 linepay-v4-contracts ID／executor 保留並補編譯回歸說明。僅靜態引用及 diff／JSON 檢查，未 build、test 或金流呼叫；請使用者於 VS 重新編譯 Application、MVC、Public，再執行既有隔離檢測。編譯可能還原套件並寫入 bin／obj，耗時依環境，不能宣稱八筆錯誤已經編譯驗證排除。無 Migration／bundle。

## 2026-12-09 LINE Pay V4 與全流程觀測

LinePayAppService 全部七處呼叫切換 V4（付款請求、前台與後台確認、取消授權、狀態查詢、退款、明細），前台 Request／Confirm／Cancel、後台操作及取消訂單接續 Check／Refund 均經共用 LinePayApiClient 與追蹤邊界。使用每個 HttpRequestMessage 獨立標頭、UUID 與實際 JSON／query 計算 HMAC，不再改共用 DefaultRequestHeaders；維持現有 Sandbox／正式主機設定。未新增未使用的 capture／regKey 扣款業務。

Request／Confirm／Package／Products DTO 的金額、費用、數量、單價改為 JSON 數值，CustomDtoMapper 同步維護。Confirm 與付款明細 DTO 接收 paymentProvider；TSP／EPI 保存於每次 API 回應紀錄，不新增訂單欄位。交易與退款編號仍用字串。全額退款省略 refundAmount；Void 不再建立付款商品資料，避免無故增加 RepayTimes；取消回呼改用已匹配本站訂單的內部 ID，避免帶日期／重付尾碼的外部 orderId 解析失敗。空退款明細不再索引例外；未知錯誤碼保留文字，不 int.Parse。已付款再次確認不重送 Confirm 或再次寄信，但未新增跨程序並行鎖，不能宣稱同時回呼已完全序列化。

LinePayDiagnostics 沿既有 AuditLogs 保存 ServiceName=LinePay、MethodName=入口、CustomData=追蹤編號，Parameters 包含站台／內部訂單／外部訂單／交易編號，ReturnValue 包含事件／階段、金流結果、清算單位及安全細節。API 記錄方法／路徑／主機、金額幣別、HTTP 狀態、耗時、returnCode、遮蔽後 returnMessage；另外記錄流程開始／完成、回呼、訂單狀態更新、寄信結果與本地例外型別及堆疊。追蹤編號在每個獨立入口產生，取消訂單內部接續步驟共用；不同入口以訂單／交易編號關聯。無回呼就沒有回呼紀錄，不能宣稱可取得 LINE Pay 畫面上所有錯誤。

紀錄使用獨立 DbContext，不能提交呼叫端尚未儲存的訂單；不記原始封包、HTTP 標頭、金鑰、簽章、付款 URL／Token、regKey、商品或客戶個資及例外訊息。外部文字有長度與遮蔽處理。稽核保存失敗只向既有 ILogger 寫入安全摘要，不讓 Log 故障改變金流結果；主機是否持久保存 ILogger 仍由部署設定決定。沿既有稽核頁權限及站台隔離查看，未另開對外讀取 API 或畫面。

明確 API 拒絕與逾時／HTTP／無效 JSON／缺回傳碼的未知結果分開；未知結果不自動重送，不因網路失敗直接將付款標成失敗，人工先查狀態再決定後續。金流成功後本地更新／寄信失敗保留成功回應與失敗階段供追查。沒有新增補償扣退費或自動重試。

新增 OrderManagement.Index.linepay-v4-contracts，綁 sandbox/linepay-v4 與 BackofficeSandboxLinePayChecks：在既有獨立 InMemory 容器內使用正式 Mapper／DTO／ApiClient／Diagnostics，加不連外的 HttpMessageHandler；斷言所有已使用端點的簽章與 query、數值、空 Void／全額退款、19 位交易編號、EPI／TSP 解析、原始拒絕原因、HTTP／逾時／格式異常未知且僅送一次、敏感資訊不記錄、稽核獨立儲存不提交業務變更與稽核保存故障不改付款結果。此 executor 依既有訂單頁功能範圍篩選，不建立客戶交易、不連網、不寄信。尚未執行，不能當作 LINE Pay、SQL 或瀏覽器通過。

維護原 OrderManagement.Index.payment 人工規格及來源，補各入口、跨站／權限、取消訂單、重複回呼、未知結果、日誌權限與敏感資訊、本地故障和舊 V3 交易後續操作。未綁 executor 的外部人工規格仍只保留內部，不列自動通過數。Online Sandbox 固定回傳 TSP；假回應 EPI 解析斷言不等於真實 EPI 交易已驗證。

本輪僅修改上述 Application 共用來源、六份 LINE Pay DTO、Mapper、Diagnostics 執行器／清單及本文件，並做靜態閱讀、直接引用、JSON／唯一 ID／executor 與 diff 檢查。沒有執行 build、test、restore、bundle、Migration、實際 HTTP 或資料庫寫入；不需要 Migration 或 bundle。工作區同時存在的 GrapesJS／產物變更不是本輪修改，保留不動。

請在 Visual Studio 手動編譯並重啟 MVC 與 Public，或在 Repository 根目錄手動執行：

- dotnet build src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj
- dotnet build src/EtheriT.Coker.Web.Public/EtheriT.Coker.Web.Public.csproj

兩條命令會編譯共用相依、可能自動還原套件並寫入 bin／obj，可能較久、時間依環境，本次未執行。編譯後在適用站台的後台功能檢測執行「LINE Pay 付款與錯誤紀錄」，再由使用者依原 payment 規格在隔離金流沙盒手動驗收。檢查既有稽核紀錄中 ServiceName=LinePay，以 CustomData 追蹤編號或 Parameters 的訂單／交易編號關聯事件，核對成功／失敗原因及遮蔽；不以人工執行真實金流檢測作為本輪已驗證結果。


## 2026-12-08 商品工作 EF 設定編譯引用修正

Add-Migration前置編譯出現多筆找不到AssistantProductOperations與CancellationToken成員的錯誤。唯讀核對目前CokerDbContext來源已有DbSet，但現有EF參考組件仍為12/7且確實沒有get_AssistantProductOperations；Core已更新。追查新AssistantProductOperationConfiguration發現User實際宣告在EtheriT.Coker.Web.Core.Models（儘管檔案放Core/Models），新設定只有Core.Models引用，缺少正確User namespace；原AssistantChatConversationConfiguration已有兩個引用。補上相同namespace，保留原DbSet及資料表／外鍵設計，不用替代資料儲存或變更Migration。

BackofficeSandboxAssistantProductChecks沿既有sandbox/assistant-engine接收獨立box，檢查實際EF模型包含AssistantProductOperation、Revision並行設定及真正User／Website外鍵。呼叫端BackofficeSandboxAssistantEngineChecks及原engine-lifecycle案例同步維護。只修改上述設定檔、兩個檢測來源、清單與本文件；未build／test／restore／Migration／更新DB／bundle，不能宣稱34筆錯誤已全部經編譯排除。

使用者可於根目錄手動執行dotnet build src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj，或在VS建置方案；會編譯相依專案、可能還原套件及寫入bin／obj等產物，耗時依環境。編譯成功後再執行既定AddAssistantProductOperations Migration建立指令；本次無新增schema設計及前端修改，不需另改Migration名稱或重跑bundle。

## 2026-12-08 商品小助手：預覽確認後實際建立

本節取代下方同日「附圖新增商品先辨識並整理草稿」的階段限制。product.draft仍先以嚴格結構整理圖文及追問，完整資料才產生十五分鐘有效、綁定商品工作與Revision的預覽。最後一則助理回覆須對上伺服器預覽；自然語言確認以獨立JSON意圖分類，修改／新商品／取消／一般問題分流，模型或照片的OK字樣不能直接授權。商品資料、幣別及規格選項用本站現行設定；不確定資訊與未支援欄位要求仍追問。可維持單一商品，不強迫固定規格名稱。名稱／簡介／說明／型號及版面區段均有長度與結構限制，重複JSON欄位、額外欄位與負值拒絕。

新增AssistantProductOperation Entity／EF設定與DbSet，使用資料庫耐久工作保存不可變確認版本、商品ID、逐照片checkpoint與畫布完成狀態；不手寫Migration。原始圖片只引用同站本人對話中保存的附件雜湊，不複製Base64到工作表。預覽與圖片GET有登入、當前站台本人、新增商品資格、對話未到期、選圖索引與預覽版本檢查，CSP與HTML編碼防止模型文字成為腳本。完整預覽包含全部文案、價格庫存及實際生成的可編輯版面；使用安全Bootstrap結構，不接受模型任意HTML／JS。

AssistantProductCreator沿既有ProductAddUp、Specification.TypeAddUp／SpecAddUp、uploadMediaFiles、SetCoverImage及ImportConten完成真實儲存。商品與規格先同一SQL Serializable交易建立未上架商品，商品ID與工作同交易提交；每張照片獨立交易與checkpoint，重試跳過已成功照片；封面、畫布與最終上架各階段再查當前站台、操作者及有效對話請求。交易在EF ExecutionStrategy內支援既有SQL重試設定。權限不由模型或來源知識授予，新增缺少的規格另驗SpecSetting.CanCreate，名稱重複不任意選ID。畫布、圖片完成之前不開放上架。最終儲存成功才回覆已建立；中途失敗保留商品ID及未完成階段，重試同一件商品。回覆遺失先回傳耐久工作結果，不將已建立商品重新當成草稿寫入。既有商品工作不接受直接更換資料，改既有商品仍經原管理頁；新商品需明確開始另一件。

FileUpload共用服務對單張PNG／JPEG／WebP原圖產生原圖、壓縮圖、縮圖後沿既有SaveImage／FileBindMore流程；尺寸政策與FileListManager一致（顯示圖依寬度500／800／1000及品質50／70／80，縮圖300／90），舊前端三檔不再次產生。SQL交易不涵蓋實體檔案系統：失敗照片可能留下未綁定的實體檔，不能宣稱跨SQL與磁碟完全原子；已成功的照片checkpoint不重傳。商品不會因刪除對話或清理工作而刪除。既有每日對話保留工作增加有界清理：超過對話保留期且沒有有效或執行中對話的商品工作才刪除，不刪商品或媒體。模型／HTTP／SQL／瀏覽器與磁碟故障恢復仍需隔離環境驗收。

沿sandbox/assistant-engine新增BackofficeSandboxAssistantProductChecks實際呼叫Parse／Missing／Control／SamePreview／Canvas及ProductImageVariants，核對完整資料、站台價格選填與幣別精度、庫存、封面、未確定資訊、嚴格JSON與編碼、確認上下文及記憶體圖像三尺寸。沿sandbox/assistant-history增加過期孤立工作清除及有效租約保留；沿sandbox/ai-activity增加完成／部分完成安全狀態投影。未執行，不代表SQL或模型已通過。清單保留原image-product-draft ID改為完整預覽確認與建立的內部人工驗收，另新增image-product-new-spec記錄SpecSetting依賴、撤權及跨站隔離；沒有將人工規格列入自動通過數。

本輪檔案對照（保留同工作區原有其他變更）：

| 檔案 | 本輪修改目的 |
| --- | --- |
| Core/Models/AssistantProductOperation.cs | 新增耐久商品工作資料與幣別、確認版本、階段結果 |
| EntityFrameworkCore/Configurations/AssistantProductOperationConfiguration.cs、EntityFrameworkCore/CokerDbContext.cs | 新表mapping、所有人／站台FK、並行控制與索引、DbSet |
| Application/FileUpload/ProductImageVariants.cs、FileUploadAppService.cs | 共用單張原圖三尺寸產生並沿標準綁定保存 |
| Application/BackgroundJob/AssistantChatRetentionWorking.cs | 既有排程分批清理到期孤立商品工作 |
| MVC/Services/Ai/AssistantProductDraft.cs | 嚴格圖文草稿契約、缺漏判斷、完整摘要與安全畫布 |
| MVC/Services/Ai/AssistantProductWorkflow.cs | 追問、確認、版本／幣別過期與結果恢復；確認分類只看本次輸入文字，不帶文件擷取內容 |
| MVC/Services/Ai/AssistantProductCreator.cs | 沿業務服務分段交易建立、逐圖checkpoint、錯誤續作 |
| MVC/Controllers/api/AssistantProductsController.cs | 所有人及資格保護的完整預覽與照片 |
| MVC/Controllers/api/AssistantChatController.cs、Services/Ai/AssistantEngine.cs | 商品工作路由、延續與實際執行狀態 |
| MVC/Services/Ai/AssistantModelTransport.cs | 商品結構輸出的有界token／context預算，其他呼叫保留原預設 |
| MVC/Program.cs、wwwroot/js/AssistantChat.js | scoped服務註冊與固定本站預覽按鈕，仍需產生min資產 |
| MVC/Services/Ai/AiObservationService.cs | 安全顯示商品整理、待確認、部分完成、完成與取消 |
| MVC/Diagnostics/BackofficeSandboxAssistantProductChecks.cs、BackofficeSandboxAssistantEngineChecks.cs | 新增正式草稿／圖片契約斷言並接既有executor |
| MVC/Diagnostics/BackofficeSandboxAssistantHistoryChecks.cs、BackofficeSandboxAiObservationChecks.cs | 清理租約及實際結果投影斷言 |
| MVC/Diagnostics/backoffice-cases.json、本文件 | 更新完整流程、新規格依賴與人工／自動驗證界線 |

執行前須由使用者在Repository根目錄建立及套用Migration：

- dotnet ef migrations add AddAssistantProductOperations --project src/EtheriT.Coker.EntityFrameworkCore --startup-project src/EtheriT.Coker.Web.MVC --context CokerDbContext
- dotnet ef database update --project src/EtheriT.Coker.EntityFrameworkCore --startup-project src/EtheriT.Coker.Web.MVC --context CokerDbContext

第一條產生Migration／Snapshot並可能編譯還原及寫bin／obj；請檢查Migration僅含預期新工作表，避免將既有未套用模型變更一併帶入。第二條改變資料庫schema，未執行。新表不搬移既有商品；未套用前新版聊天與保留工作不可使用。MVC目錄手動npm run create-bundles更新AssistantChat.min.js（實際license前置、yarn && gulp buildDev，可能下載依賴、改lock與大量產物並監看）；再由VS編譯重啟。以上均可能較久，實際時間依環境。此輪僅靜態閱讀、引用、JSON／JS語法與diff檢查，不執行build／test／restore／bundle／Migration／HTTP／模型／DB寫入。

## 2026-12-08 附圖新增商品先辨識並整理草稿

AssistantChatController原工具路由／Feature修正會移除Images，且prepare.create直接可信摘要回覆而略過最終模型，造成附商品照片也只得到表單按鈕。本次RoutingMessages保留最近五則圖文，Feature修正同樣保留本回合圖片；正式答案仍使用原完整chatMessages，沿現有附件驗證、歷史、AssistantModelTransport／Gateway圖片契約與Ollama vision檢查，不增加OCR或外部目的地。

AssistantEngine新增product.draft非寫入工具，優先處理新增／附圖商品資料需求；Tool目標固定ProductList，偽造Article拒絕，Execute仍重新讀本站、版本、開關、角色檢視及CanCreate。ProductDraft有資格才回有限來源Steps／Fields／ServerRules／DescriptionGaps，不帶長測試與原始碼、不提供導頁按鈕，NeedsModelAnswer要求實際進最終圖文模型。無資格blocked保留可信拒絕，不讓模型改寫。若舊路由仍回prepare.create且本回合使用者確有圖片，後端安全轉為draft；只含歷史圖片但本次純文字明確開表單不套這個fallback。prepare.create明確空白表單交接仍保留。

Draft提示區分圖片標示、人工提供、AI文案與不確定項，不猜售價／庫存／模糊成分數字或把背景日期當產品資料。依已提供資訊及來源追問，不固定商品類型／規格，不重問已答內容。Controller避免把整份來源工作流重複塞進草稿提示。此階段僅聊天草稿，不寫入商品／規格／媒體庫／畫布，OK亦不可假稱建立成功；真正確認後交易式建立尚未接入。執行紀錄投影新增商品草稿整理／圖片與資料整理中，不寫成已建立。

BackofficeSandboxAssistantEngineChecks沿sandbox/assistant-engine新增圖片仍在實際路由輸入、舊附圖handoff轉draft、無圖／舊圖不影響明確表單要求、已授權草稿必走模型回答、無新增權block、來源證據／無導頁、錯功能目標拒絕等斷言。AiActivityContracts沿原executor補草稿metadata投影。這些為隔離工具與輸入邊界，未執行、不聲稱實際模型讀圖通過。

清單沿engine-lifecycle／safe-run-metadata更新，新增SystemManagement.AiSettings.image-product-draft內部人工驗收（requiredFeatures AiAssistant／ProductList、無executor、不計自動通過數），以實際照片比對辨識與多輪追問、模糊字不猜、權限撤銷、圖片能力失敗、OK不誤報存檔及無業務寫入。舊聊天窗中無條件新增即導頁的人工步驟改為明確要求空白表單；不移除原ID。

只靜態閱讀、JSON唯一ID、直接引用與diff檢查，未build/test/restore/模型/HTTP/SQL；依AGENTS不自行執行。使用者於VS重新編譯並重啟MVC，或根目錄手動dotnet build src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj（可能自動還原與寫入bin／obj，耗時依環境），再以新對話附上兩張產品照片要求整理資料，確認不只回表單。未改JS、DB schema及Parallel，不需bundle或Migration。此修正完成圖文草稿路徑，不宣稱自動建商品與畫布儲存已完成。

## 2026-12-08 觀測頁補回缺口排除與重比對，修正父層分類

前次移除審核表單時一併移掉了缺口處理入口。Knowledge每筆缺口現在提供「重新比對」「排除此項」（只給CanUpdate）；只有隱藏識別欄位，沒有審核、替代功能或規則編輯。沿Coker.AiManagement.UpdateKnowledgeGap及既有postKnowledgeForm取得新防偽token，不直接fetch、不繞過共用元件。Controller沿CanReview、目前站台／本人、Token與防偽驗證；status與update統一補featureName／featureKey，讓自動重分類後標題與隱藏分類一致。

Knowledge.js共用apply處理按鈕回應與輪詢；操作中停用本筆按鈕、不採用舊輪詢，保存成功toast、排除原位移至歷史，不跳頁。409讀取最新狀態供再操作，不自動覆寫新版本；pagehide終止所有請求。IgnoreOwnGap保留歷史原因並標dismissed，背景ShouldRecheck不重新排入，不更動部署認知、網站設定或其他人的需求。

圖中剩餘缺口仍綁ProductManagement父層，原分類器只重配unclassified，因而沒有用到ProductList來源。NeedsFeatureMatch改按候選定義Parent關係辨識真正父層，父層與未分類都重配到有Action的操作頁或獨立Detailed診斷能力；不是硬編商品關鍵字，也不誤改cart.visibility這類無畫面但有規則的能力。來源已移除的身份不任意重配。現存父層engineering缺口會在同步時重新排比對，即使父層定義本身未改。真正缺少描述仍留工程缺口，不強制結案。

BackofficeSandboxAssistantEngineChecks沿原executor補父層／葉節點／獨立診斷／已刪來源的匹配邊界、父層候選拒絕、父層舊缺口重排，以及正式隔離記憶儲存排除後同步仍dismissed／保留歷史原因／其他操作者不能排除；原舊worker token不能覆寫的斷言保留。清單沿engine-lifecycle與內部人工觀測頁驗收更新ID不變。

只靜態閱讀、JS語法、JSON與diff檢查；未build/test/模型/HTTP/SQL/bundle，不宣稱實際點擊或模型重分類已通過。使用者VS重新編譯重啟MVC，於src/EtheriT.Coker.Web.MVC手動npm run create-bundles（既有license前置及yarn && gulp buildDev，可能下載套件、改lock、大量產物及監看，耗時依環境）。無Migration。手動驗證排除移至歷史、重整後仍排除、重比對可更新父層分類、無更新權不能操作、錯誤不跳頁。

## 2026-12-08 系統認知還原為觀測頁，移除人為版本核准

本節取代先前「版本複核／人工結案」設計。Knowledge只呈現AI已了解的功能用途、操作來源、可回答範圍與具體描述缺口；移除啟用認知、替代功能、維護備註、確認版本與逐項檢測免責文字。功能檢測仍由原診斷頁負責，觀測頁不把來源盤點當成實際操作證明。既有網站及使用者AI設定／權限不變。

AssistantKnowledgeRegistry.Active／Current／Blocker採目前部署定義與依賴，DB觀測快取不再作為核准開關。來源刪除與依賴循環仍阻擋，權限與版本上限仍由AssistantEngine.Available／Filter及業務API逐次檢查；不是把來源知識當作授權。Synchronize遷移舊review／suspended／Replacement／自動說明為目前來源觀測，透過既有DB記憶修訂保留歷史；相同來源不新增能力修訂。保留啟動／每日背景整理，Active不掃Repository、不每次對話重建索引，來源分析仍為部署資源Lazy索引。

舊缺口依主題與來源版本自動排入既有耐久佇列，不需人按確認。完成來源比對：covered且有足夠可引用依據自動resolved，真正不足為engineering；認知結案不增工具／業務操作。未分類歷史先由模型對應已存在Key，拒絕虛構功能，再對照其實際流程；舊AI草稿不當人工需求。只因概述不完整不能新增無主題假缺口。新回報按站台／本人／功能／主題穩定去重，不以整個部署版本建立新key；舊資料不刪，來源變更自動重比對，已忽略／正在處理不覆寫。同來源工程結果不反覆排程，服務失敗至少五分鐘後才允許在後續整理重排。工作保留token租約及同站本人隔離。

AssistantKnowledgeWorking整理完成立即排Scan，原每分鐘回收排程仍在。Knowledge GET只安排既有Scan、不在讀頁面時執行全系統Synchronize或爬碼；手動重新整理認知仍排背景工作。舊ReviewKnowledge POST保留授權與防偽後回410，舊人工complete／engineering命令不可重新建立審核流程。未對外寄通知或建立外部工單。

Knowledge.js沿Coker.AiManagement.KnowledgeGapStatus輪詢本站本人已列出的工作；結果原位更新，resolved移至已處理紀錄，textContent輸出、不跳頁，不提供規則填表。畫面仍引用Knowledge.min.js；來源分析器新增DescriptionGaps給模型及畫面共用，不在View寫死商品缺口。未改模型供應商或DB schema。

BackofficeSandboxAssistantEngineChecks沿原sandbox/assistant-engine移除過時的手動核准斷言，新增live定義自動採用、舊旗標遷移、來源移除／循環依賴、實際儲存的舊審核佇列自動遷移、同來源不重排與未分類匹配拒絕虛構Key。既有網站版本、父層開關、角色檢視／新增權及資料隔離斷言保留。backoffice-cases.json沿engine-lifecycle重寫步驟與預期，觀測頁驗收維持內部人工案例，不加空executor或通過數。

本輪僅靜態閱讀、引用、JSON唯一ID、JavaScript語法與diff檢查；未build/test/restore/bundle/HTTP/模型/SQL，不能宣稱自動排程或模型結果已通過。使用者在VS編譯重啟MVC，並於src/EtheriT.Coker.Web.MVC執行npm run create-bundles；實際會先處理DevExtreme license，主流程yarn && gulp buildDev，可能下載套件、改lock、生成大量資產並持續監看，耗時依環境。無Migration。驗收頁面不再有審核表單，背景自動處理舊缺口、完成後移入歷史，聊天仍按當前站台／角色權限運作。

## 2026-12-08 比對仍列工程補充：舊草稿與來源範圍

確認目前商品分析僅列主要路徑且Limits概括動態規格／價格／圖片未展開；背景比對又將舊AI建議作confirmedNote傳入，容易擴大一般新增流程需求。AssistantGapVerification.OperatorContext排除既有AI建議前綴草稿（不刪資料），真正人工說明以operatorContext保留。提示分一般新增主要路徑與明確要求的細部限制，不能因全部業務分支未展開就認定一般流程不存在，也不強制covered。

BackofficeWorkflowCatalog根據現有來源標記補入規格價格庫存傳遞、站台價格選填與無庫存管理時null儲存規則；規格template required標Conditional，不再呈現成永遠必填。各描述僅在對應標記存在時加入，保留無法解析來源與未展開圖片限制的真實邊界，來源版本升v2。加來源片段供工程追溯。來源變更須依既有認知版本審核流程複核，不自動啟用。

比對結果遇needs-review／definition-changed／not-indexed改待複核功能版本，不列工程缺描述；畫面增加對應功能狀態錨點，由使用者主動查看。來源真正缺少、模型判定未涵蓋仍保留工程補充，不掩蓋。更新舊紀錄需重新比對，不宣稱已完成任何實際新增操作。

BackofficeSandboxWorkflowChecks沿product-workflow加入真實打包來源規格／價格／庫存與獨立template欄位回歸；AssistantEngine沿既有executor加入舊草稿排除／人工文字保留。清單維持原ID。僅靜態閱讀、JSON與diff檢查，未build/test/模型/HTTP/SQL；此次未改JS或schema，不需bundle或Migration。使用者重新編譯重啟MVC、更新認知後先複核商品列表新版本，再重新比對需求；實際模型判定仍需驗證。

## 2026-12-08 認知需求改為人工確認與工程描述補充

Knowledge待辦移除產生建議／捨棄草稿操作，改由重新比對需求啟動既有耐久背景工作。AssistantGapVerification回傳契約改成outcome（covered／engineering）與150字摘要；來源具備且無阻擋才可待確認已涵蓋，模型不能直接宣告verified或結案。已涵蓋呈現固定白話確認句；不足描述交工程師補充，不泛列下一步、不請操作人員爬JS或整理規則。既有失敗安全分類及背景租約／版本衝突保留。

Registry新增ConfirmOwnGap：僅允許待確認的狀態、同站本人、合法key／Token；結案再核對部署定義＋來源流程指紋及當前阻擋狀態，來源變更須重比對。人工完成使用human-confirmed，與既有自動resolved及操作測試verified區別；不新增工具能力。判斷不符合或缺描述可確認列內部engineering工作，保留需求、工程缺口、關聯功能及版本。不是外部工單／通知，不假稱自動轉交人員。工程補齊後按重新比對再送確認。沒有新增資料表，沿既有DB記憶JSON與修訂，舊待補資料重新比對才取得新結果。

Knowledge.cshtml將分類／摘要及選填補充收合，提供可展開的已辨識流程（不呈現來源路徑），依狀態顯示確認結案或工程待補按鈕。Knowledge.js沿Coker.AiManagement既有請求，無頁面跳轉，儲存toast、輪詢更新按鈕；修改內容後不准用舊分析結案。仍引用Knowledge.min.js，不手改generated資產。

BackofficeSandboxAssistantEngineChecks沿sandbox/assistant-engine增加有效／非法模型判斷，以及真實隔離記憶儲存的人工結案、來源過期／併發／跨站拒絕與工程待補轉換，清單沿原engine-lifecycle。只靜態閱讀、JSON／JS語法及diff檢查；未build/test/模型/HTTP/DB寫入，未執行新增斷言。使用者手動編譯重啟MVC並在MVC目錄執行npm run create-bundles（實際precreate-bundles處理license，主流程yarn && gulp buildDev；可能下載套件、變更lock及大量產物並監看，耗時依環境），之後重測確認。無Migration。

## 2026-12-08 需求建議接入已掃描來源認知

SuggestKnowledgeGap原只提供key/name，且提示固定要求需要補充，故商品已有來源流程仍要求人工列欄位。現在按已保存的FeatureKey讀取認知狀態／阻擋原因，AssistantGapSuggestions.Input附BackofficeWorkflowCatalog.AiEvidence（與驗證使用相同來源投影），含部署指紋、步驟、欄位、服務限制、分析範圍與非執行證明。只為合法目前關聯功能提供來源，不自動猜分類借用來源；改分類後提示先確認分類再重生建議。模型提示分已知／尚缺／下一步，優先現行來源、辨識舊AI備註，不要求人工重整已知JS/API。固定「詳細規則仍需確認」改依當前鏈結狀態說明。草稿仍須確認，不能授權或自動結案。

BackofficeSandboxAssistantEngineChecks沿原executor新增實際商品來源輸入及未分類／非法分類隔離斷言；清單沿AiManagement.Knowledge.engine-lifecycle維護。只做靜態閱讀、JSON及diff檢查；未build/test/模型呼叫/bundle/DB寫入。重新編譯並重啟MVC後，於已關聯商品列表的待辦重按產生AI建議，確認具體列出已有流程／必填規則，缺漏限來源尚未展開項，不擴張行銷搜尋需求；模型輸出仍需實測，不宣稱已通過。此次無JS或schema變更，不需bundle／Migration。

## 2026-12-08 補齊需求分類階段的契約回歸

最新保存結果（2026-12-08 11:04 UTC+8）已執行前次修正，失敗移至planning斷言。追查CanvasAiIntent發現RuntimeContext情境先呼叫獨立intent分類，既有fixture將其捕捉但前次僅排除UiMessageReview，因此誤當plan；不是模型或連線問題。

BackofficeSandboxAiPlannerChecks依實際context辨識三階段：plan須有Scope，intent須有InitializerTargets及SelectedAncestors，ui-review沿UiMessageReview。每次呼叫必須恰落一個階段，各階段都須有覆蓋；intent核對多語分類及禁止操作契約、真實owner與祖先結構，且不含HTML、核定計畫、來源知識與重試回饋。LastPlanContext／LastPlanSystem同步只取plan，保留原規劃與語言審查安全斷言。沿provider-contracts既有executor更新清單，不略過失敗。

只靜態檢查來源、JSON及diff；未執行build／test／bundle／Migration，不能宣稱執行通過。正式服務未修改。使用者編譯並重啟MVC後按「複測未通過項目」驗證；此次無前端資產或資料庫變更。

## 2026-12-08 畫布規劃與回覆語言審查測試分流

唯讀讀取最新本站檢測結果，provider-contracts最後失敗定位AiCanvasPlannerChecks末尾systems.All斷言，不是上游連線或新的背景中斷；該輪已跑完57頁。fixture捕捉所有模型請求，末尾卻要求每次含user's language與ValidationFeedback，混入LocalizePlanMessage的專用ui-review。正式程式明確在ui-review排除規劃／重試指令，原斷言與這項安全設計相反。

只修改Diagnostics/BackofficeSandboxAiPlannerChecks.cs：先確認systems/context成對且非空，再按UiMessageReview分階段。規劃／重新規劃保留原跨語言與ValidationFeedback契約；語言審查新增獨立斷言，必須FINAL UI LANGUAGE PASS／Do not return operations，Html=null、History空、無ValidationFeedback／ResourceKnowledge／RejectedProposal，ApprovedPlan只保留摘要／動作metadata，html及styles/textStyles為空。不刪除檢測或放寬正式畫布修改防護。backoffice-cases.json沿SystemManagement.AiSettings.provider-contracts（原executor）補同一回歸規格。

此次不改正式生成流程、供應商、模型、DB或前端。只做靜態閱讀、最新錯誤比對、JSON及diff檢查，未build、test、bundle、模型、SQL或HTTP操作。使用者於Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"（可能還原套件並寫bin/obj，耗時依環境），重啟後可按複測未通過項目驗證此案例；無bundle／Migration。未執行斷言，不宣稱已通過。

## 2026-12-08 Windows結果替換被拒絕的實際回歸

唯讀讀取本站新結果Errors，已取得SystemDiagnostics.Backoffice.background-storage的實際UnauthorizedAccessException：FileSystem.MoveFile／BackofficeResultStore.SaveAsync，在DiagnosticsBackgroundRegression保留舊快照reader時重現。先前只有Read|Delete加Move(overwrite)不足以支援這個Windows情境；此節修正該實際保存失敗，不清空或修改既有結果。

BackofficeResultStore.OpenSnapshot維持FileAccess.Read，分享改ReadWrite|Delete；不給reader寫入權。PublishSnapshot對既有目的檔採File.Replace(temporary,path,null)，首次則File.Move，不用Delete後Move、不略過錯誤、不改資料夾權限。仍是同目錄暫存檔與完整JSON原子發佈，保存失敗仍由背景工作中止並留內部原因，避免偽裝成功。

DiagnosticsBackgroundSandboxChecks保留可重現的開啟reader→正式SaveAsync→讀舊完整快照／新完整快照斷言，另確認reader不可寫。backoffice-cases.json沿原background-storage／sandbox/diagnostics-background維護回歸要求，未新增空測試。此輪未執行測試，不能宣稱Windows修正已在使用者環境驗證通過；需重跑同一案例確認。

僅靜態讀取既有錯誤紀錄、來源／直接引用、JSON及diff檢查；未build、restore、test、bundle、SQL或HTTP寫入。使用者於Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"（可能還原套件並寫bin/obj，耗時依環境），重啟後重新檢測。無JS與schema變更，不需bundle或Migration。

## 2026-12-08 兩項斷言失敗與背景中斷診斷

唯讀檢查本站49本人1的App_Data/BackofficeDiagnostics/49-1.json，定位兩筆實際Errors：authorized-system-context的Instructions斷言失敗，以及source-inventory的文章／標籤／目錄鏈結斷言失敗。舊結果未保存整批中斷例外，因此不能以這兩筆直接判定18/57中斷原因，未修改或清除該結果檔。

BackofficeSandboxAssistantSystemChecks原用未跳脫中文比對JsonSerializer輸出的JSON，造成文字編碼誤判；改為核對提示確實附上完整序列化context，並解析JSON驗證店家介紹，保留權限／未讀取資料／來源不洩漏斷言。BackofficeSourceInventory原讓服務／DTO扇出先耗盡每頁48份限制，唯讀追蹤可見文章缺Article/AddUp請求來源，雖然Article服務存在；改按來源類型優先處理View→頁面JS→Coker請求→API→Service→DTO，不增加上限或移除鏈結斷言。再以唯讀來源追蹤可定位文章／標籤／目錄的新增請求與服務；這不是編譯後執行器通過。BackofficeSandboxWorkflowChecks失敗資訊補功能及API／service旗標，只保存在內部Errors。

另在BackofficeResultStore找到Windows讀寫競態風險：Load原File.ReadAllTextAsync的讀取分享方式可能擋住Save的File.Move覆蓋，頁面輪詢同時保存就可能中斷整批。改成FileStream讀取允許Read|Delete，JSON從固定舊handle讀到完整快照，新查詢讀新版，仍使用既有暫存檔原子替換。這是獨立可重現的原始碼問題，但缺舊例外，不能宣稱就是本次中斷根因。

DiagnosticsBackgroundJob將頁面runner層的非取消例外轉成該頁BasicFailed與CasesSkipped，保留內部錯誤後繼續下一頁；不將未跑操作標通過。權限及範圍檢查仍在外層每頁執行，未放寬；取消、逾時、計畫不一致與保存失敗仍中止。DiagnosticsWork新增內部FailureStage／FailurePage／InternalError，記錄下次中斷的精確位置，Status API沿既有明確投影不回傳這些欄位。對外訊息只區分權限無法確認、計畫、保存與瀏覽器環境，不露原始碼或例外。

DiagnosticsBackgroundSandboxChecks沿既有sandbox/diagnostics-background新增正式FailedPage轉換、不可修改原計畫／不可外洩錯誤、內部中斷資訊保存，以及在獨立暫存目錄持有正式OpenSnapshot讀取handle時原子替換的回歸斷言。backoffice-cases.json維護原authorized-system-context／source-inventory／background-storage案例，未新增文字空案例或修改客戶資料。

僅做靜態閱讀、唯讀檢測錯誤／來源追蹤、JSON與diff檢查；未build、test、bundle、HTTP或SQL寫入，未執行新增斷言。請使用者在Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"（可能還原套件與產生bin/obj，耗時依環境），重啟後重新檢測。此次不需bundle或Migration。若仍中斷，新的內部階段與例外可進一步定位，舊通用訊息無法回推。

## 2026-12-08 全後台來源初始化與文章／標籤／目錄鏈結

本節擴充先前僅ProductList的適配器：BackofficeSourceInventory依整份嵌入檢測清單（本次63頁）及NavigationProvider部署選單入口初始化來源索引，非測試登錄的選單也做有界盤點；仍保留原功能檢測「尚未登錄」提醒，不能用來源索引取代案例。Shared workflow.For先用既有商品專用分析，再用共用盤點，不逐功能增加人工映射。Synchronize啟動／每日／手動更新先觸發全部索引；第一次讀盤點頁也會初始化，同一部署Lazy快取，編譯部署後由新的來源重建，不在每次對話掃Repository。

MVC csproj封裝Controllers、Views、來源JS、Services、Application與Shared的C#及共用分析器。排除min/vendor/devextreme、Grapes大包與bin/obj；單檔512KB、每頁48份來源上限。一般部署也能盤點，不要求Repository存在；來源路徑只由部署資源索引／檢測清單／程式中的固定連結建立，不接收使用者或模型路徑。讀View script/Partial與慣例腳本，追Coker模組、JS靜態API網址、DevExtreme View的Load/Insert/UpdateUrl、API注入的Service與DTO名稱，連到Application／Shared；API／Service優先避免DTO數量淹沒主鏈。這是靜態、模式式索引，不能承諾動態URL／反射／委派或所有業務分支都已解析。

欄位解析包含HTML placeholder／aria-label／附近中文label、required／maxlength、disabled與Razor條件，另讀DevExtreme AddFor Caption。沒有required宣告只表示未擷取到，不表示可空白；服務的中文Message／Error是可能的條件訊息，尚未逐按鈕定位，不可當所有操作共同規則。這次沒有改文章／標籤／目錄原有保存邏輯。盤點保留API與Service鏈結內部證據，頁面只顯示功能名、來源數／狀態、欄位與規則數，不顯示原始碼路徑、CaseId、方法名或內部識別。

Views/SystemDiagnostics/Backoffice新增來源初始化盤點卡，開始測試前即能查看，依Model.Pages的目前站台版本／功能篩選，不用平台身分擴大本站適用功能。_BackofficeResults對所有功能顯示對應來源資訊，不再硬編商品標題。已連結與待補追蹤是來源覆蓋狀態，非通過數；缺檔、過大或分析上限保留提醒。既有ScopeStamp／SourceVersions機制延伸到各功能，舊來源結果不能冒充新版結果。

AI knowledge.lookup在工具重新驗權後取得所選功能來源；不是只在商品頁放來源。一般上下文只放目前有權功能頁來源，避免一次將全後台塞進模型；待補需求背景驗證用各workflow自己的PageId讀同站本人歷史，不沿用ProductList固定ID。來源分析與操作能力契約分開，這次沒有把所有功能來源版本硬加到操作契約來一律停用既有工具；原商品來源契約保留，來源指紋持續影響檢測證據版本。來源盤點不授權新操作、不發布模型規則、不把完整後台當作已實測。

新增sandbox/workflow-inventory，綁SystemDiagnostics.Backoffice.source-inventory：實際讀整份部署清單並核對所有頁都有來源盤點，文章Article/AddUp→ArticleAppService.AddUp、標籤Tag/TagAddUp→TagAppService.TagAddUp、目錄Directory/AddUp→DirectoryAppService.AddUp必須有請求與服務鏈結；通用欄位限制／動態性、不支援名稱不可當路徑亦有斷言。已登錄executor但尚未執行，不列通過。文章／標籤／目錄與系統認知原案例只維護來源及人工驗收，沒有新增空案例沖銷缺口。

修改／新增：Diagnostics/BackofficeSourceInventory.cs（共用盤點）、BackofficeWorkflowCatalog.cs（全功能For與有界AI evidence）、BackofficeSandboxWorkflowChecks.cs與BackofficeSandboxChecks.cs（executor）、backoffice-cases.json（案例與來源）；MVC csproj（部署來源資源）；Views/SystemDiagnostics/Backoffice.cshtml與_BackofficeResults.cshtml（來源覆蓋）；Services/Ai/AssistantKnowledgeRegistry.cs（初始化觸發）、AssistantEngine.cs（選定功能lookup）、AssistantGapVerification.cs（功能歷史與文案泛化）。保留其他既有修改，不清DB、不產生Migration、不自動執行全功能測試。

僅靜態來源／直接引用、C#字串跳脫、JSON／唯一Id／來源與diff檢查。沒有build、restore、test、bundle、模型、SQL、HTTP或瀏覽器驗收，無法宣稱63頁全部鏈結或已可交付測試通過。使用者於Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"重新封裝來源，可能還原依賴、增大部署資源及寫bin/obj，首次初始化可能較久，耗時依專案而定。無JS與schema變更，本次不需bundle或Migration。重啟先看來源初始化卡再跑後台功能檢測，包含全功能來源初始化案例，最後更新功能認知並對文章／標籤／目錄需求重送驗。

## 2026-12-08 商品新增來源流程、規則與檢測證據共用

本輪完成商品新增這一條流程的來源分析器，不宣稱全後台通用掃描。BackofficeWorkflowCatalog透過MVC csproj封裝目前View、頁面JS、Coker Product請求、API、ProdAddUpDto、ProductAppService及分析器本身的原始碼，部署後不需要Repository或任意讀檔。以既定程式模式辨識開空白新增表單→畫面validity→Coker請求→API→商品服務→媒體後續階段；從原始HTML屬性擷取中文placeholder／aria-label、required、maxlength與動態／disabled條件，從服務guard擷取拒絕訊息。完整來源及已實作測試定義一起算SHA256，來源移除／模式變更不沿用舊完整宣告。這是有界靜態辨識，不執行程式、不遍歷任意目錄、不接收模型給定路徑。

_View BackofficeResults在商品列表顯示易懂的操作步驟、畫面欄位宣告、服務限制及分析範圍，不露原始碼路徑、CaseId或內部識別。可取得名稱必填／150字、簡介必填／3000字；這是畫面宣告，不能混作後端強制或所有動態條件。價格選填、動態規格、媒體限制及其他服務分支明示尚未完整展開。流程提到媒體是商品儲存後另一階段，不假裝商品服務成功就是全部操作成功。

既有backoffice-cases仍是唯一檢測清單，分析器讀取真正綁定executor的商品案例步驟／預期，不另建人工維護規則表。新增sandbox/product-workflow與ProductManagement.ProductList.source-workflow，實際斷言部署來源鏈結、required／maxlength、服務guard、商品核心executor，以及缺來源／欄位長度變更／不支援功能的結果。BackofficeTestCatalog.ScopeStamp納入來源指紋，BackofficeResultStore保存SourceVersions；舊結果缺來源版本或來源不同不採為新版證據。此結果仍為原本私有站台本人檔案，不另落規格或偏好JSON。

AssistantGapVerification接同一份來源流程、規則、部分可追溯片段及商品核心／規格檢測步驟；讀取本站本人歷史只投影時間、case標題／狀態，同來源且case executor／steps／expected一致才附上。不把歷史當作目前站台設定重新測過，不傳歷史Errors／原始堆疊或其他人資料。找到主要鏈結後可給具體依據並進待人工驗證，仍不自認已完成；沒有需求專屬實測就不標verified。一般聊天的SystemAiKnowledge／AssistantEngine也只對目前可用ProductList加入同一份有界來源資料，維持權限與站台篩選。來源／分析器變動納入ProductList認知指紋，需更新功能認知並對新版本複核；不因掃描而自動核准操作。

修改Diagnostics/BackofficeWorkflowCatalog.cs、BackofficeSandboxWorkflowChecks.cs、BackofficeSandboxChecks.cs、BackofficeTestCatalog.cs、BackofficeResultStore.cs、backoffice-cases.json；MVC csproj與Views/SystemDiagnostics/_BackofficeResults.cshtml；Services/Ai/AssistantCapabilityCatalog.cs、AssistantGapVerification.cs、AssistantEngine.cs、SystemAiKnowledge.cs。只有掃描與證據串接，不改商品原有UI、API或資料保存規則，不自動執行檢測，不在客戶DB新增後刪除。

僅來源／直接引用、JSON／唯一Id與diff靜態檢查；未build、test、bundle、模型、SQL／HTTP或瀏覽器驗收。需使用者於Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"（可能還原套件與寫bin/obj，耗時依環境），以將當前來源封裝並重啟。不需本次bundle或Migration。由使用者在檢測頁執行商品相關檢測、查看流程後，再更新功能認知／複核並將原需求送驗；來源掃描成功不列為商品完整功能通過。

## 2026-12-08 背景驗證失敗：本機JSON契約與摘要換行

截圖只能證明背景工作已執行並保存failed，舊程式把設定、連線、逾時、上游狀態及格式例外全部改成同一訊息，無法由既有failed紀錄還原根因。源碼發現兩個缺陷：AssistantModelTransport在self路徑丟失structured旗標，Parallel AiChatRequest.JsonOutput又有JsonIgnore，Ollama一般聊天未啟用format=json；AssistantGapVerification.Parse拒絕包含正常換行的合法摘要。

MVC AssistantModelTransport傳jsonOutput=structured，結構請求要求成功回應的X-Assistant-Json-Contract=1，否則回明確json-contract原因，不假裝舊Gateway已支援。Parallel.Core/Models/AiChatRequest.cs只開放布林JsonOutput選格式，OutputSchema、ContextWindowTokens、MaxOutputTokens仍JsonIgnore；Gateway/Controllers/AiController.cs對一般JSON請求回契約標頭，沿既有OllamaProvider將JsonOutput映射format=json，不改預設模型與資源配置、驗權或圖片／畫布限制。這兩個Parallel原始碼檔也須重新編譯啟動。

AssistantGapVerification允許摘要字串的換行／Tab，其餘控制字元、350字上限、重複／額外JSON欄位仍拒絕。失敗依階段／狀態碼分開保存可讀訊息：Gateway需更新、設定、授權、限流、逾時、連線、上游拒絕、JSON封裝或摘要格式、無效scope及認知比對。只記safe stage/code，不記APIKey、原始例外、模型全文或請求內容。狀態仍failed，不自動重送；舊失敗資訊不足無法反推，更新後需由使用者再次送驗。

Diagnostics/BackofficeSandboxAssistantEngineChecks沿sandbox/assistant-engine補正常換行摘要及安全原因區分，backoffice-cases.json維護原ID與executor及structured契約／舊Gateway／錯誤／非結構聊天／畫布不擴權人工情境。未執行斷言、Gateway/Ollama或SQL／HTTP驗收，不能宣稱實際根因已定位或模型已通過。

只做靜態閱讀、JSON與diff檢查；未build、restore、test、bundle、呼叫模型或操作DB。此次無JS與schema變更，不需bundle或Migration。使用者於MVC Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"；於D:/Ai整合/Parallel手動dotnet build "src/Parallel.Gateway/Parallel.Gateway.csproj"。兩者可能還原套件與寫bin/obj，耗時依環境，需重啟MVC與Gateway後對該筆重新確認送驗。

## 2026-12-07 人工確認後自動AI驗證與需求背景

Knowledge頁移除處理狀態選單，改唯讀與結果文字。保存／重試按「確認並送交AI驗證」，同一AJAX介面保存確認時間、確認Id，固定queued；client status不再決定結果。允許明確ignore指令，忽略停止採用需求並以Token使舊worker失效。舊版手動狀態仍可讀，但沒有確認時間的紀錄不加入助理背景；沿既有JSON增加選填欄位，不改Entity／schema，不需Migration。

AssistantGapVerification以IAiMemoryStore的本站本人需求為持久outbox；請求後排scan，Hangfire每分鐘補掃20筆queued或逾五分鐘verifying，處理前CAS claim→verifying，兩分鐘模型逾時。服務重啟／排程enqueue失敗可由queued恢復；同版重複worker不重複開始，舊結果CAS不能覆蓋新確認／忽略。來源指紋於完成前比對。失敗標failed可人工重新送驗，不自動宣稱成功。Job參數只有site/person/key/confirmation，金鑰不進queue；WebsiteAiSettingsService新增內部GetForWebsiteAsync供伺服器scope讀設定，仍由HTTP GetAsync驗目前站台。

AI取得確認摘要／備註、選定功能的部署用途／關係、詳細來源旗標、認知狀態與阻擋原因；JSON只准summary，狀態由伺服器決定。沒有可核對詳細規則或功能阻擋→needs-input（待補充），有詳細規則仍未跑需求對應的HTTP／瀏覽器或業務檢測→needs-manual（待人工驗證），模型／格式失敗→failed。此輪不允許AI自稱passed，不產生新的可執行規則或實作未知欄位工具；verified保留供未來真正證據流程，沒有走形式上驗證就變完成。背景不假設HTTP登入，不讀商品／文章／訂單等客戶業務內容；只檢查scope帳號／站台有效，沒有把該分析當成目前操作者操作授權。實際工具仍由AssistantEngine每次完整驗權。

新增KnowledgeGapStatus GET沿Knowledge維護權與本站本人。前端Coker共用元件查詢，四秒輪詢只改狀態／結果／版本，不改手動輸入；使用confirmationId識別同一次提交，其他分頁重送版本不同時不自動進位Token。隱藏頁暫停、完成停止、離頁取消，保持原地操作。確認後AssistantEngine Context與routing會取得本站本人最多五筆、目前可用功能的已確認需求摘要與驗證狀態；排除忽略與未確認舊紀錄，不帶其他人資料或完整備註。提示明確區別需求與系統規則，不增加任何權限或能力。

修改Services/Ai/AssistantKnowledgeRegistry.cs、AssistantGapVerification.cs、WebsiteAiSettingsService.cs、SystemAiKnowledge.cs、AssistantEngine.cs；Controllers/AiManagementController.cs、Controllers/api/AssistantChatController.cs；Middleware/AuthenticationMiddleware.cs、Program.cs、Startup/RecurringJobInitializationService.cs；Views/AiManagement/Knowledge.cshtml及CokerCore/AiManagement.js、AiManagement/Knowledge.js。沿Diagnostics/BackofficeSandboxAssistantEngineChecks與sandbox/assistant-engine補queued強制、新確認Token、私有背景／忽略排除、舊worker不能覆寫與模型不可自認passed斷言；backoffice-cases.json沿原Id與executor補背景工作、排程、輪詢及權限／站台／故障人工驗收。

尚未執行斷言、Hangfire、模型、SQL、HTTP或瀏覽器驗證。僅靜態、JS語法、JSON／唯一ID與diff檢查，不聲稱工作已在使用者環境跑過。需使用者於Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"（可能還原套件及產生bin/obj），MVC目錄手動npm run create-bundles（授權檢查、yarn && gulp buildDev，可能下載依賴、改lock、重建資產與監看），耗時依環境。重啟後確認Hangfire Server運作，再強制重新整理送驗；無Migration或清空資料。

## 2026-12-07 已確認防偽失敗：送出前更新Token

使用者回應已明確code=antiforgery_failed，確認由框架防偽驗證拒絕，尚未執行Action。尚不能由截圖區分Cookie被其他頁替換、登入身分變動、過期頁面或其他因素，不宣稱已定位到特定Cookie根因。本次Coker共用請求每次送出前先向目前MVC登入身分取得配對Token，避免持續沿用舊頁Token。

Controllers/AiManagementController新增KnowledgeFormToken GET，沿平台管理者、Knowledge檢視／編輯權及目前網站檢查，使用IAntiforgery.GetAndStoreTokens產生由框架驗證的Token及欄位／Header名稱，沿Controller NoStore回應；不讀寫待辦或業務資料。Middleware明確映射到Knowledge權限。CokerCore/AiManagement.js統一postKnowledgeForm兩階段，Token GET成功且網站一致才送一次原業務POST；請求副本取代表單Token並以同一新Token設Header，其他欄位、站台Header與頁面表單不改，不儲存Token或自動重送。Deferred保留done／fail／always／abort契約，離頁可中止目前階段。Token取得失敗不送業務請求。

仍保留ValidateAntiForgeryToken、權限、防偽錯誤JSON、目前站台／本人及待辦並行Token；新防偽Token不是取得授權或覆蓋新資料的途徑。前端兩個POST timeout原值保留，Token階段15秒上限。Diagnostics沿現有路由斷言補KnowledgeFormToken，backoffice-cases.json補Token端點驗權與no-store、舊Token恢復、取消／錯誤停止、只送一次及409不可繞過人工規格。未執行HTTP／Cookie／模型／SQL驗收。

只做靜態來源、JS語法、JSON及diff檢查，未build、test、bundle或操作DB。需使用者在Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"（可能還原套件並產生bin/obj）；MVC目錄手動npm run create-bundles（授權檢查、yarn && gulp buildDev，可能下載套件、更新lock、重建資產及監看），耗時依環境。重啟後強制重新整理驗收同筆原地儲存。不需Migration。

## 2026-12-07 空白400的安全識別

使用者已確認空白Response及表單包含AntiforgeryField／網站49／Key／Token／分類／摘要／狀態／備註。僅憑這些仍無法證明Cookie、Token身分及驗證結果，不能認定根因已修復。新增Services/Ai/KnowledgeAntiforgeryResultFilter.cs，只以框架IAntiforgeryValidationFailedResult判斷確定防偽失敗，仍維持400並回安全JSON code=antiforgery_failed。IAlwaysRunResultFilter可處理授權階段短路結果，普通BadRequest不改。不記錄或顯示Token、Cookie或原始例外，不移除／略過ValidateAntiForgeryToken。

Controllers/AiManagementController.cs僅SuggestKnowledgeGap／UpdateKnowledgeGap掛TypeFilter，不影響其他端點。確定防偽拒絕時記錄不含敏感內容的端點警告，以利檢查本機Visual Studio輸出。Diagnostics/BackofficeSandboxAssistantEngineChecks沿sandbox/assistant-engine新增真實框架防偽失敗與普通400的Normalize斷言，backoffice-cases.json登錄來源與防偽短路HTTP人工驗收。尚未執行，不代表已確認使用者該筆請求的真實防偽狀態。

只完成來源／框架本機XML API參考、JSON與diff靜態檢查，未build、test、HTTP或DB操作。沒有JS或schema變更，本次不用再bundle或Migration。使用者需於Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"（可能還原套件、寫bin/obj，耗時依環境），重新啟動再驗收。若仍400但無此code，需繼續追蹤實際Action是否進入及其他前置驗證，不把所有400當作防偽。

## 2026-12-07 待辦儲存失敗：表單防偽與錯誤辨識

使用者截圖只呈現AJAX fail的舊通用訊息，尚無Network狀態及回應，不能確定根因或宣稱已修復實際儲存。靜態確認CokerCore/Default.js在共用Bundle載入時擷取x-xsrf-token，Program.cs設定同一HeaderName及AntiforgeryField；認知表單已帶自己的防偽欄位。CokerCore/AiManagement.js針對這兩個表單請求複製共用Header、只移除x-xsrf-token並明確使用application/x-www-form-urlencoded，由表單Token驗證；不更動其他共用Header、站台Header、防偽設定或伺服器限制。

同一元件新增errorMessage，優先使用安全的JSON message/error，區分parsererror（可能回登入／舊版頁面）、逾時及400／401／403／404／409／5xx，保留結果可能已寫入的不確定性，不自動重送、不顯示原始HTML／堆疊或Token。頁面Knowledge.js統一透過該元件顯示建議與儲存錯誤。backoffice-cases.json沿原Knowledge人工規格補舊Header與新表單Token、缺防偽拒絕及各錯誤回應驗收。

只做靜態閱讀、JS語法、JSON及diff檢查；未執行測試、bundle、HTTP儲存或DB操作，仍待使用者提供Network狀態與Response確認實際根因。此次僅修改JS來源與檢測文件，需使用者於MVC目錄手動npm run create-bundles（授權檢查、yarn && gulp buildDev；可能下載相依、改lock及大量資產／啟動監看，耗時依環境）。若上一版Controller尚未編譯，仍需先完成前輪建議的編譯／重啟；本次未自行執行。不需Migration。

## 2026-12-07 待辦儲存不再跳頁

使用者截圖是UpdateKnowledgeGap原先TempData／RedirectToAction導頁的結果；本次將儲存也改為Coker共用請求。wwwroot/js/CokerCore/AiManagement.js新增UpdateKnowledgeGap（共用Header、表單防偽、JSON、30秒逾時），Controllers/AiManagementController.cs該Action回JSON結果／錯誤，不寫TempData或Redirect。平台與修改權、防偽、本站本人及並行Token檢查保留。

Services/Ai/AssistantKnowledgeRegistry.UpdateOwnGap回傳實際memory.WriteAsync成功Token，Controller回傳裁切後摘要／備註、功能名稱與狀態標題。wwwroot/js/AiManagement/Knowledge.js攔截該筆表單submit，成功更新隱藏Token、欄位、summary與草稿狀態，不重建表單／details、不導航／重整／scrollIntoView／focus。連續儲存或生成可直接沿用新版本。失敗保留全部內容，逾時或格式異常不假稱未寫入，不自動重送。其他待辦內容不變。

wwwroot/js/CokerCore/sweet.js增加共用toast，使用Swal文字欄位、top-end、2200ms自動消失、無確認按鈕及returnFocus=false，不鎖住畫面或移動焦點；儲存成功與錯誤使用該元件。先前整頁儲存驗收由本節原地流程取代，其他更新／複核／清除表單未改動。

Diagnostics/BackofficeSandboxAssistantEngineChecks沿既有編輯斷言追加回傳Token等於實際保存的新Token；backoffice-cases.json更新原Knowledge案例與來源，補連續儲存、位置／其他草稿保持、防偽／撤權／跨站／409、失敗／逾時結果不明、重送抑制及純文字通知規格。未執行這些斷言或HTTP／瀏覽器驗收，清單不是通過數。

僅完成來源閱讀、直接引用、JS語法、JSON及diff靜態檢查。未build、test、bundle或操作DB，無schema變更。請使用者於Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，可能還原套件並寫bin/obj；MVC目錄手動npm run create-bundles，含授權檢查及yarn && gulp buildDev，可能下載相依、改lock、產生大量資產與監看，耗時依環境。重啟並強制重新整理後驗收原地儲存與連續編輯。不需Migration。

## 2026-12-07 Coker 共用請求與原地 AI 建議

本節取代先前建議生成整頁POST回傳流程。新增wwwroot/js/CokerCore/AiManagement.js，Coker.AiManagement.SuggestKnowledgeGap統一管理網址、POST表單序列化、共用Data.Header、JSON回應與130秒前端逾時，bundles.json明確納入CokerCore.min.js；頁面沒有自行ajax或fetch。wwwroot/js/AiManagement/Knowledge.js只負責每筆待辦UI，按鈕改type=button，透過共用元件呼叫，保留防偽表單欄位。View引用既有流程產生的Knowledge.min.js，不直接引用來源。

SuggestKnowledgeGap改為純JSON結果／錯誤，成功核對Key與Token並只回分類摘要備註及伺服器產生的參考說明；權限、防偽、本人站台、生成後再驗權與Token保留，沒有DB寫入。移除過時ViewData草稿與AssistantGapDraft，Knowledge頁不再重新呈現整頁草稿。按鈕只禁用目前表單、15秒後顯示等待提示，成功就地預填並保留處理狀態，失敗保留所有原值。捨棄以記憶體快照還原首次生成前內容、不跳頁；其他待辦與位置不變。離頁中止前端請求，不自動重送模型。確認採用仍走原本需驗權與Token的儲存動作，此次未改儲存為AJAX。

AssistantGapSuggestions提示改白話需要補充／下一步／確認方式，禁止無需求依據的API／資料庫／同步建議及功能Key術語，不照抄舊助理無入口說法。候選分類限實際有Action的頁面入口，入口已登錄不代表欄位規則已驗證。仍採嚴格三欄JSON驗證與人工確認，模型實際文案品質尚未測試，不宣稱已解決幻覺。

維護Controllers/AiManagementController.cs、Services/Ai/AssistantGapSuggestion.cs、Views/AiManagement/Knowledge.cshtml、上述兩個JS與bundles.json。backoffice-cases.json沿原Knowledge人工規格補Coker Header／防偽、同列更新、捲動／其他草稿保持、連點與等待、失敗／登入頁／逾時、Token不匹配、重複生成捨棄與既有儲存；原sandbox/assistant-engine解析斷言保留。未新增未實作的自動通過數。

只靜態檢查來源、JS語法、JSON／唯一ID與diff。未build、test、bundle、呼叫模型或DB。需由使用者在Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"確認C#／Razor，可能還原套件與寫bin/obj。另於src/EtheriT.Coker.Web.MVC手動npm run create-bundles（授權檢查後yarn && gulp buildDev），可能下載相依、更新lock、重建大量資產及啟動監看；兩者耗時依環境，可能較長，本次未執行。不需Migration，完成後重新啟動並強制重新整理頁面驗收。

## 2026-12-07 認知待辦 AI 建議草稿

Knowledge待辦新增產生AI建議→可編輯預填→確認採用並儲存／捨棄。生成依本站設定共用AssistantModelTransport（既有Ollama Gateway及外部供應商），不新增供應商或金鑰。這是Knowledge維護者的明確生成操作，沿平台管理者與Knowledge檢視／編輯權，獨立於匯入開關與聊天使用Execute；不放寬一般聊天權限。傳送前畫面告知摘要／備註會送至本站AI設定服務。只使用已儲存本站本人需求與功能Key／名稱，未儲存手動修改須先存檔，不送聊天、他站、他人內容或程式碼。最多兩分鐘單次請求，無自動重試。

新增Services/Ai/AssistantGapSuggestion.cs：固定三個JSON字串欄位feature／topic／note，候選功能白名單與unclassified、長度／控制字元／深度限制，拒絕重複與額外欄位。草稿備註由伺服器加AI建議待確認前綴。模型不可提交狀態、SQL、URL或工具；分類與建議是推測，功能定義參考由伺服器顯示，不把模型自稱依據當作規則已驗證。沒有讀取商品表單驗證邏輯，不能宣稱新增規則或具備能力。

Controllers/AiManagementController新增SuggestKnowledgeGap：防偽、大小限制、平台／編輯權、網站本人與Token檢查；生成後再查權限、身分及版本。成功只在這次ViewData放草稿，Knowledge顯式指定View名稱以支援POST返回，沒有DB寫入。失敗回原頁可讀提示，原需求不變。Middleware/AuthenticationMiddleware對該命令沿Knowledge權限。Views/AiManagement/Knowledge.cshtml顯示預填與捨棄，狀態保持原值，確認採用仍走既有UpdateOwnGap與並行Token驗證；草稿沒有被自動發布或保存到系統知識。

Diagnostics/BackofficeSandboxAssistantEngineChecks沿sandbox/assistant-engine補實際Parse與命令路由斷言（正常、未知、重複、額外狀態、空白、超長、非JSON及unclassified），backoffice-cases.json維護原ID／executor與新增來源，補供應商／HTTP、失敗與撤權、切站、Token、XSS及確認／捨棄人工規格。未執行隔離斷言、模型請求或瀏覽器驗收。

僅靜態閱讀、直接引用、JSON及Git diff檢查；未build、test、restore、bundle、Migration或DB操作。沒有schema與JS／CSS變更，不需Migration或bundle。請使用者於Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"確認C#／Razor，可能還原套件及產生bin/obj，耗時依環境，重啟後驗收生成與人工確認。

## 2026-12-07 認知待辦與無效紀錄清除

AssistantKnowledgeRegistry判定無效為未分類或無分類，且需求摘要、處理備註均空白。來源功能已移除不視為無效；有內容的未分類也保留。RecordGap不再新建空白未分類，Page與OwnGaps不列該類舊資料。背景Synchronize與有平台／Knowledge修改權的手動清除使用DeleteInvalidGaps，依Id分批500筆刪除無效entry及其revisions；並行Token衝突拒絕，不涉及聊天、商品或其他記憶。這是原始碼實作，Codex未執行資料清除。沿用現有JSON欄位新增選填Note，不需schema或Migration。

Knowledge頁將跨站共用分類數字命名為「系統需求分類統計」，另顯示本站本人最近25筆有效需求，可改功能、摘要100字、狀態（待處理／處理中／待驗證／結案／忽略）與500字備註。只取得本人的scope，不顯示別人的主題或備註；寫入檢查Key、功能白名單、Token及網站本人。結案不代表增加工具或驗證能力，總待辦僅計未結案；重複回報保留人工整理，已結案可重開，處理中狀態保留。功能更新不自動解決有摘要或備註的需求。Controller新增UpdateKnowledgeGap／ClearInvalidKnowledgeGaps，沿Knowledge頁的中介層路由與原平台／編輯權、防偽、站台檢查。

修改：Services/Ai/AssistantKnowledgeRegistry.cs、Controllers/AiManagementController.cs、Middleware/AuthenticationMiddleware.cs、Views/AiManagement/Knowledge.cshtml；Diagnostics/BackofficeSandboxAssistantEngineChecks.cs沿sandbox/assistant-engine補空回報不保存、舊無效entry與修訂刪除、有效／移除功能保留、編輯保存、跨站／舊Token拒絕及重複回報；backoffice-cases.json沿既有案例追加斷言與表單人工規格，並維護本文件。沒有新增空白自動案例。未執行斷言，不宣稱SQL、HTTP或瀏覽器通過。

只做靜態與diff／JSON檢查。未build、test、bundle、Migration或操作DB。使用者可於Repository根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"確認C#／Razor，可能還原相依與寫bin/obj，耗時依環境。未改JS／CSS來源，不需本次bundle。重啟後在隔離環境驗收清除與編輯；清除屬實際刪除無效紀錄及其修訂，不是僅隱藏。

## 2026-12-07 認知更新／複核誤導向訂單

AuthenticationMiddleware原以RefreshKnowledge／ReviewKnowledge查找獨立選單，找不到時在進Controller前導向第一可見頁面，更新與複核均未執行。新增明確ResolvePermissionAction白名單，只對AiManagement這兩個命令使用Knowledge頁面權限初始化及檢查，不修改實際Action。缺頁面檢視資格回403，不假裝完成後導到訂單；Controller原平台管理者、修改權、防偽與目前站台檢查保留。未放寬未知Action或其他Controller。

沿sandbox/assistant-engine在BackofficeSandboxAssistantEngineChecks新增真實路由解析的斷言並更新backoffice-cases.json。表單與HTTP副作用驗收屬內部人工規格，須確認有效更新返回本站系統認知、背景同步完成後商品列表複核可保存，以及無權、防偽、跨站與舊版本拒絕。商品待複核不等於商品頁不存在；更新不自動核准版本，須在商品列表的「調整狀態與複核」確認此版本並儲存。

只做靜態閱讀、直接引用、JSON與diff檢查；未build、test、bundle、DB或HTTP操作。沒有schema與前端資產變更，不需Migration或bundle。由使用者在Repository根目錄手動執行dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"驗證C#，可能還原套件並寫bin/obj，耗時依環境。

## 2026-12-07 未開放 AI 與權限頁隔離

原始碼確認共用聊天室無條件載入Session，該授權以Welcome/Index重建選單並寫入按站台／本人共用的ThePermission快取，可能覆蓋權限頁的fallback。403本身是正常拒絕，沒有證據顯示它會直接中斷Bootstrap；未連線或操作線上站台，不能宣稱已重現線上所有點擊失效。

Views/Shared/_AssistantChat.cshtml依本次MVC Request的AiAssistant Execute資格才輸出聊天室與資產，未開放站台不再發Session。Controllers/api/AssistantChatController.cs的聊天、設定、偏好與上下文選單查詢，以及Controllers/api/AssistantEngineController.cs的導頁檢查，改用BuildAuthorizedSiteAsync(false)且從回傳選單判斷資格，不改寫頁面權限快取。未放寬父層、功能開放、Execute、View或Edit限制。沒有DB變更，不需Migration。

Diagnostics/BackofficeSandboxAssistantEngineChecks.cs沿sandbox/assistant-engine追加子功能停用及View不可替代Execute的純規則斷言；backoffice-cases.json更新既有engine-lifecycle與PowerManagement.Index.website，後者保留內部人工規格，不計自動通過數。手動在隔離站驗證無AI時網站／角色／成員抽屜、無修改權限制，以及有AI時並行Session與GetPermission仍回目前頁面權限；包含缺少Referer的fallback。這些不等於瀏覽器或SQL驗證通過。

本次只做來源／直接引用、JSON與diff靜態檢查，未build、test、bundle、Migration或線上操作。建議手動於Repository根目錄執行dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"驗證C#與Razor，可能還原套件並產生bin/obj，耗時依環境。此次沒有修改JS／CSS來源，不需因此重新bundle；部署需包含重新編譯的Razor與Controller。若抽屜仍無法打開，需再取得Console例外、GetPermission實際回應與Bootstrap資產版本確認另一問題，不能僅以Session403下結論。

## 2026-12-07 等待提示、穩定工具版本與精確阻擋原因

使用者截圖第二張已有後端回覆，問題是把版級、權限、功能狀態與認知複核混成「可能受限制」，無法採取下一步。源碼另確認商品／文章／購物車版本含MVC組件MVID：任何重新編譯都可能使認知失效。此為設計問題，本節取代先前以MVID保守判斷的說明。

AssistantCapabilityCatalog改用明確且穩定的ProductContract／ArticleContract／CartContract；名稱、路由、依賴、版級與檢測關聯仍納入來源指紋。功能／工具契約改變時維護者須同步調整對應契約版本與檢測，一般編譯不再造成待複核。未自動核准舊紀錄：舊MVID資料與新契約仍有一次差異，使用者需更新功能認知並對顯示待複核的能力確認此版本。沒有清空資料或新Migration。

Registry.Active及Blocker共用FindBlocker規則，可回報真正阻擋的功能／依賴與原因：未登錄、來源指紋改變、待複核、停用、實驗、下架、來源缺失或依賴循環。來源以同一指紋恢復時不再永久停在source-missing，而是進review，仍不自動開放。商品／文章查詢採固定工具目標，即使模型遺漏Feature或指向另一功能，也先驗證正確目標；不把模型欄位缺失混當成權限不足。

ExplainUnavailable重新取得目前站台版級、功能開放及授權路徑，依序區分版級不適用、本站功能未開放、無檢視權及能力阻擋。認知阻擋可對有資格者提供系統認知入口或有效替代入口；沒有資格不提供。Blocked工具結果由後端直接回覆，不讓模型重寫成模糊結論；執行紀錄只顯示白名單原因。助理使用權、獨立開關、帳號／站台與助理認知總阻擋亦分開回報。沒有放寬任何版級、生命週期、檢視／新增權或審核條件。

聊天等待新增本地計時，不產生額外模型請求：前15秒「正在處理訊息」、15秒後「還在等待服務」、45秒後提示可收起小窗但不要重整、90秒後說明尚未收到完整結果。只描述經過時間與未收到結果，不宣稱已完成權限檢查、正在查DB或顯示假百分比。使用performance.now單調計時，每秒只更新等待數字（aria-hidden），文字只在階段改變時更新；不重繪整段對話、不強制捲動、不保存進歷史。每次送出只有一個計時器，成功、失敗及finally均停止；成功先顯示回覆再更新歷史，失敗先顯示未完成並保留內容，不一律叫使用者重送。計時只改善等待回饋，不代表模型推論速度已改善。

修改檔案（相對src/EtheriT.Coker.Web.MVC）：Services/Ai/AssistantCapabilityCatalog.cs（穩定契約版號）；Services/Ai/AssistantKnowledgeRegistry.cs（共用阻擋判斷與來源恢復）；Services/Ai/AssistantEngine.cs（固定目標、確定原因、即時資格與Blocked結果）；Controllers/api/AssistantChatController.cs（可信阻擋直回及Session／Chat權限訊息）；Services/Ai/AiObservationService.cs（安全原因名稱）；wwwroot/js/AssistantChat.js、wwwroot/css/assistant-chat.css（等待計時／文案與收尾）、Views/Shared/_AssistantChat.cshtml（按需說明）；Diagnostics/BackofficeSandboxAssistantEngineChecks.cs（父依賴／來源更新／複核／恢復、固定目標、穩定版本與明確回覆斷言）；Diagnostics/backoffice-cases.json（原有案例）；本文件。

保留engine-lifecycle／sandbox/assistant-engine ID與綁定，追加父依賴精確狀態、各生命週期原因、指紋差異與複核區分、相同來源恢復仍須複核、固定商品／文章查詢目標、Blocked結果不模糊、工具版本不含MVID。assistant-chat-window內部人工規格補0／15／45／90秒等待、關閉重開不重送、成功／錯誤／連續送出的計時收尾、不保存等待文字、版級／功能／權限／認知各層驗收與舊資料一次更新確認。沒有執行斷言或將人工規格列為通過。

只完成來源與直接引用、JS語法、JSON／唯一ID／來源／executor及Git diff靜態檢查；未build、test、bundle、Migration、連模型、SQL或瀏覽器驗證。無法從截圖判定目前DB的確切阻擋，更新後會依實際條件回覆，不宣稱已確認使用者實際權限或認知狀態。

由使用者手動在Repository根目錄執行dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，確認C#／Razor／DI，可能還原套件並寫bin/obj。在MVC目錄執行npm run create-bundles，既有流程包含授權檢查、yarn && gulp buildDev，可能下載相依、更新lock、重建大量資產及啟動監看；兩者耗時依環境，可能較長，本次未執行。重啟後先更新一次功能認知，再確認商品等顯示待複核的能力，之後一般重新編譯不再反覆失效。使用同一句新增商品需求驗收實際原因與表單交接。

## 2026-12-07 修正新增商品需求停在認知缺口

使用者已收到AI回覆，問題是routing將「尚未支援代填／寫入」誤當成「無法確認商品功能」，只回固定缺口文字，沒有下一步。新增prepare.create非寫入工具：ProductList具有有效檢視與新增權時，提供create交接按鈕，導頁端點重新檢查目前站台、登入、助理資格、能力狀態與CanCreate後，使用既有ProductList#0入口開空白新增表單。已確認ProductList.js的HashDataEdit在#0時清理表單、讀取規格選項、初始化表單並MoveToContent，不直接儲存商品。本次不修改商品表單或新增服務。

routing提供CanCreate／CanEdit並明示新增商品應選prepare.create、Feature必填ProductList；已知功能缺少寫入工具也保留Feature。以最新需求為準，不把舊助理「沒有能力」當成系統事實。knowledge.gap遺漏Feature且存在可辨識功能時，最多再做一次無圖片的結構化修正，只用最後使用者訊息；不強迫猜功能，也不重試業務操作，原五分鐘總預算維持。一般對話最壞可達三次模型呼叫，實際模型路由與速度尚未驗證。

已辨識功能的缺口回覆補功能名稱與可用入口，不再只回「無依據」。待複核／停用的情況說明具體阻擋，有系統認知資格才提供維護入口；不繞過生命週期限制。AssistantEngineAction增加選填Operation預設view，舊JSON與歷史相容；前端只接受view／create，伺服器create僅支援ProductList且重新驗新增權，未知operation拒絕，其他功能不套商品#0。開表單不等於代填或新增完成，必須由使用者按既有儲存。

修改檔案（相對src/EtheriT.Coker.Web.MVC）：Services/Ai/AssistantEngine.cs（路由、交接規則及下一步回覆）；Controllers/api/AssistantChatController.cs（直接回可信交接摘要、一次功能辨識修正）；Controllers/api/AssistantEngineController.cs（operation白名單／新增權與#0導頁）；wwwroot/js/AssistantChat.js（歷史動作帶operation）；Services/Ai/AiObservationService.cs（安全顯示交接與form-ready）；Services/Ai/SystemAiKnowledge.cs與Views/Shared/_AssistantChat.cshtml（能力說明）；Diagnostics/BackofficeSandboxAssistantEngineChecks.cs（真實交接規則與權限回歸）；Diagnostics/backoffice-cases.json（既有案例步驟／預期）；本文件。沒有Entity／Mapping／schema變更，不需新增Migration。

沿sandbox/assistant-engine補有新增權提供create動作、無新增權／無檢視／停用拒絕、不支援功能不可誤用商品入口、JSON工具契約與routing資格斷言。沿assistant-chat-window人工驗收補新舊對話重現、最多一次修正、按鈕至空白表單、點擊前撤權、operation偽造、待複核提示與未儲存不建立商品。保留案例ID，不新增人工通過數。未執行隔離斷言或SQL／HTTP／模型／瀏覽器驗收。

只做來源、JS語法、JSON／綁定及Git diff靜態檢查；未build、test、bundle、Migration或操作DB。Repository根目錄由使用者手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，可能還原套件及寫bin/obj；MVC目錄手動npm run create-bundles（授權檢查、yarn && gulp buildDev，可能下載相依、更新lock與大量資產／監看）。兩者耗時依環境，可能較長，本次未執行。重啟後讓背景更新完成；組件版本改變可能使商品能力待複核，需由平台管理者在系統認知確認，再驗收本次需求。

## 2026-12-07 後台助理引擎：能力生命週期、差異更新與唯讀工具

系統背景版本升為system-overview-v2，舊v1執行紀錄仍保留原版本標記。

本輪實作先完成規劃的能力登錄／生命週期、認知與檢測關聯、背景差異同步、對話觸發補查、即時權限篩選、唯讀查詢／購物車診斷及安全導頁。不是宣稱整個後台已分析完成，也沒有接入商品填表、規格寫入、文章保存、確認寫入或發布；這些仍是後續階段。未知欄位／操作不猜測，未接入的要求記錄缺口，不冒充已新增資料。

資料使用既有AiMemoryEntries及AiMemoryRevisions：系統ScopeKind=0、Feature=assistant-engine、Category=capability保存目前能力與不可變修訂；synchronization保存完成檢查時間；ScopeKind=2的knowledge-gap保存本站本人需求分類、最多100字主題、版本、狀態與次數。這是既有通用記憶儲存的正式用途，沿用唯一索引及Token並行控制，不另外落地JSON檔或記憶體，不需要新Entity／schema／Migration。聊天回合的JSON新增選填Actions，舊歷史仍可讀；既有90／30天清理不會刪除這些認知與缺口。原有Migration／Designer／Snapshot未修改，也未清空任何資料。

能力定義共用NavigationProvider的普通、系統認知與平台檢測定義，每次產生新物件，不混入本站開放或個人授權；getMenus沿用相同定義，未複製另一套選單。穩定ID、名稱、入口、父層、版本適用性、概述與關聯形成來源指紋。既有嵌入功能檢測清單以Controller／Action關聯真正綁定的sandbox executor；只表示覆蓋關聯，不代表通過。普通入口一律是overview，不能因八個舊概述而冒充詳細規則；購物車是目前明確登錄的診斷規則。

生命週期active／experimental／suspended／retired與認知overview／verified／review／source-missing分開。首次部署定義依程式登錄，verified只表示有明確維護規則，不是瀏覽器驗證。定義變更立即因指紋不符而不可用，同步後進review；父層或依賴停用同樣停止工具。來源移除保存source-missing，不擅自認定業務已下架；維護者可加註停用／下架與替代功能。狀態影響AI引擎，不代替原有網站功能授權或更動商品資料。不同版本的來源不能由舊複核表單覆蓋。商品／文章查詢及購物車採保守MVC組件MVID版本：重新編譯可能讓這三項待複核，即使只是其他MVC變更；由平台管理者確認部署後的版本。不是自動理解所有原始碼，也未自動追蹤所有Public端原始碼變動；購物車來源規則改版須同步維護診斷定義與檢測。

觸發：RecurringJobInitializationService在ApplicationStarted後註冊固定ID AssistantKnowledgeSync（每日伺服器當地02:10），並安排一次背景同步；既有重試流程保留。手動按鈕安排同一同步工作；DisableConcurrentExecution避免同時執行，沒有差異不新增能力修訂，失敗由Hangfire處理重試。登入不掃描。對話knowledge.lookup／knowledge.gap只補查目前部署定義，依站台本人／能力版本／需求主題去重記錄，不任意讀主機或自動把模型推論發布成規則。沒有具體主題的已知缺口，只有明確規則已有效時才可解決；含具體需求主題的缺口不因一般概述或廣泛規則而自動解決。來源仍缺失或非結構化原始碼分析尚未接入時保留待補，不假稱背景能自行補出不存在的能力。

聊天先呼叫供應商共用的結構化工具選擇，再執行固定白名單：none、knowledge.lookup、knowledge.gap、diagnose.cart、navigate.feature、query.products、query.articles。不是中文關鍵字分派，模型不能加入站台／身分／URL／SQL／任意工具。格式不合法或重複欄位拒絕，不自動重送推論。一般問答／查詢可能有選擇與回覆兩次模型呼叫；購物車、導頁與缺口直接回傳工具的可信摘要，避免模型重寫診斷結論。整體五分鐘逾時及圖文限制保留，routing不傳圖片、最終內容分析才使用圖片；外部routing採JsonObject，Ollama沿現有Gateway契約與提示。沒有加入新供應商或額外金鑰設定。

每次選擇後重建授權選單及網站版級上限，重新讀取能力狀態、AI助理Execute權、父層、獨立助理開關、帳號／網站有效性；平台身分不能擴大網站版本。工具執行核對原請求站台／本人及登入Token的站台，切站衝突拒絕。查詢必須有對應檢視權，商品／文章SQL只投影最多10筆本站未刪資料的名稱、識別與顯示狀態，不讀HTML、規格、價格或他站。助理設定權不等於使用權，唯讀權不等於寫入權。現有權限服務的即時撤權與HTTP／多程序實際行為仍待驗收，隔離斷言不能宣稱完整管線已通過。

購物車依據：Public/Controllers/PageController.cs約1000行以Website.Level判ShoppingEnable；Application/WebMenu/WebMenuApplication.checkHasShoppingCar限定本站、未刪、未下架的購物車PageType；Public頁首Layout_1／7／8檢查ShoppingEnable、HasShoppingCar及storeBuyState的noPay。非購物版正常結束，不讀設定；購物版另外要求HeaderSettings及StoreSet的檢視資格才讀取選單與設定，販售值沿既有IStoreSetAppService解析有效值與預設，沒有有效回傳值則unknown而不猜測。條件符合只回needs-front-check；未取得指定前台頁、頁首是否隱藏、客製版型、其他舊版型使用的HeaderViewModel、CSS與瀏覽器結果，不能當成前台已正常。此次沒有修改Public版型或購物行為。

導頁動作只保存FeatureKey及按鈕標題，歷史可恢復。點擊api/AssistantEngine/Navigate時重新驗目前站台、助理使用權／開關、能力狀態與目標檢視權；目的網址由目前授權定義及Url.Action產生，不接受模型URL。有檢視資格但助理已下架／待複核的功能只說明狀態，不執行工具；替代功能也須目前可用且有檢視資格。普通連結沿用瀏覽器與既有未儲存提醒，不強制忽略離頁確認。無法存取時拒絕，不能用舊歷史繞過撤權或下架。

系統認知頁限平台管理者與對應檢視／編輯權：顯示功能名稱、概述、依賴／相關功能、覆蓋檢測數、狀態、修訂與備註；可更新、複核、設實驗／停用／下架、指定替代功能。維護POST均防偽、核對站台與版本，不顯示原始碼路徑、Controller／Action或executor ID。缺口頁只顯示按功能彙總，不顯示店家／操作者／私有需求；AI執行紀錄頁另顯示本站本人最近25筆待補主題。主題可能源自對話，但有長度限制且不進共用知識。執行metadata新增能力版本、白名單工具與結果，不包含查詢文字、業務回傳值或附件，舊紀錄明示未記錄。

修改檔案（相對src/EtheriT.Coker.Web.MVC）：

| 檔案 | 用途 |
| --- | --- |
| Services/Ai/AssistantCapabilityCatalog.cs（新增） | 共用定義、來源指紋、依賴／相關功能、實際executor關聯。 |
| Services/Ai/AssistantKnowledgeRegistry.cs（新增） | DB登錄／修訂、有效性、複核、來源缺失、缺口、同步及checkpoint。 |
| Services/Ai/AssistantEngine.cs（新增） | 結構化工具契約、權限篩選、唯讀查詢、診斷與補查。 |
| Services/Ai/AssistantModelTransport.cs（新增） | Ollama／既有外部供應商共用routing及回覆傳輸，保留圖片契約。 |
| Controllers/api/AssistantEngineController.cs（新增） | 點擊時重新授權並產生導頁網址。 |
| Controllers/api/AssistantChatController.cs | 引擎流程、工具動作保存與metadata。 |
| Controllers/AiManagementController.cs | 認知查詢、更新／複核POST及本站本人缺口查詢。 |
| Services/Ai/AssistantConversationStore.cs | 選填回合Actions，舊JSON相容。 |
| Services/Ai/SystemAiKnowledge.cs | 更新提示中的唯讀與導頁能力邊界。 |
| Services/Ai/AiObservationService.cs | 安全工具名稱、結果與能力版本投影。 |
| Startup/NavigationProvider.cs | 抽出同一份新物件功能定義，版級規則供內部關聯。 |
| Startup/RecurringJobInitializationService.cs | 啟動後／每日同步註冊。 |
| Program.cs | 新服務DI。 |
| Views/AiManagement/Knowledge.cshtml | 認知狀態／關聯／維護與缺口彙總。 |
| Views/AiManagement/Activity.cshtml | 工具觀測及本人待補主題。 |
| Views/Shared/_AssistantChat.cshtml | 按需說明更新。 |
| wwwroot/js/AssistantChat.js、wwwroot/css/assistant-chat.css | 導頁按鈕、歷史恢復及權限失效防護。 |
| Diagnostics/BackofficeSandboxAssistantEngineChecks.cs（新增） | 真實Registry與純工具規則的獨立InMemory斷言，未執行。 |
| Diagnostics/BackofficeSandboxChecks.cs | executor綁定。 |
| Diagnostics/BackofficeSandboxAssistantSystemChecks.cs | 提示能力邊界回歸調整。 |
| Diagnostics/BackofficeSandboxAiObservationChecks.cs | metadata欄位白名單調整。 |
| Diagnostics/backoffice-cases.json | 新引擎案例、原聊天／認知／觀測人工規格及來源。 |

新增AiManagement.Knowledge.engine-lifecycle／sandbox/assistant-engine：穩定識別及新物件、來源指紋、同步不重複修訂、父層／停用／下架／實驗／舊版本、來源變更立即失效與待複核、來源缺失可註記下架、依站台本人及主題隔離去重、有效規則才能解缺口、本人能看到不同主題而全域彙總不洩露、版本父層／檢視與Execute篩選、非法工具／偽造站台URLSQL／重複JSON欄位、購物車各層結果及不冒充瀏覽器通過。另更新ai-system-context與ai-activity已有executor契約，更新人工的權限／防偽、啟動與每日／手動同步、Ollama與外部服務、慢回應期間撤權／切站、歷史導頁、非購物站及各設定原因。保留未變更案例ID；人工review不列自動通過數。

本輪只做來源閱讀、直接引用、JS語法解析、清單JSON／唯一ID／來源／executor及Git diff靜態檢查。未執行build、test、bundle、Migration、模型呼叫、SQL、實際排程或瀏覽器驗收，也未清除既有資料。不宣稱C#編譯、模型工具選擇、SQL權限或端到端已通過。

使用者在Repository根目錄手動執行：

```powershell
dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
```

確認C#／Razor與DI；可能還原套件、寫入bin/obj，實際時間依環境，可能超過30秒。

在src/EtheriT.Coker.Web.MVC手動執行：

```powershell
npm run create-bundles
```

既有流程先檢查DevExtreme授權，再yarn && gulp buildDev；可能下載相依、更新lock、產生大量資產與啟動監看，耗時可能較長。本次沒有產生min檔，View仍引用既有流程的min.js／min.css。

重新啟動MVC並讓Hangfire主機執行後，到AI管理／系統認知確認首次登錄與時間。既有資料上更新時，檢查商品、文章、購物車的待複核狀態並確認版本；先以不同權限帳號及非購物／購物測試站驗收。問「前台為什麼看不到購物車」「搜尋某商品」「帶我去文章管理」，確認資料範圍、原因、入口與執行紀錄；再做撤權、切站、下架、缺防偽、舊表單、模型JSON失敗與歷史按鈕驗收。商品填表／確認寫入仍是後續階段，不把唯讀工具視為已完成業務新增。

## 2026-12-07 歷史左側欄與關鍵字搜尋

歷史不再覆蓋整個聊天視窗：760px以上展開260px左側欄，聊天維持440px，選取後列表保留並以aria-current／底色標示目前對話；新對話也保留桌面側欄。窄螢幕使用左側抽屜與遮罩，選取後收合；抽屜開啟時背景聊天inert、Tab循環、Escape／關閉返回焦點，變更尺寸亦更新焦點。無結果且只有一頁時隱藏分頁，刪掉末頁最後項目回前頁。

新增搜尋欄：300ms延遲、Enter立即搜尋、IME選字保護、清空還原、查詢狀態及錯誤限於歷史欄。AbortController加序號保護，輸入新關鍵字、關閉、換頁均不採過期回應，不因晚到結果重開側欄。搜尋不清除聊天草稿，篩選分頁及刪除保留字詞。

Conversations API新增keyword，最多100字、trim、拒絕控制字元，沿用CanChat／獨立助理開關／本站本人與到期檢查。Store在SQL Server以參數化CHARINDEX及OPENJSON比對標題、displayText與reply，再排序分頁；%_[]引號均為一般文字，不是SQL萬用符號。不比對附件Base64、檔名、文件擷取內容或JSON欄位名稱，回應只投影中繼資料。ASCII大小寫不敏感，依保存原文片段比對，目前沒有繁簡、同義詞、語意搜尋或全文索引；JSON內容搜尋仍有伺服器掃描成本，SQL效能與定序須實機驗證。InMemory分支只供隔離檢測，不以全量載入方式替代正式SQL搜尋。沒有新增Entity欄位或更改schema，不需要為本次搜尋再產生Migration；使用者已產生的AddAssistantChatHistory、Designer及Snapshot均未修改。

修改檔案（相對src/EtheriT.Coker.Web.MVC）：Views/Shared/_AssistantChat.cshtml（搜尋表單、側欄、遮罩）；wwwroot/css/assistant-chat.css（桌面grid、手機抽屜、選取與查詢狀態）；wwwroot/js/AssistantChat.js（搜尋、取消過期查詢、保留左側與焦點）；Controllers/api/AssistantChatController.cs（keyword及驗證錯誤）；Services/Ai/AssistantConversationStore.cs（參數化標題／訊息搜尋）；Diagnostics/BackofficeSandboxAssistantHistoryChecks.cs（實際Store搜尋斷言）；Diagnostics/backoffice-cases.json（原assistant-history／assistant-chat-window規格）。本文件同步維護。

沿原sandbox/assistant-history增加標題／使用者訊息／AI回覆、僅附件命中排除、跨站／他人／到期排除、前後空白、ASCII大小寫、引號／JSON跳脫、%_[]字面、100字及控制字元、結果不含本文／附件、22筆篩選後20＋2分頁且不重複、清空還原斷言。人工規格補左右版面、選取／新對話、空列表、慢查詢／快速輸入／關閉／中文選字、遮罩鍵盤焦點、刪除保留篩選，以及真實SQL查詢／權限／到期。保留兩項案例ID與executor；沒有增加空案例或人工通過數。尚未執行隔離案例、SQL或瀏覽器驗收，不宣稱通過。

僅來源、JS語法解析、JSON／唯一ID／來源路徑與executor綁定、Git diff靜態檢查；未build、test、bundle、Migration或DB操作。

使用者請在src/EtheriT.Coker.Web.MVC手動npm run create-bundles。現有precreate-bundles檢查DevExtreme授權，再執行yarn && gulp buildDev，可能下載套件、更新lock、重建大量資產並啟動監看，耗時依環境可能較長；本次不產生min檔。於Repository根目錄可手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"確認C#／Razor編譯（可能還原相依及寫bin/obj，耗時依環境）。重新啟動後驗收桌面／手機側欄及實際SQL搜尋；原AddAssistantChatHistory仍須已套用才能使用歷史功能。

## 2026-12-07 AI 歷史對話、附件保存與到期清理

本節取代先前「sessionStorage保存完整回合／換頁需重附圖片／沒有到期清理」規格。共用聊天新增標頭歷史圖示、最近更新排序與20筆分頁、恢復及確認刪除。新對話只切換工作中的對話，不刪除既有歷史；待送草稿另外確認。瀏覽器僅保存依本站／本人區隔的對話指標及小窗開關，不保存訊息本文／二進位附件。舊分頁資料不匯入DB，已清除歷史無法回補。恢復聊天不等於回復商品／文章／頁面資料。

新增AssistantChatConversations：擁有者／站台索引、到期索引、Guid並行Token、六分鐘執行租約，以及完整回合／待完成草稿／原始附件的有界JSON aggregate。原始附件與聊天同一資料列原子保存／刪除，不存媒體庫，沒有孤立磁碟檔案。所有回合附件Base64總長最多24MiB（原始約18MiB）；既有每次檔案格式／數量／解碼及對話四圖8MiB／21則請求／64000文字限制維持。此儲存會增加DB與備份大小，不做無上限附件累積；備份副本依原備份政策保存，不宣稱立即抹除。

列表、恢復、附件下載、建立、刪除及Chat均須目前站台有效AiAssistant權限及獨立後台助理開關；不以AiSettings編輯權開放聊天。寫入／刪除保留防偽與站台核對，擁有者由登入身分取得。附件下載no-store／nosniff、文件強制下載；列表不載入附件本文。Chat只接受最新一則使用者輸入，前文／圖片由後端重建，不信任瀏覽器指定的助理前文。格式、完整圖片解碼與額度通過後才保存待完成訊息；模型成功且DB完成保存才回成功。失敗保留草稿，重試取代待完成回合；已完成RequestId返回保存結果而不再次推論。多分頁舊版本／進行中租約409；刪除後的延遲完成不重建對話。未知服務故障與DB故障仍可能失敗，不宣稱分散式模型呼叫恰好一次。

AssistantChatRetention預設ConversationDays=90、ExecutionDays=30、BatchSize=25、MaxBatches=20，可由伺服器同名設定區段覆寫，啟動驗證範圍。對話最後送出或完成回覆更新ExpiresAtUtc；讀取不延長，變更保留天數在下一次送出／回覆生效。到期先由查詢及附件端點排除，每日伺服器當地時間02:40由既有Hangfire穩定ID AssistantChatRetention分批刪除；使用中租約先略過，下次清理再處理。各類最多500筆／次，積壓由後續排程處理。執行metadata查詢同步排除30天前紀錄，清理只選ScopeKind=2、assistant/execution-log及其revision；站台／個人偏好、系統偏好與來源知識不納入。

檔案與用途：

| 檔案（相對src） | 變更 |
| --- | --- |
| EtheriT.Coker.Core/Models/AssistantChatConversation.cs | 獨立聊天Entity與原子附件單位。 |
| EtheriT.Coker.EntityFrameworkCore/Configurations/AssistantChatConversationConfiguration.cs | 欄位、索引、FK Restrict與並行設定。 |
| EtheriT.Coker.EntityFrameworkCore/EntityFrameworkCore/CokerDbContext.cs | DbSet與Mapping註冊。 |
| EtheriT.Coker.Application.Shared/Ai/AssistantChatRetentionOptions.cs | 保留期限與分批預設。 |
| EtheriT.Coker.Application/BackgroundJob/AssistantChatRetentionWorking.cs | 到期聊天、metadata與revision分批刪除。 |
| EtheriT.Coker.Application/BackgroundJob/BackgroundJobService.cs | 每日排程註冊。 |
| EtheriT.Coker.Web.MVC/Program.cs | Store／工作DI與設定驗證。 |
| EtheriT.Coker.Web.MVC/Services/Ai/AssistantConversationStore.cs | 本站本人歷史、附件、伺服器前文、並行及重送控制。 |
| EtheriT.Coker.Web.MVC/Services/Ai/AiObservationService.cs | 執行metadata讀取時排除到期。 |
| EtheriT.Coker.Web.MVC/Controllers/api/AssistantChatController.cs | 歷史／附件／刪除端點及聊天保存串接。 |
| EtheriT.Coker.Web.MVC/Views/Shared/_AssistantChat.cshtml | 歷史圖示與乾淨的浮層，期限說明放問號內。 |
| EtheriT.Coker.Web.MVC/wwwroot/js/AssistantChat.js | 歷史分頁／恢復／刪除、伺服器指標與失敗恢復，保留IME與Enter習慣。 |
| EtheriT.Coker.Web.MVC/wwwroot/css/assistant-chat.css | 歷史浮層與可讀列表。 |
| EtheriT.Coker.Web.MVC/Diagnostics/BackofficeSandboxAssistantHistoryChecks.cs | 真實服務的獨立InMemory斷言，未執行。 |
| EtheriT.Coker.Web.MVC/Diagnostics/BackofficeSandboxChecks.cs | 新executor分派。 |
| EtheriT.Coker.Web.MVC/Diagnostics/backoffice-cases.json | 新增assistant-history與更新原assistant-chat-window人工規格。 |

新增sandbox/assistant-history實際斷言：新Store實例重讀文字與原始PNG／TXT、續問取保存前文、跨站／他人讀取列表刪除拒絕、執行租約／舊版本衝突、完成請求重放與不同內容拒絕、失敗草稿重試不重複、生成中刪除不復活、到期立即隱藏、兩筆分批上限、使用中／近期保留、metadata revision清理及四類偏好／知識保留。原assistant-chat-window保留ID並更新歷史、防偽、授權／停用、跨頁、雙分頁、下載、刪除、網路中斷與UI人工規格。人工review無executor，不列自動通過數。隔離執行器未執行，不代表SQL交易／HTTP防偽／真實Hangfire／瀏覽器／模型驗證通過。

僅來源閱讀、JS語法解析、清單JSON／唯一ID／來源／executor與Git diff靜態檢查；未build、test、bundle、Migration、連模型或操作資料庫，沒有清除現有資料。

在Repository根目錄由使用者手動執行：

```powershell
dotnet ef migrations add AddAssistantChatHistory --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
dotnet ef database update AddAssistantChatHistory --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
```

建立命令可能編譯／還原套件並產生Migration／Designer／Snapshot；先檢查生成內容以目前Snapshot為準，只包含預期新增聊天表／索引／FK（及已確認但尚未產生的其他來源差異），不要直接套用不明變更。第二條修改目前連線DB schema並可能套用前置Migration；確認測試DB與Migration基準後再執行。既有記憶不搬移、不清空；新增FK使用Restrict，刪除網站／帳號前須處理其聊天資料。兩條可能超過30秒，時間依編譯與DB環境；本次未建立／套用。

於src/EtheriT.Coker.Web.MVC手動npm run create-bundles，套用AssistantChat.min.js／assistant-chat.min.css；現有流程先檢查DevExtreme授權，再yarn && gulp buildDev，可能下載套件、修改lock、大量資產並啟動監看，耗時可能較長，本次未產生min檔。完成Migration、資產與Visual Studio編譯後重啟MVC，再驗收兩段歷史／附件／續問／切站換帳號／刪除及隔離檢測。自動清理由執行中的Hangfire主機處理；停止應用期間不會清理，重啟後由排程補處理到期資料。

## 2026-12-07 統一Parallel預設模型

Parallel appsettings.json的DefaultModel與新增的CanvasPlannerModel均設qwen3.5:4b；OllamaOptions兩個程式預設同步。Development與launchSettings無模型覆寫，外部環境／User Secrets未改動。HTTP請求不需硬填model，使用伺服器預設；離線AssistantChatChecks補兩種預設一致斷言，未執行。保留assistant-chat-window ID並補模型回應與畫布設定人工回歸。只做來源與JSON靜態檢查，未build、test、推論、DB或Migration；需使用者重新啟動Parallel並核對回應model。

## 2026-12-07 本機一般聊天思考延遲

Parallel一般聊天新增GeneralThink（預設false），Ollama請求明確傳think:false，避免將推理文字生成時間誤判為模型載入。canvas-edit省略think欄位，保持原流程。離線AssistantChatChecks新增一般聊天false與畫布省略斷言，尚未執行，不計MVC通過數。原20秒錯誤來自Visual Studio HTTP用戶端，Gateway仍為5分鐘；CLI以4096 context測得成功不能證明Gateway的16384 context與不同模型耗時相同。需由使用者將測試端逾時改300秒、確認生效模型一致，再以think=false及verbose比較首次／後續呼叫的載入與生成耗時。未執行推論、build、test、bundle或資料庫操作，無Migration。Parallel需使用者手動編譯並重啟後驗收。

## 2026-12-07 簡潔聊天小窗與按需說明

_AssistantChat.cshtml移除常駐能力與附件限制文字，移入標頭問號的說明浮層；附件改迴紋針、新對話與送出改圖示，保留aria-label及title。CSS改圓角整合輸入區、緊湊工具列及空狀態不佔位的狀態文字；JS補說明開關、外部點擊／Escape與焦點返回、真實按鈕觸發選檔、輸入高度隨文字調整。原後端限制、資料處理與送出規則不變。保留assistant-chat-window ID並補內部人工驗收，未增加自動通過數。已靜態解析JS、JSON與檢查修改內容，未build、test、bundle、DB、模型或瀏覽器驗收；無Migration。使用者仍需在MVC目錄手動npm run create-bundles（含yarn與gulp，可能還原套件及修改大量產物與lock，耗時可能較久），更新後驗收。

## 2026-12-07 聊天附件互動收尾

續查12月4日的左右泡泡、繁體顯示、即時送出與附件串接，補齊前端同一對話前後回合圖片合計數量／位元組上限，避免只驗證本次選取卻在後端才拒絕；中文IME選字時Escape不關閉聊天室。更新既有assistant-chat-window內部人工規格，不新增通過數。完成JS語法解析、catalog JSON／ID／executor及OpenCC來源靜態檢查；未build、test、bundle、模型或瀏覽器驗收，未操作DB。原12月4日附件讀取與離線Gateway案例仍未執行；無schema或Migration變更。

## 2026-12-04 聊天左右泡泡、送出習慣與附件

AssistantChat.js／CSS／Partial改為使用者靠右、助理靠左的內容寬度泡泡；送出立刻顯示訊息及等待，失敗標示並恢復原文字／附件，完整成功回合才保存，連點與新對話執行中阻擋。Enter送出、Shift+Enter換行、composition／229及compositionend短窗口保護中文選字。模型提示強化zh-TW，前端使用專案已存在opencc-js的cn2t UMD正規化繁體（網址與程式區段保留），由bundles.json新增獨立輸出，不安裝套件、不產生min檔。

AssistantAttachments在記憶體處理PNG／JPEG／WebP（對話最多四張、每張4MiB、合計8MiB、1600萬像素，檔頭檢查後完整解碼）及每次兩份UTF-8 TXT／MD／CSV（每份256KiB）、DOCX（每份2MiB，只讀word/document.xml本文）。文件合計12000字，ZIP展開／XML字元與DTD／外部實體受限制；PDF／DOC／掃描文件明示不支援，不使用磁碟暫存或網站媒體庫，不跟隨外部連結。訊息角色／圖片總數／文長沿用共用驗證，對話每則24000、總64000字，過長拒絕而不截斷。權限、站台及助理開關先檢查再做附件解碼；防偽維持。圖片只保留本頁記憶體，sessionStorage不保存Base64，換頁標記先前圖片不可再讀；文件擷取文字會留在本分頁對話。DB執行metadata不保存附件／訊息內容。

Parallel同步新增AiMessage.Images與Ollama raw base64映射，HTTP圖片驗證、canvas圖片拒絕、預先api/show確認vision，純文字模型422 ImagesUnsupported且不推論。圖片成功回應附X-Assistant-Images-Contract=1，MVC缺標頭明示服務未更新，不把被忽略的圖片當成功。一般模型預設num_ctx=16384、num_predict=2048，皆為伺服器控制及啟動驗證；實際速度與容量未驗證。未修改現有DefaultModel，版控設定目前qwen2.5-coder:7b；使用者測圖需在實際生效設定選擇已下載的qwen3.5:4b等視覺模型，再重新啟動Gateway。不變更畫布的獨立模型與額度。

新增sandbox/assistant-attachments實際記憶體附件fixture與斷言並綁定catalog／分派；更新舊輸入長度回歸及assistant-chat-window內部UI規格。Parallel scripts/AssistantChatChecks使用假HTTP檢查能力拒絕、圖片JSON及一般額度，不連真實模型，不計MVC通過數。新增執行器均未執行。僅JS語法、JSON／來源／綁定與diff靜態檢查；未build、test、bundle、模型、DB或瀏覽器驗收，不宣稱完整功能通過。沒有schema變更或Migration。

手動更新：MVC目錄npm run create-bundles（含yarn與gulp，可能還原套件、修改lock及大量產物，可能較久）；根目錄dotnet build src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj；Parallel根目錄dotnet build src/Parallel.Gateway/Parallel.Gateway.csproj。編譯可能還原相依並寫bin/obj，耗時依環境可能超過30秒。重啟兩個Local程序後，依上述人工操作驗收，不自動執行任何命令。

## 2026-12-04 系統認知頁移除重複語氣表單

Knowledge.cshtml 與 NavigationProvider 的顯示名稱縮短為「系統認知」，保留AiSystemKnowledge權限鍵、Knowledge路由及平台身分檢查。移除Knowledge的跨站語氣編輯區及Controller對應ViewData，頁面只呈現系統用途與功能認識；本站語氣仍在AI設定，本人偏好仍在個人頁。此次不變更偏好儲存或解析、不刪除資料，既有SystemPreference API相容與安全檢查保留。更新platform-access-and-context內部人工規格：短名、選單定位、無重複表單、站台設定保存及平台存取。僅JSON、來源與diff靜態檢查；未build、test、bundle、DB或瀏覽器驗收。無JS／schema變更，不需新bundle或Migration。

## 2026-12-04 共用助理系統認識與三層記憶

新增 SystemAiKnowledge：以維護的系統用途、八個功能對象／資料關係及能力限制建立新的共用助理知識，不讀取舊 canvas source 快取。它是人工維護的功能概述，不是自動完成全部功能分析、訓練模型或檢測通過。完整功能入口依當次 NavigationProvider 的站台版本、父層開關、功能開放與使用者檢視權篩選，知識卡僅提供可用功能的說明；沒有詳細規則的入口不猜測欄位。瀏覽器只提交當前Controller／Action，後端比對授權選單，未確認者不當成目前對象，更不推測商品／文章ID。本站名稱／店家名稱／語系／介紹由後端固定本站查詢，介紹轉純文字、最多2000字。JSON為不可信參考，不可覆蓋授權規則。未加入任何業務查詢（指定紀錄）、導頁或寫入工具。

選單分為平台專用系統AI知識與規則、本站AI記憶、我的AI偏好、AI設定及執行紀錄。Knowledge與SystemPreference API皆檢查IsPlatformAdministrator，不因網站同名授權而開放；系統對話預設以ScopeKind=0、assistant/system-style保存，跨站共用。個人頁及PersonalPreference API依AiPersonal檢視／編輯權保存Kind=2的本站本人assistant/personal-style；站台既有助理開關與語氣仍在Kind=1的conversation-style。偏好採本次要求、個人、本站、系統順序；站台新增inherit，個人不能開啟站台助理或擴權。兩種新保存皆防偽、站台核對、伺服器固定擁有者及Token並行保護，分類preference。

Memory頁保留舊URL與AiMemory權限鍵，改名本站AI記憶，不再顯示可誤認為設定入口的店家基本資料，不納入舊來源與個人資料；Personal只列新個人偏好，不把舊畫布語系當新助手偏好。舊資料不清除，但不參與新知識。新聊天Session回傳知識版本，前端使用v2+版本+站台+本人命名空間，不沿用舊畫布時期的聊天歷史，不刪除舊瀏覽器資料。本站基本背景會送至所選模型，提示已更新；維護原始碼路徑不傳給模型。執行metadata補KnowledgeVersion／CurrentFeature，頁面區分舊紀錄與本次知識版本及操作背景。

新增sandbox/ai-system-context、sandbox/ai-personal-preferences，實作並綁定授權父層／功能／檢視篩選、假頁面拒絕、背景純文字、無工具限制、穩定對象、三層偏好優先序與開關不擴權、範圍隔離、並行保護及舊資料不混入斷言。保留既有ID並更新分組及metadata白名單；平台／一般帳號與防偽、跨站、真實模型、多頁操作另列內部review，未列自動通過數。所有executor尚未執行，不宣稱SQL、HTTP、瀏覽器或模型效果通過。

本輪未執行build、test、bundle、Migration、資料庫或模型呼叫。沒有schema／Entity／Seed變更，不需新Migration。使用者需於MVC目錄手動npm run create-bundles（實際包含yarn套件還原與gulp buildDev，可能下載套件、修改lock file及大量資產，耗時可能超過30秒），並於根目錄手動dotnet build src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj（可能還原相依及寫bin/obj，耗時依環境）。重新啟動後需開放AiPersonal、驗證平台專用頁與各種授權組合、三層繼承，以及商品／文章頁試問系統用途並核對執行紀錄。

## 2026-12-04 區分店家偏好與系統元件知識

AiManagementController.Memory 預設只顯示店家／個人偏好，另以 knowledge 分類查看來源知識；AiObservationService 在分頁前套用分類，保留原站台／本人隔離。Memory Razor 新增分類連結與原生 details，不新增JS；展開只顯示用途、有效指紋前12字、片段數及最多12個合法樣式名稱，不回傳完整來源本文。零項設定明示規則尚未整理，不暗示資料無用或要求清空。未刪除或寫入任何DB資料、不變更schema、無Migration。保留 scoped-observations executor及ID，補分類計數與安全摘要斷言、人工切換與分頁規格。僅來源、JSON及diff靜態檢查；未執行build、test、bundle、DB或瀏覽器驗收。

## 2026-12-04 AI 管理子頁選單定位修正

SystemManagementController.AiSettings 與 AiManagementController.Memory／Activity 原先以中文顯示名稱設定 ViewData[Title]，但 Sidebar 以 PageName 鍵判斷 active／open。改用 AiSettings／AiMemory／AiActivity，頁面標題仍經 PageTitleMap 顯示中文，保留原URL與權限設定。補三頁內部人工定位驗收：父選單展開、子選單選中與中文頁籤。新觀測功能預設停用須由網站權限開放，無資料庫schema或Seed變更，不需新增Migration。僅靜態來源、JSON及diff檢查；未編譯、執行檢測、bundle、Migration或寫入DB。本次無JS變更。

## 2026-12-04 獨立 AI 管理與資料觀測

NavigationProvider 將既有 AiSettings 與隱藏 Execute 型 AiAssistant 移至 AiManagement；保留舊權限鍵與 SystemManagement/AiSettings 網址，不重寫既有權限資料。新增預設停用的 AiMemory、AiActivity 檢視頁。僅對 AI 分組補齊父層停用的子項 CRUD／Execute 邊界；只有隱藏使用權時不顯示空選單，既有子頁授權仍可顯示新分組。AI 設定權、觀測權與使用權保持分開。

AiManagementController、Memory／Activity Razor、AiObservationService 以唯讀查詢提供目前網站 Title／OrgName／Locale／Description、本站共用及本人偏好、明確允許的系統 canvas/source 知識安全摘要，另查本站本人新助理執行紀錄。查詢先隔離再分頁，每頁25筆，頁數1～10000；不呈現原始 Payload／來源本文／金鑰／內部路徑，不混入他站或他人個人資料。未知／損壞資料明示待確認；沒有數值權重時不虛構。系統來源資料只投影樣式與設定數，不作店家事實或瀏覽器通過證據。時間使用UTC+8。

新聊天室開始以現有 IAiMemoryStore 的本人 assistant/execution-log 範圍記錄安全 metadata：供應商、實際或設定模型、結果、耗時、採用語氣／詳細程度及偏好版本，State=observation；不記錄對話、圖片、金鑰，不加入提示詞。記錄為盡力保存，限時2秒，失敗只記安全警告而不丟棄回答；無法取得設定或未進入授權聊天流程者不冒充有模型執行紀錄。沒有回補既有畫布／匯入歷史或模型權重學習，尚未新增自動到期清理。既有記憶表與schema不變，未新增Migration。

保留 settings-isolation 與全部既有案例ID，補 AI 分組、隱藏使用權、父層撤權及既有授權恢復斷言。新增 AiManagement.Memory.scoped-observations（sandbox/ai-observation）、AiManagement.Activity.safe-run-metadata（sandbox/ai-activity），實作獨立記憶體fixture／來源安全投影／隔離／分頁／metadata白名單斷言並綁定分派；另外兩項瀏覽器／真實供應商規格為review且沒有executor，不列自動通過數。跨功能人工案例宣告requiredFeatures。所有新增執行器均尚未執行，不能宣稱SQL、HTTP、真實模型或瀏覽器驗證通過。

本輪只做來源、清單JSON／ID／來源／executor綁定與diff靜態檢查，未執行build、test、bundle、Migration、資料庫或真實模型。手動建議：根目錄 dotnet build src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj，可能還原相依及寫入bin/obj，耗時依環境可能超過30秒。前一輪新聊天室JS／CSS仍須依原說明在MVC目錄 npm run create-bundles，含yarn套件還原與gulp buildDev，可能修改lock file及大量產物，可能較久。本輪新增觀測頁不增加JS來源或bundle。重新啟動後由權限控制明確開放新觀測頁，再驗收空結果、分頁、切站、換帳號、父層停用與新聊天室實際紀錄。

## 2026-12-04 跨頁面後台助理與明確聊天偏好

新增後台共用聊天小窗與 AI 設定頁的獨立「啟用後台 AI 助理」、語氣及詳細程度。保留既有 AiEnabled 匯入／畫布行為；新助理開放條件為目前站台有效 AiAssistant 執行權與新開關，不以 AiSettings 設定權作聊天授權。設定讀寫依 AiSettings 檢視／編輯權；保存及聊天要求防偽與站台相符。原有五個 StoreSet 參數不變，使用既有 IAiMemoryStore 的站台 assistant/conversation-style 範圍，分類 preference，沿用並行 Token 與歷史，不清空 DB 或新增 Migration。

本機新聊天室以固定 Gateway 連線使用一般文字 messages 契約，不送 canvas-edit，不改 IWebsiteAiService 的 self=501 契約。外部沿用 IAiClient，補正 OpenAI assistant 歷史的 output_text 格式，沒有跨供應商備援。Parallel 程式與模型設定未修改，實際使用其 DefaultModel。第一版只有文字建議，沒有業務查詢／寫入／導頁工具；UI 明示限制及服務傳送，對話用 textContent，不渲染模型 HTML。sessionStorage 依站台與操作者分隔，完整回合跨頁保留、可清除，不自動寫入長期記憶；不傳當前頁面正文。

既有 sandbox/ai-settings 經 AiSettingsIsolation 呼叫 AssistantConversationChecks，新增獨立記憶體資料的預設／保存／重讀／隔離／版本／停用與輸入預算斷言；來源加入 catalog，保留 settings-isolation ID。provider-contracts 更新既有 OpenAI 歷史角色斷言。人工 assistant-chat-window 登記為 review，包含開關四組合、設定權與使用權分離、HTTP／防偽／撤權／切站、跨頁保留、安全呈現、失敗與本機／外部模型，不列自動通過數。未執行任何 executor、build、test、bundle、Migration、真實模型或 DB 操作。

JS／CSS 來源由既有 gulp 自動發現產生 min 檔，Razor 僅引用 min 檔。本次不產生 generated assets。使用者需在 src/EtheriT.Coker.Web.MVC 手動 npm run create-bundles；流程含 yarn 與 gulp buildDev，可能下載／還原套件並修改大量產物或 lock file，耗時可能超過 30 秒。另於根目錄手動 dotnet build src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj，可能還原相依與寫入 bin/obj。均需檢查結果並重啟 Local 後驗收，不能宣稱已通過。

## 2026-12-04 AI 連結與後續規劃證據取樣階段修正

最新複測已跑過先前第三輪無依據澄清停止分支，新的 Errors 指向 AiCanvasPlannerChecks 的文字轉待設定連結斷言。該條件仍從 systems.Last() 查找 WITHOUT an href attribute，但最後訊息為精簡語系校正，刻意不含規劃規則；因此不論其他連結條件是否成功，此條件一定無法通過。本次新增與 LastPlanContext 使用相同訊息索引的 LastPlanSystem，只在連結規劃斷言讀相應提示；語系提示的斷言仍讀最後訊息，不放寬連結 HTML、原文、Id、內容複核及呼叫數要求。

一併檢查後續單純使用 contexts.Last 的欄位：ConversationLocale 與 AvailableSettings 僅存在規劃請求，也改讀 LastPlanContext。UI 校正仍須維持精簡，不能把這些欄位重新塞回 UI 請求以迎合測試。連結斷言失敗的內部紀錄附狀態、HTML 相符布林、保留內容旗標與呼叫數，不含實際 HTML／提示／金鑰。保留原 provider-contracts ID 與 executor，人工對照預期補充文字轉連結保留原文與目的網址待設定；規格指紋會更新。

僅來源、JSON 與 diff 靜態檢查，未編譯、執行 runner、真實模型呼叫、DB 或 IIS 操作。不能宣稱整組測試已通過；使用者可手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，可能還原相依、寫 bin／obj，耗時依環境可能超過 30 秒，重啟後再複測。無前端 bundle／Migration。

## 2026-12-04 AI 無依據澄清耗盡重試後不再加開複核

最新 Local 結果 provider-contracts 不再是 JSON 欄位錯誤，而在「持續提出無依據澄清後，應停止而非當作必要問題」斷言失敗。此案例使用固定 HttpMessageHandler 回覆，不連真實模型；不能據此判定 AI 金鑰、網路或服務無法連線。靜態追蹤可見 CanvasAiPlanning 在第三輪只要 NeedsClarification 就設 finalReviewPending，連 HasGroundedClarification=false 也多呼叫一次，超過此失敗情境的三次規劃預算。

修正只有有效修改提案或具有目前畫布依據的澄清，才可進最後專用複核；第三輪仍無依據的澄清直接回 422、不修改畫布、不把問題交給客戶，訊息與有效提案缺複核區分。有效內容提案仍保留必要複核，不放寬驗證或增加總預算。

保留 provider-contracts ID，使用者名稱改為「AI 回覆處理與錯誤保護」，避免誤認是真實連線測試。加強原 executor 的 mock 呼叫數與 ModelCalls=3 斷言，內部失敗訊息只附狀態、澄清旗標與次數，不附客戶內容、金鑰或模型原文。既有「有效提案出現在第三輪」與真正必要澄清斷言保留；未執行，不宣稱通過。

本次僅靜態、JSON 與 diff 檢查，沒有真實 AI 呼叫、build、test、bundle、DB 或 IIS 操作。使用者可手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，可能還原相依並寫 bin／obj，耗時依環境可能超過 30 秒；重啟 Local 後複測 AI 項目。無 Migration 或前端 bundle 需求。

## 2026-12-04 後台瀏覽器檢測第一批與業務結果呈現

原後台 DiagnosticsPageRunner 只查 Action／Razor 是否存在，搭配服務／記憶體斷言，沒有使用已安裝的 Playwright。新增 BackofficeBrowserChecks、BackofficeBrowserHost，沿用每輪的 PublicBrowserSession；背景工作傳入瀏覽器工作階段，新增 browser executor 白名單與實際分派。第一批共六項：商品／文章／自訂頁面／自訂搜尋的真實頁面載入及 JS 初始化、商品列表搜尋／排序／換頁、瀏覽器錯誤偵測自我檢查。既有服務規則測試保留，不冒稱已做所有畫面操作。

瀏覽器請求僅指向固定 backoffice-diagnostics.invalid；無監聽端點、不使用真人 Cookie、不連實際站台 URL，不改登入服務。每案例建立 BackofficeSandboxFactory 的獨立記憶體 DB 與暫存根目錄；只在該容器替換 AuthenticationService，以測試身分執行實際 MVC ActionInvoker（含 Razor、ViewComponent、模型繫結及篩選器）。靜態 JS／CSS 讀取實際部署的 wwwroot，包括既有 min.js，不改產物。請求由 Route.Fulfill 完整回覆，沿用瀏覽器不可用代理、停用 ServiceWorker，不呼叫 Continue／Fetch；API 只允許列名的業務 Controller 中 Get 開頭且不含 Create／Delete／Send／Export／Download／Execute／Update 的 GET，非 GET 拒絕。請求逐一處理以保護 fixture DbContext／HttpContextAccessor；每次建立獨立 scope、固定 fixture 網站／帳號，加入 DiagnosticsSandboxScope，原 HTTP／工作送出替身維持阻擋。這不是正式登入、HTTP middleware 或 SQL 相容性的端到端驗證。

靜態檔限定 wwwroot 邊界及副檔名；父層／同前綴跳脫拒絕。外部字型以空樣式替代，外部圖片以離線佔位圖代替，不驗證字型／圖片外觀；其他外部可執行依賴標示失敗，不下載或送出。Browser pageerror、console error、必要文件／腳本／樣式／XHR／fetch 的 HTTP 失敗均收集，內部紀錄保留例外；畫面僅顯示易懂狀態，不展示 URL／例外／程式路徑。頁面不僅驗 HTTP 200：須有實際正文、對應功能容器、模組初始化函式及可見列表 DataSource 完成載入。browser 失敗不會變成系統規則通過；瀏覽器無法啟動列 Skipped，不計通過。

商品 browser-list-operations 建立／使用 45 筆獨立商品，實際 Fill／Press 搜尋與清除、Click 商品名稱欄遞增／遞減、Click 第二頁；DataGrid API 僅讀取狀態及已呈現資料作斷言，不用 API 直接改排序或頁碼。核對搜尋單筆、恢復總數、欄位排序方向與列順序、兩頁識別值無重複。沒有新增／編輯／刪除／付款的 browser 操作，這些既有項目仍是系統規則檢查，不能稱為 browser 已驗證。

browser/guards 使用同一收集器，在完全離線的頁面產生指定 JS 例外及必要腳本 404，斷言兩種事件確實收集；另檢查靜態路徑與讀取動作名稱的正反例。此 executor 需真實瀏覽器，不以文字案例或永遠成功替代。六項都有穩定 ID、步驟、可判斷結果、來源及 executor 綁定；依原站台版本／功能／父層篩選頁面，不把平台管理者身分當業務功能授權。尚未執行新 executor，不宣稱通過。

結果頁逐項標示「瀏覽器操作檢查／資料查詢檢查／系統規則檢查」，原基本檢查改名「頁面設定檢查」。移除反覆出現的 SQL／瀏覽器工程免責文字，不要求業務逐項重做已通過項目；操作指引保留作需要時的功能對照。規則項目只稱規則通過，browser 項目只稱已完成其列出的頁面動作；總數是各種檢查數，不代表每個功能都有完整瀏覽器案例。現有紀錄與客戶資料未改寫。新增 catalog executor 會變更範圍指紋，使用者需重新完整檢測。

本輪只做來源、白名單、JSON／ID／路徑／直接呼叫及 diff 靜態檢查；未 build、test、執行 Playwright、啟動臨時伺服器、連 DB、安裝套件／瀏覽器或操作 IIS。沒有新增套件，沒有前端來源／bundle 變更，不需 create-bundles。請使用者在根目錄手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"；可能還原相依、寫 bin／obj，耗時依環境且可能超過 30 秒。重啟 Local 後重新開始後台檢測，核對六個新項目、錯誤偵測自我檢查、篩選／停止／重啟及業務文案；瀏覽器或 fixture 失敗須讀內部紀錄處理，不能當成 SQL 或正式網站功能已通過。本批之後仍需逐頁建立其他業務操作 fixture／斷言，不能宣稱全後台新增保存皆已自動化。

## 2026-12-04 AI 規劃斷言與使用者頁面操作指引

最新 49-1.json 的唯一錯誤仍為 provider-contracts：AiCanvasPlannerChecks 的第 164 行讀最後一次模型訊息的 ValidationFeedback，但成功流程最後一次為精簡語系校正，該欄不存在。本次用 LastPlanContext 依沒有 UiMessageReview 標記選取最近規劃／複核請求，一併修正 TargetAliases、ValidationFeedback、PlanningAttempt、ValidationFailures、ReviewProposal、StyleContext、EditorStructure 與 ClarificationRejection 的同類讀取；語系校正本身仍讀最後一次訊息，原成功條件、呼叫數、版面及內容斷言不放寬。這是檢測程式修正，不改 AI 生成功能。未重跑，不能保證後續全部斷言通過。

結果 Partial 每組提供普通功能頁連結，每案例可展開「去哪裡操作與如何確認」。不直接顯示內部 Steps／Expected，避免來源、API、案例 ID 或開發規格洩漏。新增獨立 Verification（PageId／Steps／Expected），只可由目前適用案例頁面清單解析目標，不接受任意 URL；無適用頁面不提供跨功能連結與操作。一般唯讀列表依分頁／排序／篩選／空結果／載入給頁面操作，隔離／模擬案例未寫專用指引時明示無法在單一頁面直接重現，不虛構手動重現方式。

provider-contracts 提供 AI 設定與自訂頁面編輯器的人工對照：測試供應商／模型清單、專用頁選圖片區塊、AI 四欄操作、回覆／圖片連結／還原／失敗保留內容，明示實際模型服務使用與內部故障不等於頁面可直接重現。Verification 加入 scope 指紋，舊規格結果不冒用。新增到 sandbox/diagnostics-guards 的斷言：分頁指引、不展示內部規格、模擬案例標示、未啟用頁面無連結及操作。更新來源與保留既有案例 ID。

人工瀏覽器驗收：重新檢測後展開失敗項，核對頁面連結另開分頁且不自動寫入／詢問 AI；AI 指引需可到相應編輯器，未啟用自訂頁面不提供跨範圍連結；唯讀分頁等指引與內部模擬說明清楚區分。確認全部／未通過篩選、背景更新、還原結果、窄螢幕及普通文字跳脫仍正常，不顯示 API／原始碼／完整例外。此為內部人工 UI 回歸，未執行，不列自動通過數。

僅靜態來源、JSON、綁定與 diff 檢查；未 build、test、runner、bundle、Migration、DB 或瀏覽器驗收。修改 Razor 與 C#，無 JS／CSS bundle 來源變更，不需 create-bundles。使用者可手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"；可能還原套件、寫 bin／obj，耗時依環境且可能超過 30 秒，之後重啟 Local 重新檢測。未修改現有結果檔。

## 2026-12-04 Local 七項檢測失敗與系統案例遺漏

唯讀檢查 App_Data/BackofficeDiagnostics/49-1.json 的 Errors：匯入衝突 fixture 對全部 Websites 使用 SingleAsync，但記憶體建立時亦有 Seed 站台；改依 BackgroundOperationContext／LoginUserData 的站台 ID 選取。搜尋五項共用 Read 的正數 Id 驗證，誤拒內建文章 -1／商品 -2；新增實際解析器共用驗證，只讓搜尋列表的兩個固定保留值通過，其他列表負數／零／未知負數／非法文字仍拒絕，重複 ID 檢查保留。AI alias 斷言誤從最後的 UI 語系校正請求讀 TargetAliases，改讀上一個規劃請求，並斷言校正請求不攜帶 aliases；不變更 AI 生成功能或重新加入大上下文。

該份 53 頁結果未包含 SystemDiagnostics.Backoffice 或排程恢復案例。此頁沒有一般網站功能開關，原 catalog 只加入 Account／Welcome 共用路由，造成自身案例被篩除。本次加入 Backoffice 共用基礎路由；維持入口／工作提交的平台管理者檢查、站台／方案／父層及 requiredFeatures 篩選，不放寬其他業務功能。新增到既有 sandbox/diagnostics-guards 的實際斷言：空業務範圍仍有排程恢復案例、但不出現搜尋及商品；另驗證搜尋保留 ID 的正反例。

保留既有案例 ID，更新 model-and-query-guards、site-crawl-conflicts-isolated、automatic-search-load 規格及來源；AI provider-contracts 的 alias 斷言同步修正。修改規格後舊 scope 指紋結果不沿用；使用者需重新編譯啟動並開始完整檢測，才能包含原先漏掉的系統案例。不修改 App_Data 結果或把任何失敗改成通過。七項的這次錯誤皆出於檢測程式，不能當成原 SQL 逾時或 deadlock 再現，也不能保證後續全部斷言通過。

只讀取現有結果，完成靜態來源、JSON、executor 與 diff 檢查；未執行 runner、build、test、bundle、Migration、DB 或 IIS 操作。使用者可於根目錄手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，可能還原套件、寫 bin／obj，耗時依環境且可能超過 30 秒。重新啟動 Local 後執行完整檢測，核對新增排程恢復與這次修正案例的實際結果；未執行不宣稱通過。

## 2026-12-04 本機未架設站台的回收桶自動清理

使用者在 Local 還原完整 DB，但未架設全部站台。PurgeExpiredRecycleBinAsync 原本逐站清理時，缺少 Upload 目錄會從 GetRootPath 拋 DirectoryNotFoundException，阻斷後續站台。本次在 PurgeWebsiteAsync 查到站台後、引用掃描與回收資料載入前，先以原 IUploadPathResolver.GetRootPath 檢查；僅此檢查的 DirectoryNotFoundException 記 Warning 並略過，保留回收紀錄、關聯及實體檔案，不建立目錄，也不改成已清理。按站台 ID 固定順序處理，下一個站台繼續；目錄恢復後下輪重試保留資料。其他 IO／權限／資料錯誤、清理期間目錄消失仍回報失敗，不吞掉錯誤或改變手動永久刪除規則。Directory.Exists 本身無法區分目錄不存在與部分不可存取情況，因此此處明示目錄不可用，不宣稱辨識出共享服務或權限故障原因。

新增 FileManagement.Index.sandbox-file-purge-missing-root，綁定 sandbox/file-purge-missing-root 及白名單／分派；使用真實 UploadPathResolver、FileRecycleStorage 與清理工作，獨立記憶體 DB／暫存根目錄及引用掃描替身，驗證缺失站台先出現、無引用掃描／無建目錄／保留回收紀錄、後續正常站台清檔、目錄恢復後重跑、其他 IO 例外不被吞掉。補充清單來源路徑。未執行 runner，不宣稱 SQL／共享目錄／瀏覽器通過。

人工驗收需在 Local 還原 DB 的測試副本，由使用者執行新清理工作：缺目錄只記略過、不新增 Hangfire 失敗，其他已架設站台繼續；確認缺失站台回收紀錄不被關閉。Hangfire 舊失敗紀錄不會因來源修正自動消失，舊紀錄不能當作新版本仍失敗的證據。此回歸不授權 Codex 執行工作、刪檔或改客戶 DB。

僅靜態來源／JSON／綁定與 diff 檢查；未 build、test、bundle、Migration、連 DB 或操作 IIS。無 schema／前端變更。使用者可於根目錄手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"；可能還原套件、寫 bin／obj，耗時依環境且可能超過 30 秒。編譯重啟後執行新增記憶體案例，真實清理另由使用者在測試環境驗證。

## 2026-12-04 歷史回填退出每日排程與多層草稿補修

依使用者唯讀結果，74 站共 222 筆 PageText 歷史回填皆 Completed，失敗／剩餘零；現有 24 筆選單與 1 筆文章的 PageText NULL 對應 HTML 均 NULL，不視為舊批次回填失敗。BackgroundJobService 改 RemoveIfExists("PageTextBackfill")，讓下次初始化移除已儲存的每日註冊；不刪除業務資料／回填狀態，也不取消已排隊或執行中工作。HTML 舊屬性補修仍保留每日註冊，等使用者確認剩餘四筆草稿修好後再另行退出。

PageTextMaintenance.RetryFailed 保留登入站台來源並加入防偽；沒有新增站台輸入參數。失敗類型重設後立即排入 RunForWebsite；Pending／Running 也可重排續跑，但不清除游標。已完成類型不重設、其他站台不修改，無待處理時不排工作。工作入列失敗記錄例外並回 503，已保存的 Pending 進度可再次排入，不顯示假成功。Run 舊入口保留，與單站入口共用分散式鎖；單站只初始化及處理有效目標站台。每輪原有 90 分鐘預算不變，超過預算的剩餘進度可由人工重試續跑，不再承諾隔日自動回填。防偽與真實排入／共用鎖僅人工環境驗收，尚未執行。

四筆 WebMenu 候選都在 Draft，包含 &amp;quot; 等整份文件的多層編碼。舊 StringHandler 解碼可能在仍為 &lt;div 的階段停止。HTML 補修新增共同 NormalizeStoredAttributes，最多解五層、看到實際元素即停止，然後只轉換 YTmodal_frame 舊屬性；沒有屬性變更不重存。草稿及元件以單層 HtmlEncode 保存，不再透過會先額外解碼的 StringHandler.HtmlEncode。僅草稿變更時保留已發布 HTML／CSS／PageText，原條件更新仍以原 Html／SaveHtml 防止覆蓋編輯。不全域更改 StringHandler 或其他內容流程。

新增 historical-maintenance 記憶體 executor 並綁 Supports／分派及清單：實際註冊的歷史排程退出與其他排程保留、0–3 層草稿解碼與屬性改名、影片網址／標題／按鈕／跳脫文字保留、重跑冪等、空內容、API 入列失敗／恢復、單站 Job 參數、其他站台／已完成／待處理游標保留。新 fixture 不連 SQL、不提交真實工作、不執行資料回填；本次未執行，不能宣稱 SQL 更新或權限管線通過。新增 historical-maintenance-sql 內部人工規格涵蓋四筆草稿、已發布內容保留、樂觀並行、HTTP 登入／防偽／站台隔離、分散鎖及預算後續跑；不綁假 executor、不計自動通過數。

僅完成靜態來源、JSON、引用與 diff 檢查。未 build、test、bundle、Migration、連 DB、執行排程或操作 IIS。無 schema 或前端產物變更。使用者可在根目錄手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，可能還原相依、寫 bin／obj，耗時依環境且可能超過 30 秒；啟動後才會套用排程註冊調整。先在隔離 SQL 環境驗收，再由使用者依原部署流程套用，重新跑唯讀 HTML 候選查詢；尚未確認四筆資料修復，不自動取消 HTML 補修。

## 2026-12-04 啟動後排程註冊與 SQL 暫時失敗恢復

移除 Program.cs 在 app.Run 前直接解析 BackgroundJobService 並呼叫 InitializeJobs 的流程，改註冊 RecurringJobInitializationService。背景服務等待 ApplicationStarted，回呼只發出訊號，不執行 SQL；網站啟動後才在受保護的委派內建立 scope、解析服務與註冊排程，解析或註冊失敗均記錄完整例外而不向 Host 傳遞。既有 BackgroundService 例外政策維持不變。

每輪最多三次：第一次立即執行，失敗後隔 5 秒、30 秒重試；第三次失敗記錄 Error，等待 5 分鐘再開始下一輪。成功記錄 Information 並結束初始化服務，不持續重註冊。InitializeJobs 保留原固定 ID、排程、停用移除規則及金流開關，部分成功後可重新 AddOrUpdate／RemoveIfExists，不直接執行業務工作。註冊未完成時不宣稱排程全部正常；既有已保存排程仍由 Hangfire 管理。

停止網站會取消啟動訊號與重試間隔的等待，不再發起下一次註冊。已進行中的同步 Hangfire／SQL 呼叫仍受原連線與命令逾時控制，不能宣稱可即刻中斷。此變更只隔離排程註冊例外，不保證 SQL 中斷時其他啟動相依、Hangfire 本身或需要 DB 的頁面正常。

新增 SystemDiagnostics.Backoffice.recurring-job-initialization，綁定 sandbox/recurring-job-initialization 並加入 Supports 白名單及分派，實作真實重試控制流程的記憶體斷言：啟動前不執行、成功一次即停止、前四次失敗後第五次成功、5 秒／30 秒／5 分鐘間隔與下一輪、Warning／Error／成功日誌、延後等待與啟動前取消。替身不連 SQL、不提交排程、不實際等待，不等於 IIS／SQL 故障恢復通過。執行器已實作但本次未執行。

新增 recurring-job-startup-recovery 內部人工規格，要求獨立 AP／SQL 測試環境阻擋及恢復測試連線，檢查程序啟動、失敗日誌、無須 IIS 重啟即可補註冊、固定 ID、部分成功重試、停用規則與關站；不將需要 DB 的頁面可用性當作本修改承諾。未綁 executor、不計自動通過數；真實 SQL 及 IIS 驗收未執行。

僅做靜態來源、JSON、executor 綁定與 diff 檢查；未執行 build、test、bundle、Migration、DB 或 IIS 操作。無 schema／前端資產變更，不需 Migration／bundle。使用者可於根目錄手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，確認新 hosted service 與診斷執行器編譯；可能還原相依、寫入 bin／obj，耗時依環境且可能超過 30 秒。編譯啟動後可於後台功能測試執行新增記憶體案例，真實恢復驗收另在隔離環境完成。

## 2026-12-04 背景流量工作死結風險修正

依 stdout 的 SQL 1205 確認 UserHabitsWorking.HabitCollection 與 RemoteDailyStatisticsWorking.AggregateDate 各自成為死結犧牲者；沒有 deadlock graph，不能斷言兩者互鎖或將登入逾時歸因於死結。

行為整理原先一次更新所有 TimeOnPage=0 的列，改為以起始最大 Id 固定範圍、按 Id 每批最多 500 筆更新，略過已不完整列，實際寫入時重驗停留時間及狀態。保持原本零停留列（含未處理及已完成）標記不完整的結果，避免重複寫入與較大單筆更新交易；加入 Hangfire 同方法不並行執行限制。這個限制不會讓其他方法或前台心跳停止，也不是全資料庫互斥鎖。

流量彙總改在寫入交易前，單次讀取當天必要欄位至連線專用暫存表；來源筆數、時／日／頁面彙總使用同一份資料。保留原統計規則、版本與統計／熱門度寫入原子性，失敗回滾、清理暫存表並重新拋出。暫存資料不是 SQL SNAPSHOT 隔離，也不能保證來源讀取完全不等待或不發生死結；不使用 NOLOCK／READPAST 隱藏來源。tempdb 用量與讀取耗時須在隔離 SQL 環境確認。

新增 Remote.Index.background-contention 內部人工規格並補背景工作來源路徑：涵蓋跨 500 筆邊界、跳過已不完整、選取後收到心跳、起始範圍後新增流量、重複排程、與彙總／保留清理並行、兩站隔離、固定來源統計、失敗回滾及恢復重跑。此回歸必須驗證 SQL Server 真實鎖定、交易與執行計畫，記憶體替身無法判斷 deadlock；不綁虛假 executor、不納入使用者自動檢測或通過數。未執行上述案例。

僅檢查來源、JSON、直接引用及 diff，未 build、test、Migration 或連 DB。本次無 schema 變更，不需新 Migration 或前端 bundle。使用者可在專案根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"；會編譯、可能還原相依並寫入 bin／obj，耗時依本機與還原狀態，可能超過 30 秒。實際並行驗收會更新測試資料，只能由使用者在獨立測試資料庫執行，不應對客戶資料庫製造死結。

為確認原始死結，請於 DB 伺服器 SSMS 的 Management → Extended Events → Sessions → system_health → package0.event_file 查看已保存的 xml_deadlock_report，依事件時間與應用程式識別核對並匯出 XML／XDL；只讀取既有紀錄，不新增 session、不重跑寫入 SQL。須核對事件顯示時區，既有檔案可能已輪替，沒有事件不等於未發生。

## 2026-12-03 MVC bundle 增量處理與設定集中

scriptMappings 的有效契約為原檔複製，與 scripts 的合併／壓縮流程分開。保留來源的 BOM、換行及全部位元組，不編譯、不合併、不壓縮、不做文字轉換；完整來源與輸出內容相同才略過。本節取代先前移除 BOM 的處理建議，避免以修改套件格式消除 Git 差異。已有產物若曾被壓縮或移除 BOM，使用者下一次執行資產流程時會恢復成套件原檔；相依未更新、輸出未變時後續執行不重寫。一般 JavaScript bundle 快取包含來源內容、設定、套件 manifest／lock file、開發／正式模式及生成的全域資料，並核對輸出內容。快取僅於使用者建置時寫入 obj/gulp-script-cache.json。非 mappings 的 CSS／LESS bundle 維持重建以保留圖片與字型處理。

內部人工驗收：於開發副本選取有 BOM 的 CSS、原始／壓縮 JS 及其他 mapping 資產，執行既有資產流程後逐一核對輸出與對應套件來源位元組相同；未改來源再次執行，mapping 輸出內容及最後寫入時間保持不變。來源內容更新或輸出遺失時才複製。此為建置流程驗收，沒有新增後台業務案例或自動 executor，未執行、不計通過數；發布 Git 舊基準的差異不能代替兩次產物內容／寫入時間比較。

bundles.json 的 globals 宣告資料產生器；Gulp 不再依 CokerCore.min.js 檔名分支或排除其快取。生成的地址字典參與快取判斷；已列入明確 bundle 的來源不再另產生個別 min.js，但 MenuEditorForm.js 等未被 bundle 收錄的獨立頁面腳本仍正常產生。不刪除既有產物。

更新既有 Page.Index.menu 與 SystemManagement.Index.address-display-language 人工驗收規格，保留 ID、不綁 executor、不列使用者自動檢測或通過數。驗收需隔離測試站與權限帳號，涵蓋獨立選單表單初始化、編輯／取消／保存重開、無權限拒絕，以及首次建置／快取命中／模式切換後的地址字典、中文選項與搜尋。

使用者可在 MVC 目錄手動執行 npm run build，連續兩次核對耗時、未變更 JavaScript 產物不重寫；再於開發副本修改一支來源確認相應 bundle 更新，移除一個測試輸出確認重建。npm run create-bundles 可驗證開發監看及修改後更新，再停止監看並執行 npm run build 核對正式模式重建。這些命令會執行 Yarn，可能連網還原相依、修改 lock file、產生多個資產與 obj 快取；create-bundles 持續監看，耗時依環境。本次不執行這些流程，也不刪除產物。

瀏覽器須停用快取並重新載入，實際操作網站地圖編輯、列表搜尋／排序／分頁、公司地址搜尋、報表檢視器／設計器（有啟用才測）、彈窗、圖示及輪播；不可只看 HTTP 200。核對 Console 無新增錯誤、Network 無缺檔、報表工具列／參數／換頁及版面樣式正常。資料寫入僅由使用者在隔離測試站手動驗收，外部寄送／金流／物流不屬本次測試。

僅完成來源、JSON 與 JavaScript 語法及 diff 靜態檢查；未執行功能案例、build、bundle 或瀏覽器驗收。使用者提供的 50 秒／5.57 秒僅為前一版建置計時，不能作為本輪功能通過證據。

## 2026-12-02 Platform 地址搜尋選取同步修正

CompanyAddressEditor.vue 的搜尋 directive 原先在 v-model mounted／updated 寫入 select 選取值之前刷新，可能顯示預設不指定／不選擇，與台灣地址欄位不一致。改為明確傳入各欄模型值，於 nextTick 等待 Vue 完成選項與選取更新後同步顯示；元件卸載後不刷新，不觸發 change 或清除地址。三個搜尋選單共用此流程。

更新 overseas-regions 人工規格，涵蓋公司資料與選項不同載入順序、既有台灣地址、同元件換公司、跨國草稿與保存重開。此為人工回歸，未綁 executor、不列自動通過數。僅靜態檢查，未執行測試、build 或 bundle。使用者需在 Platform 專案手動 npm run create-bundles；流程可能安裝相依、更新 lock file、重建資產並持續監看，耗時依環境。

## 2026-12-02 WebData 整合衝突排除

合併 CompanyInfoEdit 的兩方程式：保留 readonly 清除、查詢提示清除及既有統編鎖定標籤。保留整合後頁尾儲存／離開按鈕 selector 與送出停用統編，以及原共用地址搜尋功能。更新 SystemManagement.Index.company 人工回歸規格，涵蓋鎖定標籤、查詢提示、按鈕事件、地址搜尋及保存。僅靜態檢查與語法檢查，未執行功能測試、build 或 bundle；未操作 Git index／提交。兩端既有其他修改保留。

## 2026-12-02 地址下拉選單輸入篩選

新增共用 AddressSelect.js，MVC bundles.json 載入、Platform CompanyAddressEditor.vue 以 directive 管理生命週期；WebData.js 在重新呈現選項時同步顯示、停用與選取值。保留原 select 與 change 管線，輸入只篩選選項文字及原值，不直接寫入地址。支援國家、行政區及台灣鄉鎮（含郵碼），鍵盤上下選取、Enter、Escape、Tab、無結果及選填空值。未新增相依或外部 API。

更新 overseas-regions 人工規格，包含搜尋、鍵盤、中文輸入、停用與草稿往返；不綁自動 executor、不列通過數。只做語法、JSON 與 diff 靜態檢查，未執行功能測試／build／bundle。兩端各自手動 npm run create-bundles 後驗收；原流程可能下載相依、更新 lock file、產生資產並持續監看，耗時依環境，本次未執行。

## 2026-12-02 地址來源與規則收斂（取代先前多來源方案）

移除 InternationalAddressMetadata.json、Google libaddressinput 格式快照及授權引用，並移除兩端 country-region-data 相依與 bundle 引用。AddressDisplayNames.cjs 直接從 CLDR containment、英文名稱與中文譯名產生國家／第一層行政區選項；OpenCC 僅負責繁體轉換。MVC WebData.js、Platform CompanyAddressEditor.vue 使用同一份 catalog，保留未知舊值及各國草稿，不對舊值批次改寫。

InternationalAddressRules.cs 改為單一海外選填欄位契約：行政區、城市、郵遞區號、詳細地址；不再使用逐國格式與必填規則。台灣維持既有縣市／鄉鎮／地址同列、郵碼隱藏保存。TaiwanAddress.json 暫保留為後端相容資料，因原 jquery-twzipcode 資產未納入 Git，不能讓 Shared 編譯依賴缺少的前端檔案。自訂程式只負責元件、舊資料相容與儲存，不宣稱直接使用 Google 原生函式庫或全球城市選單。

更新 sandbox/company-address 斷言為海外共用欄位順序；更新 overseas-regions、address-contracts 人工／自動規格及 check-address-regions.cjs 的真實 CLDR 資料來源。保留案例 ID，不增加通過數。檢查來源引用、語法、JSON 與 diff；未執行 runner、build、bundle、安裝、Migration 或資料寫入。使用者既有 Migration、lock file、generated assets 不改寫。本次不需要新 Migration。

使用者需於 MVC、Platform 目錄各自執行 npm run create-bundles，重新套用來源與相依；原腳本可能下載相依、更新 lock file、重建大量資產並持續監看，耗時依環境。手動驗收中國顯示中文、台灣往返草稿、未知行政區保存、兩端儲存後 Public 結構化地址一致。本次未執行。

## 2026-12-02 CLDR 中文行政區繼承修正與檔案來源釐清

實際讀取使用者已產生的 CokerCore.min.js，確認 CokerAddressDisplayNames.Regions.CN 為空；不是使用者少建 JSON，也不是僅瀏覽器快取問題。CLDR 的 zh_Hant 明確以 root 為父層，不自動繼承 zh，因此原轉接只取 zh_Hant 時沒有中文省名。AddressDisplayNames.cjs 改為明確合併 zh 與 zh_Hant，再依原 OpenCC 規則轉繁體；不足1000筆中文行政區時直接中止資產產生，不允許空譯名表靜默回退英文。country-region-data 4.1.0 實際代碼為 Heilongjiang=HL、Hainan=HI、Chongqing=CQ，新代碼可直接對應 CLDR，舊代碼仍透過 aliases 處理。

補充 check-address-localization.cjs 的黑龍江省回歸，並更新既有 address-display-language 人工規格。這次只改轉接錯誤、既有回歸規格與文件，不增加另一套 JSON、套件或資料庫欄位。僅唯讀檢查現有套件 XML／區域代碼／bundle 內容、語法與 diff，未重建資產或執行測試 runner。仍由使用者在 MVC、Platform 專案目錄手動 npm run create-bundles 套用修正；會產生資產、可能依原腳本還原相依／更新 lock file並持續監看，耗時依環境，本次未執行。

來源責任：InternationalAddressMetadata.json、TaiwanAddress.json 確實由 Codex 從外部來源擷取並轉存到專案；AddressEditorState、AddressDisplayNames、InternationalAddressRules、CompanyAddress 與 UI 轉接也確實由 Codex 撰寫。這是外部資料加自訂整合，不能稱為未自行新增檔案或原封不動使用 Google 原生函式庫。使用者不需要手寫 JSON 或譯名；Migration 指令本輪未執行、使用者已產生的 Migration／Snapshot 未由本輪改寫。

## 2026-12-02 國家與省州選單顯示語系統一

修正國家名稱混合本地語言、行政區沿用英文的情況。共用 AddressDisplayNames.cjs 在產生資產時使用 cldr 8.0.0 的國家／行政區譯名與 deprecated subdivision aliases（例如 CN46 對應新 CLDR 代碼），以 zh_Hant 為顯示語系；CLDR 繼承 zh 的簡體資料再由 opencc-js 1.0.5 Converter cn→tw 轉成繁體。不是自行編輯各國／各省翻譯表，無譯名或多對一無法安全判斷時才保留來源名稱。

兩端 package.json 新增這兩個 build-time devDependencies；沒有安裝／還原、修改 lock file、執行 build 或 bundle。MVC gulpfile.js 將處理後的顯示名稱字典放入 CokerCore bundle，Platform vite.config.ts 透過 define 注入同一函式的結果。完整 CLDR／OpenCC 程式與原始字典不放入瀏覽器，也不在執行時請求外部翻譯服務。新相依可能下載較多 CLDR 資料，因此安裝與首次 bundle 可能較久；本次未執行。

Shared AddressEditorState.js／.d.ts 新增 countryLabel／regionLabel，MVC WebData.js 與 Platform CompanyAddressEditor.vue 都只更新選項顯示文字，不改 option value；例如 Hainan 顯示海南省，Chongqing 顯示重慶市，原資料仍維持 Hainan／Chongqing。未知舊地址、自訂名稱與草稿原文不變。CompanyAddress.cs 的未翻譯國家備援改用 EnglishName，避免受每個 CultureInfo 建構來源而混出 Belgien 等本地語言。既有台灣中文縣市／鄉鎮不轉換。本次不修改 Entity、Mapping、Migration 或資料庫。

新增 CLDR、Unicode CLDR、OpenCC 的來源授權檔，透過 Shared.csproj 帶入 ThirdPartyNotices。新增 scripts/check-address-localization.cjs，安裝相依後可手動呼叫真實 CLDR／OpenCC，斷言德國／比利時、海南省／重慶市、舊代碼對應、缺譯名原文保留與地址值不變；這是內部記憶體 runner，未綁 MVC 自動清單、不計通過數。新增 address-display-language 人工規格，驗證兩端的國家及省州選單、保存重開與未知值。

目前只做 JS／Vue／Vite TypeScript 語法解析、JSON 與 diff 靜態檢查，未執行 C# 編譯、型別檢查、合約 runner、功能測試、瀏覽器或資料寫入；未宣稱實際譯名字典已產生或畫面驗收通過。

請在 MVC、Platform 專案目錄各自手動執行 npm run create-bundles；既有流程會取得新 devDependencies、可能改 lock file，再重建資產並持續監看，耗時依環境且可能較長。本次不自行產生 min.js。需要確認共用 C# 備援欄位時，可在根目錄手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" 與 dotnet build "src/EtheriT.Coker.Web.Platform/EtheriT.Coker.Web.Platform.csproj"；可能還原相依並寫入 bin／obj，耗時依環境。可在 MVC 目錄手動 node scripts/check-address-localization.cjs，僅讀取本機相依與記憶體、不連網／DB、不產生檔案。本次均未執行，不需新 Migration。

## 2026-12-02 海外省州選單實際套件整合

釐清來源：前一版只使用 Google libaddressinput 的格式 metadata 快照，並非接入其 C++／Java 原生函式庫，也不含海外行政區清單。InternationalAddressRules.cs、AddressEditorState.js 與兩端呈現程式是本專案轉接層，不應將其稱為已安裝 Google 套件。

本次在 MVC、Platform 的 package.json 實際新增並固定 country-region-data 4.1.0（MIT）。官方來源：https://github.com/country-regions/country-region-data 。套件提供國家與第一層行政區（省、州、都道府縣等），不含全球城市清單，行政區名稱沿用套件原資料。台灣仍使用既有中文縣市／鄉鎮與郵碼；海外城市仍可自由輸入，不宣稱已完成全球城市連動。

本次檔案：兩端 package.json 新增相依；MVC bundles.json 在共用地址模組前載入套件 dist/data-umd.js；WebData.js 從 countryRegionData.allCountries 建立行政區索引並以共用方法提供海外下拉選單；Platform CompanyAddressEditor.vue 直接 import 套件 allCountries，使用同一份 regionIndex／regionOptions 轉接。Shared AddressEditorState.js／.d.ts 新增這兩個函式，有清單時顯示選填行政區；沒有清單時保留文字輸入。舊名稱不在清單內時保留原文，不強制轉換；可選「自行輸入」填自訂名稱。原各國草稿隔離、Form.js 整組讀寫與原資料庫欄位維持。

Google metadata 仍負責欄位名稱與順序；行政區套件負責選項。套件清單若提供某國行政區但格式沒有該欄，增加選填行政區供使用者操作；完整地址組合仍採後端相同規則順序，額外既有欄位不丟失。不逐國寫行政區表，不在執行時從 CDN 或外部地址 API 取得客戶地址。新增 country-region-data.LICENSE，並將兩個來源的授權文件透過 Shared.csproj 帶入輸出／發布的 ThirdPartyNotices。

更新 legacy-address／新增 overseas-regions 人工規格，涵蓋中國、美國、日本省州選項、套件資料名稱、未知舊名稱、自行輸入、城市仍可手填、跨國草稿往返、台灣保持中文與三碼郵區、共用表單回存。新增 scripts/check-address-regions.cjs：安裝相依後直接載入真實套件資料，斷言中國、美國、日本選項數、台灣來源與未知國家備援。這是內部獨立記憶體 runner，未綁 MVC 自動清單、未執行，不代表瀏覽器／SQL／安裝成功；新增規格不代表通過。

目前只完成 manifest 與程式整合、JS／Vue 語法及 JSON／diff 靜態檢查。依專案規則沒有執行套件安裝／還原、修改 lock file、bundle、build 或功能測試；node_modules 目前尚無此相依，因此不能宣稱已安裝或編譯通過。不要只重新編譯 C# 期待新省州清單生效。

請分別在 src/EtheriT.Coker.Web.MVC 與 src/EtheriT.Coker.Web.Platform 手動執行 npm run create-bundles。MVC 原腳本 yarn 會取得新相依並由 gulp 更新 CokerCore.min.js／WebData.min.js；Platform ensure-dependencies 會偵測 manifest 與 lock／node_modules 不一致，必要時 npm install，再由 Vite 更新資產。會連網下載套件、可能更新 lock file、重建多個產物並持續監看，耗時依環境且可能較長，本次不執行。完成後重啟 MVC 並重新整理測試兩端。可於 MVC 目錄手動 node scripts/check-address-regions.cjs 驗證實際套件資料，只讀 node_modules 與記憶體、不連資料庫／網路、不寫檔；本次未執行。不需新的 Migration。

## 2026-12-02 國際地址 metadata 與共用表單元件

本節取代前述各頁自行處理國家切換的過渡方案。採 Google libaddressinput 的國家層級 metadata，共252筆，來源為 https://github.com/google/libaddressinput/blob/master/cpp/src/region_metadata_constants.cc ，擷取日期2026-12-02。InternationalAddressMetadata.json 標明來源、日期與轉換範圍，保留 libaddressinput.LICENSE（Apache-2.0）。只使用既有欄位可表達的國家、行政區、城市、郵碼、詳細地址；更細區域保留於詳細地址，不冒充城市。這是本機格式資料，不是遠端地址驗證／可投遞性服務，不上傳客戶地址，也沒有安裝新套件。各國必填規則不直接套用，保留本系統行政區選填的業務要求。

### 本次原始碼變更

- Application.Shared/Company/InternationalAddressMetadata.json、libaddressinput.LICENSE、InternationalAddressRules.cs、Application.Shared.csproj：內嵌國際格式資料，提供共同欄位、順序、語意名稱及未知規則備援。欄位名稱以 metadata 的 province／state／prefecture／district 等類型翻譯，沒有逐國 switch 清單。缺少規則時使用完整詳細地址，既有額外值仍保留可見，不靜默丟棄。
- Application.Shared/Company/CompanyAddress.cs：海外完整地址相容字串改用共用規則的欄位順序；台灣維持既有相容格式，Public 仍使用同一資料模型與讀取規則。本次不新增 schema，不修改使用者已產生的 AddCompanyStructuredAddress Migration／Snapshot。
- Application.Shared/Company/AddressEditorState.js、AddressEditorState.d.ts：MVC 與 Vue 真正共用同一份狀態模組，依國家分別保存當次編輯草稿；首次切到其他國家空白，不帶前國行政區／街道；切回恢復該國草稿。完整地址模式首次以目前文字提供備援，後續也獨立暫存；改載公司時重置所有草稿。草稿僅存於元件記憶體，只送出目前國家，不寫入 localStorage 或伺服器。
- Web.MVC/wwwroot/js/CokerCore/Address.js：新增國際地址元件的 init／setData／getData／changeCountry，集中處理完整欄位與停用／隱藏欄位讀取；支援表單帶入時自動初始化，頁面只負責呈現。
- Web.MVC/wwwroot/js/CokerCore/Form.js：新增 data-form-type=address，insertData 在一般欄位後整組帶入，支援 Pascal／camel 名稱與不同屬性順序；getJson 平鋪六個地址欄位，不再由網站資料頁逐欄補值。一般欄位帶入不改動地址。
- Web.MVC/wwwroot/js/CokerCore/Others.js：既有 Zipcode 介面偵測新 address 元件後轉接共用元件；舊台灣元件保留 init／setData／getData 及字串契約，以共用解析辨識連寫／空白分隔地址，未知原文不丟、路名內部空白保留，避免輸出 null／undefined 文字。沒有把所有舊 zipcode 頁面改成國際地址 UI。
- Web.MVC/Views/SystemManagement/WebData.cshtml、wwwroot/js/SystemManagement/WebData.js：採共用元件與 metadata，Razor 初始及腳本切換後均依同一份規則控制欄位；台灣維持同列縣市／鄉鎮／地址、郵碼併鄉鎮且無常駐說明，海外保留相同視覺樣式。
- Web.MVC/bundles.json：CokerCore 在 Address.js／Form.js／Others.js 前載入 Shared 狀態模組，不直接引用未壓縮腳本繞過既有 bundle。
- Web.Platform/Controllers/Api/CustomersController.cs：有既有平台權限的 address-options API 提供同一份 Rules／Taiwan／Countries。
- Web.Platform/ClientApp/src/components/CompanyAddressEditor.vue：透過來源 import 使用同一個 Shared JS 模組及 API 規則，移除重複國家判定與冗長常駐說明；一般客戶頁與快速新增皆沿用此元件。
- Web.MVC/Diagnostics/BackofficeSandboxCompanyAddressChecks.cs、backoffice-cases.json：沿用 sandbox/company-address，增加國家資料完整性與中國、日本、香港、英國、未知規則斷言；更新 legacy-address 並新增 address-form-integration 人工規格，涵蓋草稿隔離、Form.insertData／getJson、隱藏郵碼、舊 Zipcode 相容與權限／站台隔離。不增加尚未執行的通過數。
- Web.MVC/scripts/check-address-state.cjs：獨立記憶體 runner，斷言首次跨國空白、台灣與中國草稿往返、5／6碼保留、完整地址獨立暫存、換公司清除草稿、回傳值不污染內部狀態與舊地址解析。此 runner 不綁 MVC 自動檢測清單，未執行，不能宣稱瀏覽器、SQL 或 Form DOM 管線通過。

### 驗證與手動更新

只做 JS／Vue 語法解析、JSON／來源路徑／bundle 順序／案例 ID 與 executor 靜態檢查及 diff。未執行 build、型別檢查、test、Node 合約 runner、瀏覽器、SQL、bundle 或 Migration。

可於 src/EtheriT.Coker.Web.MVC 手動執行 node scripts/check-address-state.cjs；只操作獨立記憶體物件，不連資料庫／網路，不產生檔案，不代表真實瀏覽器或表單已驗收。實際 Form 與舊會員地址頁請依人工規格操作。

請在 MVC、Platform 專案目錄各自手動 npm run create-bundles。MVC 更新 CokerCore.min.js 與 WebData.min.js，既有 yarn／gulp 流程可能下載相依、修改 lock file、重建多個資產並持續監看；Platform 既有相依與授權檢查可能觸發 npm install，再進行 Vite 開發監看。兩者可能較久，本次不執行。另於根目錄手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"、dotnet build "src/EtheriT.Coker.Web.Platform/EtheriT.Coker.Web.Platform.csproj" 及 dotnet build "src/EtheriT.Coker.Web.Public/EtheriT.Coker.Web.Public.csproj"，確認共用類別與 Razor；會編譯、可能還原套件、寫入 bin／obj，專案既有前端流程也可能執行，耗時依環境。本次沒有額外 Migration。

## 2026-12-02 國家往返切換地址回歸

WebData.js 與 Platform CompanyAddressEditor.vue 修正台灣→中國→台灣將 CN 串入街道、清空行政區的問題。結構模式間切換保留既有州省／城市／郵碼／街道，不把國碼串入編輯欄位；切回台灣且行政區合法時直接保留，無法對應時保留全文供人工調整。完整地址模式往返使用不含自動國碼的文字，回台灣再依既有行政區資料解析，不刪除使用者自己輸入的國碼文字。

更新 legacy-address 人工回歸：台灣→中國→台灣多次往返，3／5／6 碼郵碼與路名門牌不變、不出現 CN／TW 累加；海外途中修改路名後切回保留新文字；完整地址往返與無法對應行政區保留原文。兩端行為同步，需實際瀏覽器驗收，未執行或列自動通過數。僅 JS／Vue 語法、JSON 及 diff 靜態檢查，未執行 build、test、bundle 或 Migration。

請於 MVC 與 Platform 專案目錄分別手動 npm run create-bundles 更新腳本；可能安裝相依、修改 lock file、生成資產並持續監看，耗時依環境，本次未執行。不需新 Migration。

## 2026-12-02 MVC 台灣地址版面精簡

補充初次載入修正：WebData.cshtml 直接依公司國家輸出台灣 3／3／6 欄、隱藏獨立郵碼與海外文字欄位，並預先帶入縣市／鄉鎮選項；不必等待 JavaScript 才形成正確版面。JavaScript 仍負責後續切換國家。若畫面仍出現已刪除的常駐說明，表示載入的 View 與本次來源不一致，需重新編譯／重啟 MVC 並更新 MVC bundle，不能只以重新整理或 bundle 當成已更新 Razor。此補充僅靜態檢查，未編譯或執行瀏覽器。

WebData.cshtml 與 WebData.js 將台灣地址恢復成縣市／鄉鎮／地址的同列浮動標籤（小螢幕地址換列），保留國家選擇；台灣郵碼顯示於鄉鎮選項，不另占一列，原 3／5／6 碼仍保留與提交，改鄉鎮後更新為對應三碼。海外維持州省、城市、郵碼及詳細地址欄位，不指定國家維持完整地址。移除常駐操作說明及既有公司編輯時的統編說明，保留實際查詢／儲存錯誤與新公司查詢狀態。

更新 SystemManagement.Index.legacy-address 人工驗收：台灣寬窄版面、無冗長說明、既有完整郵碼無修改保存不遺失、切換鄉鎮更新郵碼、海外／完整地址切換及選填規則維持。沒有新增自動通過數；僅 JS 語法、JSON 與 diff 靜態檢查，未執行瀏覽器、build、test 或 bundle。本次版面調整不增加 Migration。

請在 src/EtheriT.Coker.Web.MVC 手動執行 npm run create-bundles 更新 WebData.min.js。既有流程先檢查授權再 yarn && gulp buildDev，可能下載相依、修改 lock file、產生多個資產並持續監看，耗時依環境，本次不執行。

## 2026-12-02 三端共用公司地址與海外支援

本節取代下方僅拆字串的過渡方案。MVC、Public、Platform 皆讀寫同一筆 Companies；新增可空的 AddressCountry（2）、AddressRegion（100）、AddressLocality（100）、PostalCode（20）、StreetAddress（150）欄位。既有 Address（150）保留為完整地址相容欄位，兩個寫入入口均使用 CompanyAddress.Normalize 組合回存，不分開維護兩份地址。國家空字串表示使用者明確選「完整地址」，null 表示未轉換舊資料；未辨識原文不丟棄、不猜國家、不批次回填。

### 原始碼範圍

- Core/Models/Company.cs：新增五個共用 nullable 欄位，未修改統編唯一索引或公司綁定規則。
- Application.Shared/Company/CompanyAddressInput.cs、CompanyAddress.cs、TaiwanAddress.json、Application.Shared.csproj：共同欄位、長度／國家／台灣行政區／郵碼驗證、舊地址解析、完整地址組合與載入相容；行政區及三碼郵碼來自專案既有 jquery-twzipcode 1.7.14 資料，作為內嵌來源，不連外、不重建 vendor 資產。國家選單採 .NET 地區清單，常見國家顯示中文。
- Application.Shared/Dto/Company/CompanyDto.cs：繼承共用地址欄位；既有 CustomDtoMapper 的雙向慣例映射涵蓋新增同名欄位。
- Application/Company/CompanyAppService.cs：查詢帶入與儲存使用共用規則；新建、既有公司編輯、依統編帶入既有公司時同步五個欄位，包含只有結構欄位改變的情形。原本站關聯及共用公司統編限制保留。
- Application/Website/WebsiteApplication.cs：MVC 載入準備相容地址；Public 公司查詢投影補齊五個新欄位。
- Web.MVC/Views/SystemManagement/WebData.cshtml、wwwroot/js/SystemManagement/WebData.js：國家選單、台灣選填行政區、海外自由輸入州省／城市／英數郵碼、完整地址模式；模式切換保留原地址供確認，地址必填維持 MVC 原行為。
- Web.Platform/Models/Customers/CustomerDtos.cs、Controllers/Api/CustomersController.cs：詳細資料回傳五個欄位，新增與修改採同一正規化規則，國家與台灣行政區選單由有原平台權限要求的唯讀 API 提供；平台原地址選填維持。
- Web.Platform/ClientApp/src/types/customer.ts、components/CompanyAddressEditor.vue、components/QuickCustomerDialog.vue、views/CompanyEditView.vue：一般編輯與網站頁快速新增共用地址編輯器；載入不修改表單、不標記未保存，行政區 API 失敗可手動輸入或用完整地址。既有 customer-api 的 request 展開會包含新欄位，無須另改傳輸流程。
- Web.Public/Controllers/PageController.cs：JSON-LD 優先輸出明確國家、行政區、城市、郵碼及街道；只有舊未轉換資料才用共用解析，空地址省略，不依語系指定台灣。
- Diagnostics/BackofficeSandboxCompanyAddressChecks.cs、BackofficeSandboxChecks.cs、backoffice-cases.json：新增 SystemManagement.Index.address-contracts，綁 sandbox/company-address，實作純記憶體的共用規則與 AutoMapper 雙向欄位斷言；更新既有 legacy-address、structured-address 人工規格，涵蓋三端共用、台灣／海外／未知、行政區選填、模式切換與多站共用。人工案例未綁 executor，不列自動清單或通過數。

### 尚未執行與手動驗證

僅靜態閱讀、JavaScript／Vue 語法解析、JSON 解析與唯一 ID／executor 綁定及 diff 檢查。未執行 C# 編譯、型別檢查、隔離案例、瀏覽器、HTTP、SQL、bundle 或 Migration；記憶體斷言尚未執行，不能宣稱已驗證 SQL／API／介面。

建議 Migration 名稱 AddCompanyStructuredAddress。於 Repository 根目錄由使用者執行：

```powershell
dotnet ef migrations add AddCompanyStructuredAddress --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
dotnet ef database update AddCompanyStructuredAddress --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
```

第一條會編譯／可能還原套件並產生 Migration、Designer 與 ModelSnapshot 變更，不修改資料庫；請檢閱確實新增五個 nullable 欄位且沒有非預期變更。第二條會修改選定資料庫 schema，並可能套用此前尚未執行的 Migration；既有地址不批次改寫。確認測試連線後執行，三端程式需搭配新增欄位的 schema 同步更新，不可先在舊 schema 啟動新版查詢。兩者可能寫入 bin／obj，耗時依環境且可能較長，本次未建立／套用。

手動編譯可分別執行：

```powershell
dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
dotnet build "src/EtheriT.Coker.Web.Public/EtheriT.Coker.Web.Public.csproj"
dotnet build "src/EtheriT.Coker.Web.Platform/EtheriT.Coker.Web.Platform.csproj"
```

會編譯、可能還原套件及寫入 bin／obj；專案若有既有前端流程也可能執行，耗時依環境。前端需在 src/EtheriT.Coker.Web.MVC 及 src/EtheriT.Coker.Web.Platform 各自執行 npm run create-bundles。MVC 先檢查 DevExtreme 授權，再 yarn && gulp buildDev，可能下載相依、改 lock file、生成多個資產並監看；Platform 先執行 ensure-dependencies（缺少／不合相依時會 npm install）與授權檢查，再 vite build --mode development --watch，可能下載相依、改 lock file、生成資產並監看。兩者可能較久／持續等待變更，本次未執行。

測試環境驗收：Platform 客戶編輯與網站頁快速新增、MVC 查詢帶入／修改／保存重開、Public 原始 JSON-LD；驗證同公司綁定網站同步且其他公司不變，未指定國家原文保留，台灣縣市鄉鎮可不選、海外郵碼可含英數與空白、切換模式不丟地址、超長／國家與行政區錯誤有提示、無權限／跨站不寫入。

## 2026-12-02 前台公司結構化地址

PageController 的 Organization 地址改由 BuildCompanyStructuredAddress 建構。支援台灣縣市開頭的連寫／空白分隔地址、前置 3／5／6 碼郵遞區號及台／臺寫法，分別輸出 addressCountry=TW、addressRegion、addressLocality、streetAddress，以及原文具備的 postalCode。沒有郵遞區號時不猜測；空地址省略物件，無法辨識或海外地址保留完整 streetAddress，不依語系硬填國家。僅改輸出，不寫資料庫，不需 Migration 或前端 bundle。

新增 SystemManagement.Index.structured-address 人工驗收規格，涵蓋截圖範例、舊新格式、郵遞區號、空值、海外／未知地址、後台保存後前台輸出與站台來源。未綁 executor，不列自動檢測或通過數。僅靜態閱讀、JSON 解析與 diff 檢查，未執行 build、test、HTTP／瀏覽器或外部驗證工具。

請於根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.Public/EtheriT.Coker.Web.Public.csproj" 確認編譯，可能還原相依並產生 bin／obj，耗時依環境且可能較長，本次不執行。部署測試版後核對原始 JSON-LD 及結構化資料檢查結果，不以清單登錄當成通過。

## 2026-12-02 網站資料舊地址相容

WebData.js 在頁面初始化與公司查詢帶入時共用本頁地址解析：以現有縣市及鄉鎮選單辨識連寫／空白分隔地址，接受前置 3／5／6 碼郵遞區號及台／臺差異，保留路名門牌內部空白；只有完整辨識縣市與鄉鎮才拆分。不能辨識時保留完整原文、清空選單並提示手動選擇與確認路名門牌，不依郵遞區號猜測行政區。不修改共用 Zipcode，不批次更新舊資料；使用者按儲存才沿現有 Form 地址組合流程回存。

新增 SystemManagement.Index.legacy-address 人工瀏覽器驗收規格，涵蓋截圖地址、郵遞區號、台／臺、空白保留、載入／查詢、手動調整後保存重開、未知地址與驗證及權限。未綁 executor，不列自動檢測或通過數。僅 JS 語法、JSON 解析與 diff 靜態檢查，未執行測試、瀏覽器、build、bundle 或資料庫操作，不需 Migration。

請於 src/EtheriT.Coker.Web.MVC 手動執行 npm run create-bundles 更新 WebData.min.js。既有流程先檢查 DevExtreme 授權再 yarn && gulp buildDev，可能下載相依、修改 lock file、產生多個資產並持續監看，耗時依環境且可能較長，本次不執行。

## 2026-12-02 網站公司統編更正

網站資料的既有公司編輯解除統編唯讀，單站公司允許更正或清空選填統編；後端保留本站公司關聯檢查，變更統編時拒絕多站共用公司與其他有效公司已使用的統編，不自動合併公司或改綁網站。初始載入完成地址選單後套用唯讀狀態，避免未按編輯即可操作縣市／鄉鎮。編輯按鈕補可讀名稱。本次沒有自動解析或改寫舊地址。

更新 SystemManagement.Index.company 人工規格，涵蓋編輯切換、空白／8／10 碼與無效輸入、保存重開、重複統編、共用公司保護、原聯絡資料編輯、跨站及權限、新公司識別查詢；需隔離測試站與資料，未綁 executor，不列自動檢測或通過數。僅靜態閱讀、JS 語法、JSON 解析及 diff 檢查；未執行 build、test、瀏覽器、API 或資料庫寫入，未建立 Migration。

請於根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，確認 C#／Razor 編譯，可能還原套件並寫入 bin／obj；於 src/EtheriT.Coker.Web.MVC 執行 npm run create-bundles 更新 WebData.min.js。已確認 script 先檢查 DevExtreme 授權再 yarn && gulp buildDev，可能下載相依、修改 lock file、產生多個資產並持續監看；兩者耗時依環境且可能較長，本次不執行。不需 schema 變更。

## 2026-12-02 前台訂單 API 歸屬驗證

本次僅修正 Public GetHeaderOne 與 CheckOrder 的個資存取。共用 GetHeaderOne 新增預設 false 的 checkFrontOwnership，只有前台入口明確啟用；後台既有隱私權限、出貨與內部金物流呼叫保持原行為。前台共用查詢先確認本站有效 Token，會員限定目前 UUID，訪客限定有效 Token 的 RefreshToken，並排除跨站與已刪除訂單。CheckOrder 在讀取狀態、金流及組合個資前完成歸屬檢查，保留原可重新付款規則，不新增一小時限制。兩個前台回應新增 no-store。未調整後台 GetOrderDisplay 的既有權限／遮蔽疑點。

新增 OrderManagement.Index.front-order-ownership 內部人工驗收規格，涵蓋本人會員／原訪客、他人會員／訪客、無效憑證、跨站、刪除、回應快取、重新付款條件及後台有隱私權限者完整出貨資料、無權限者原遮蔽。需隔離測試資料及完整測試設定，停用外部副作用；未綁 executor，不列自動檢測或通過數。僅靜態引用、JSON 解析與 diff 檢查，未執行 build、test、API、SQL、bundle 或 Migration，不宣稱執行驗證通過。

建議使用者於根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.Public/EtheriT.Coker.Web.Public.csproj" 與 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，確認共用介面及兩端相容；可能還原套件並寫入 bin／obj，耗時依環境且可能較長。本次不需要 bundle 或 Migration。

## 2026-12-02 前台常駐資源檢查與配置減量

目標為維持一站一集區及停用閒置回收，降低前台啟動與每次請求的成本。Public Program 改用 builder.Configuration，移除只為解析 IConfiguration 而額外建立的根 DI 容器。PageController 直接使用運費、付款及進入廣告服務新建的 List DTO，移除每次頁面產生的三次 JSON 序列化／反序列化與第二份物件；已核對服務成功與失敗分支均回傳對應 List，未新增跨請求快取。

CSP middleware 改成非同步純量讀取，避免同步等待 SQL 及追蹤整筆設定／金流憑證。一般頁面由兩次設定查詢減為一次；只有全站 inline 設定空白且路徑為 ShoppingCar／Member 時才查金流設定值，保留原站台條件、大小寫規則與 nonce／unsafe-inline 判斷。不增加設定快取，因此設定變更仍於後續請求讀取。

靜態檢查發現：Public 目標為 net10.0，未在已查閱專案設定指定 GC 模式；正式部署的 runtimeconfig／環境覆寫尚未取得，不能推定實際 GC 模式。唯一已註冊的 hosted service 是 RuntimeMetricsReporter（啟用時每 30 秒寫固定診斷快照），未註冊 Hangfire Server。PageArtifactStore 使用檔案產物及固定 32 個鎖，沒有頁面 HTML 常駐快取；JumpRedirectCache 只保留目前轉址規則且按請求到期刷新。這些不是已證實的數百 MB 記憶體來源。HTML response middleware 仍完整緩衝動態回應，PageController 首頁仍載入多項服務與資料，共用 DbContext 仍包含完整模型，為後續可量測的調查方向，不在本輪改動全域行為。未將套件參考／DI 註冊數量當成所有功能都常駐的證據。

新增 Page.Index.front-resource-baseline 與 StoreSettings.PaymentSettings.front-csp-and-model 兩項內部人工驗收規格：同負載／程序生命週期比較配置、GC、私人常駐與 Working Set；一般頁面 CSP 查詢數、inline 設定、nonce、空清單、付款選項與嵌入式規則及跨站隔離。因需實際部署、SQL 與瀏覽器量測，未綁定自動 executor、不列自動檢測清單或通過數。本次沒有後台操作、權限、站台適用範圍或功能開關變更。

僅做直接引用、回傳型別、JSON 唯一 ID 與 Git diff 靜態檢查；未執行 build、test、bundle、Migration、SQL、正式 IIS 或效能量測。不能宣稱已降低特定 MB，也不能以 Working Set 加總或減去 Private Memory 當成網站獨佔量。請使用者在根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.Public/EtheriT.Coker.Web.Public.csproj"；若需將清單嵌入後台，再編譯 MVC 專案。編譯可能還原套件及寫入 bin／obj，耗時依環境且可能較長。本次不涉及前端資產，不需 bundle 或 Migration。

## 2026-11-30 主網站無代碼網址相容

前台 PageController 在 GET／HEAD 已解析為主站、第一段不是其網站代碼時，使用 WebsiteApplication 的唯讀解析確認是否為主站顯示中、未刪除且未下架的選單代稱。符合時以本地 301 補上主站代碼，保留原始編碼路徑、尾段、查詢參數與 PathBase。已有代碼、子網站代碼（即使主站有同名選單）、首頁及系統入口不套用；未知或黏錯字串不猜測修正。目標頁仍執行原有權限與內容檢查，不修改 canonical／Sitemap 或後台設定。正常已有代碼的請求不增加此解析查詢。

新增 Page.Index.website-code-redirect，綁定 sandbox/website-code-redirect，實際呼叫解析服務，使用獨立 InMemory 網站、關係及選單驗證有效代稱、大小寫、編碼、尾段、子站碰撞、站台隔離、隱藏／下架／刪除、保留入口、錯拼與危險路徑及無資料變更。新增 website-code-redirect-http 人工規格，檢查 GET／HEAD 301 Location、查詢參數、PathBase、轉址循環、目標權限、POST 及系統路徑維持。不將記憶體解析斷言當成 SQL／HTTP／瀏覽器通過。

本次僅靜態閱讀、JSON／executor 綁定及 diff 檢查，未執行編譯、隔離案例、正式站轉址或資料庫寫入。不需 Migration 或 bundle。請使用者在 Visual Studio 編譯前台及後台後，再於測試部署驗收上述網址；編譯可能還原套件並寫入 bin／obj，耗時依環境。

## 2026-11-26 空欄數提案生成限制

生成能力版本同步升5，MVC需收到Gateway的相同版本，避免仍使用只禁止CSS但允許空操作的舊契約。此次未修改前端來源，不需因本次修正重建bundle。

修正欄數ExecutionGoal禁止CSS卻允許所有操作為空的Schema缺口。原模型僅摘要時Gateway回EmptyProposal，MVC反覆傳送中文錯誤而沒有操作修正指引。Parallel在既有完整欄位驗證之外新增anyOf，強制非空classChanges／needsSourceAnalysis=true／非空澄清三擇一；不得移除來源、目標、斷言或瀏覽器驗證。MVC保留EmptyProposal分類並送具體英文協定修正指令，要求實際來源操作、來源分析或真實不支援選項問題，非一般中文字串重試。未更改語言關鍵字判斷或新增DB。

更新原sandbox/ai-provider-contracts案例說明及Parallel獨立runner：summary-only欄數計畫拒絕、明確來源分析允許，保留有效class delta及錯數值拒絕。僅登錄與靜態檢查，未執行案例／編譯／模型／bundle／DB；不宣稱使用者情境已通過。請同步編譯重啟MVC與Parallel後測試原需求，來源不足應進入分析而非重複摘要。

## 2026-11-25 需求判定與輪播欄數操作綁定

針對「四個一排」只改字體而在1024斷點還原的回歸，觀察到實際輪播時先以獨立intent請求判斷kind／真實初始化owner／數量。只傳目前要求、歷史、元件結構，沒有中文關鍵字表或固定欄數class表；來源仍定義可執行選項。非欄數需求保留原流程。欄數目標為伺服器內部資料，不接受客戶端傳入，後續規劃與修正均攜帶。Parallel生成Schema禁止該目標改html／CSS／文字樣式／設定操作，只允許目標上的來源class差異、來源分析或必要問題；MVC再次拒絕字體代替欄數，驗證斷言數值必須符合原判定目標，實際Swiper斷點與卡片幾何驗證保留。intent另計模型呼叫並顯示實際請求／結果，輸出預算1024，失敗停止而非重複相同分類。能力契約升4，MVC與Parallel須同步更新；沒有DB或資產格式變更。

沿既有sandbox/ai-provider-contracts executor補中／日／越南語固定判定回覆搭配錯誤字體操作皆拒絕、有效class操作與assertions保留及呼叫數；Parallel獨立fixture補生成層拒font-only、允許class delta。固定模型替身僅驗證契約，不代表真模型語意判斷已通過。未執行build／test／bundle／模型／DB；需使用者編譯MVC與Parallel並於原頁測4→6、字體調整、圖片文字保留、窄螢幕響應式及來源不支援選項。

## 2026-11-25 輪播排版白名單與可執行結果驗證

編譯修正：TryReadRuntimeAssertions改以區域變數parsedAssertions做LINQ驗證，再由out參數回傳同一清單，避免Lambda捕捉out assertions造成CS1628。保留原覆蓋範圍／目標／數值斷言與既有案例ID、executor，無行為或DB變更；僅靜態引用及diff檢查，未編譯／執行案例。

使用者新提案為display:flex、justify-self:stretch、aspect-ratio:auto等CSS，仍無class變更，卻被誤報四欄成功。前次僅排除少數Flex屬性仍不足。MVC以RuntimeAppearanceProperties限定JS排版驅動節點只能直接調整外觀（字體／文字／色彩／邊框等），幾何布局須用實際初始化配置；普通子節點及非輪播區塊仍保留原CSS能力。辨識也包含初始化owner內catalog／template，不能依賴Grapes模型未必保留的執行期swiper-wrapper／swiper-slide class。Parallel動態Schema依同一外觀能力清單生成，生成能力標頭升3，兩端必須同步更新。

GrapesJS送出RuntimeContext（當前instance的slidesPerView、斷點、視窗寬度及配置），MVC只作參考，不當成權限或來源證據。觀察到輪播的提案須附runtimeAssertions（targetId、字串value、minWidth；0驗證目前視窗，正數指定實際配置斷點），每個目前初始化元件均須覆蓋，目標及數值／範圍由MVC驗證。模型依原需求及來源選擇預期值，沒有語言關鍵字或固定欄數表。minWidth>0時必須有該斷點配置，且當前視窗達該寬度時的active slidesPerView也必須符合，不能用舊六欄配置中較小斷點的四欄冒充桌機四欄。較窄視窗保留原響應式，但核對已配置目標及當前卡片幾何。

runtimeVerification.js在套用後讀真實Swiper instance：未初始化、缺／錯驗證目標、active欄數不符、斷點不符、參數與卡片寬度不符皆丟錯，由原交易回復beforeApply且不建立成功版本。數值型欄數按instance.size／spaceBetween驗證可見slides實際寬度（3px或10%容差）；auto不作固定卡片寬度假設。流程顯示runtime-verified的預期與實際值；只更改CSS文字不夠。UI語系校正只保留訊息，不能取代核定runtimeAssertions。舊無觀察資料的JSON客戶端沿用原契約，新畫布有實際元件卻沒收到驗證條件會拒絕，不假報成功。

沿sandbox/ai-provider-contracts補display/flex/justify-self/aspect-ratio在frame／owner／無執行期class的catalog均拒絕，普通Flex保留；非空觀察缺assertions拒絕，有效assertions經內容複核／語系校正仍保留。Parallel獨立runner補外觀白名單拒幾何CSS、觀察資料存在時Schema必填assertions。GrapesJS新增scripts/check-runtime-verification.mjs，純DOM形狀fixture測舊6目標4拒絕、params4但舊寬度拒絕、真4通過、寬視窗舊斷點冒充拒絕、窄視窗保留響應式、錯／缺目標拒絕；不列MVC自動通過數。以上均未執行，不代表真實瀏覽器或SQL驗證。

本輪只做JS語法、JSON及diff靜態檢查，沒有執行模型／build／test／bundle／DB操作。需使用者同步編譯重啟MVC及Parallel，並執行packages/EtheriT.Coker.GrapesJS的npm run build:mvc；可能還原相依及產生bin/obj或min資產，耗時依環境。可自行在套件目錄執行node scripts/check-runtime-verification.mjs（獨立記憶體fixture，不連模型／DB，不寫產物），Parallel另有dotnet run --project scripts/CanvasContractChecks/CanvasContractChecks.csproj（可能編譯／還原並產生bin/obj）。本輪不自行執行，不需Migration。

## 2026-11-25 Swiper外框Flex被誤報為完成

使用者提供完整第1輪提案：style模式，只對iej4_swiper加flex-wrap:wrap及justify-content:space-between，沒有classChanges。原前端只核對CSS有差異、Grid／圖片等安全條件，未阻止把外框Flex當成Swiper欄數配置，因此摘要「四個一排」可能和實際六欄不一致。ui-review只校正文字，其空styles不代表核定操作；資料類型是目錄、呈現由Swiper負責，不能只依摘要名稱判斷。

CanvasAiComponents新增實際結構的RuntimeLayoutTarget辨識（初始化owner、swiper／wrapper／slide及唯一owner外框）；MVC對這些驅動節點的flex-wrap／direction／basis／grow／shrink／justify-content提案拒絕，提示改用來源配置；普通區塊Flex與元件一般樣式保留。ComponentExecution.RuntimeLayoutTargets傳給Parallel，動態Schema分初始化驅動節點與普通子節點，驅動節點排除上述Flex屬性；普通子節點的Flex不一律封鎖。生成能力標頭升2，MVC缺新版即明示需同步更新，不在舊Schema上重試。

aiAssistantPlugin在套用前新增approved-operations，直接列核定class的remove/add及CSS規則；重新初始化後runtime-layout顯示元件classes、實際breakpoint／slidesPerView及寬度，不把語系摘要當執行依據。這些是實際觀察值，不保證任意自然語言需求都達成，必須實頁核對。

MVC沿sandbox/ai-provider-contracts補frame／owner／wrapper的同一份Flex假成功提案皆3輪拒絕、不套用，一般圖片區Flex仍正常（2呼叫）；Parallel獨立runner補實際Schema拒絕Flex組合。既有owner／色彩／普通Grid／classChanges案例保留。人工驗收補原本假成功提案被拒、class差異與runtime值可見、四／六欄與手機斷點、普通子層排版不被誤限。尚未編譯、執行fixture或瀏覽器／模型驗證；只做JS語法與diff／JSON檢查。

本輪需同步編譯重啟MVC、Parallel，並於packages/EtheriT.Coker.GrapesJS執行npm run build:mvc以更新流程顯示。命令可能還原套件、產生bin/obj與前端min資產，耗時依環境，由使用者執行；本輪未產生資產。不需Migration。

## 2026-11-25 自架模型依元件結構約束生成 Schema

編譯修正：CanvasAiService移除同範圍重複runtimeStyleTargets宣告（CS0128）與ComponentExecution匿名物件重複RuntimeStyleTargets屬性（CS0833），保留單一SelectMany計算及投影。既有Planner案例已斷言owner／runtime-card selectors，維持原ID與executor，不新增重複案例。僅靜態定義／引用及diff檢查，未編譯或執行案例。

本輪截圖三次仍生成Grid或把breakpoints放入CSS，尚未進入有效classChanges／來源補齊。這是持續選錯操作形狀，僅調整文字回饋不足。MVC從實際目前HTML建立ComponentExecution.RuntimeStyleTargets：初始化owner範圍的節點與包含唯一owner的外框，以及其catalog直接template selector；不使用需求語言或欄數字典。

Parallel CanvasProposalContract.ForContext依AllowedCssProperties、AllowedSelectors與RuntimeStyleTargets建立本次Schema。styles properties使用明確CSS屬性清單、additionalProperties=false，textStyles同樣禁止JS設定混入CSS；初始化目標分支排除grid-*，display不允許grid／inline-grid；普通目標仍可Grid、初始化元件仍可color等一般樣式，classChanges／內容／設定／來源分析契約保留。以anyOf區分實際selector分支，實際Ollama OutputSchema與本地驗證使用同一份動態Schema。MVC仍做全部HTML／CSS／來源／範圍／站台權限驗證，不將Schema當成執行授權；未附元件能力的舊context保持基礎契約。

Gateway以X-Canvas-Generation-Constraints=1宣告新能力。MVC self路徑在成功或422缺標頭時回503明示需同步編譯重啟Parallel，不進語意重試，避免只有MVC更新仍使用舊生成規格。既有v2契約版號不改；其他供應商路徑維持原有行為，未宣稱已加上相同生成Schema。

MVC沿sandbox/ai-provider-contracts補實際owner／runtime-card selector輸入斷言與v2但缺生成能力標頭拒絕；Parallel scripts/CanvasContractChecks補真實服務＋fake provider：實際請求OutputSchema含runtime／普通分支，runtime Grid／display:grid／breakpoints拒絕，color、普通圖庫Grid、classChanges接受。獨立Parallel執行器不計MVC自動通過數。兩邊均未編譯或執行斷言／模型／瀏覽器，本輪只靜態來源與diff／JSON檢查。

需使用者分別編譯重啟MVC與D:/Ai整合/Parallel的Gateway；可另外執行Parallel的dotnet run --project scripts/CanvasContractChecks/CanvasContractChecks.csproj做隔離驗證。命令可能還原相依並產生bin/obj，MVC既有資產流程亦可能執行，耗時依環境；本輪不自行執行。不需前端bundle或Migration。人工回歸驗證第一輪不再產生禁止的Grid／breakpoints、正常顏色／文字與一般圖庫不受誤限、實際四／六欄套用及來源／原內容保留；不能只因Schema或class字串改動就宣稱成功。

## 2026-11-25 非空錯誤引用與最後一輪直接補查

使用者修正後仍在第3輪class-only有效／sourceEvidence無效處中斷。原CompleteSourceEvidence遇非空sourceEvidence即跳過，沒有檢查key／行號是否當前有效，因此模型填錯引用會阻止伺服器自動補齊；缺片段時只等下一輪Prepare，最後一輪已無修正額度。截圖未完整呈現每個引用，不能宣稱它必然是唯一根因；新增具體來源可用性診斷以區分。

CompleteSourceEvidence僅對嚴格class-only有效結構補齊：保留有效當前引用、丟棄無效key／範圍，再由實際變更token及已部署來源片段補引用，不因非空陣列跳過。ValidatePlan與補齊共用IsCurrentSourceCitation。若仍缺引用、knowledge服務存在且是來源支持的class-only結構，規劃器當輪直接依實際class SourceQueries補查一次，再補齊及驗證，不增加模型呼叫；來源指紋或數量改變則要求重新規劃，不能使用變動前提案。仍失敗的流程理由列出各新增class對應來源數／匹配片段數，保留一般客戶最終安全訊息。沒有繞過部署、結構、引用、授權或站台隔離驗證。

沿sandbox/ai-provider-contracts：Planner的真實expanded片段案例加入非空invented引用，驗證複核只保留generated-source；已知class但Evidence空時仍3輪拒絕並列sources=1/matching excerpts=0。Knowledge新增真實檔案fixture＋規劃服務整合：fake provider在第一回合模擬class證據未帶入，當輪由實際檔案補查，最後3模型呼叫（規劃／內容複核／UI）完成且無失敗診斷；只用獨立記憶體／臨時目錄，不連模型或客戶DB。尚未執行，不宣稱HTTP／SQL／瀏覽器通過。人工shared-ai-regression補本次非空錯引用、最後輪缺片段直接補查、來源變動／無片段拒絕及診斷。僅靜態閱讀與diff／JSON檢查；需使用者編譯MVC，可能還原套件、產生bin/obj與既有資產，耗時依環境。不需Migration、Parallel或前端bundle。

## 2026-11-25 擴充來源片段與引用上限不一致

使用者本輪第三輪classChanges已通過結構驗證，但自動sourceEvidence補充後仍無有效引用。原SelectSourceEvidence的expanded候選起點i-5、終點i+100，行號跨度105；CompleteSourceEvidence、HasSupportedSourceEvidence及RememberAsync只接受跨度<=100，因此程式生成的來源片段可能一律被自己的補引用邏輯略過。這是確定的產生／消費契約矛盾，與截圖中已區分出的失敗階段相符；尚未宣稱修正後實際模型／畫布通過。

CanvasSourceRange集中MaxLineSpan=100；候選與最後輸出皆限制End-Start<=100（至多101行，沿用原引用安全上限）。補引用、驗證與記憶寫入共用相同常數，沒有放寬引用範圍、偽造key或繞過部署／class／內容檢查。不需改DB schema，已有來源會依當前檔案重新擷取，無須清除記憶或重做Migration。

AiCanvasKnowledgeChecks對實際初始／expanded擷取器輸出斷言有效起迄、跨度及實際行數；AiCanvasPlannerChecks的首輪classChanges情境改用900行fixture的真實expanded片段，而非手寫一行citation，驗證模型不附sourceEvidence時可由擷取器輸出自動補齊並進內容複核／UI校正，3呼叫無失敗診斷，ReviewProposal保留generated-source。沿既有sandbox/ai-provider-contracts，尚未執行。shared-ai-regression人工補本次實頁來源補引用、既有來源記憶重用、超範圍／錯key拒絕。靜態閱讀與diff／JSON檢查，不代表編譯、隔離fixture、SQL或瀏覽器通過。需由使用者編譯MVC，可能還原套件並產生bin/obj／既有資產，耗時依環境；不需Parallel、前端bundle或Migration。

## 2026-11-25 初始化來源首輪準備與拒絕原因分離

使用者實際流程：前兩輪各生成完整目錄HTML，耗時約100／90秒，同一個knowledge訊息同時涵蓋非class結構改動、未部署class及無效來源引用；第三輪回Grid再次被拒。此紀錄能確認重複長輸出與拒絕條件混淆，不能據此猜定是哪個原始屬性被改動。增加最後複核額度不會解決這個循環。

GenerateCore先由目前DOM直接子層.swiper辨識初始化owner，不靠指令語言；有owner時第一輪即擴充實際資源配置來源，ComponentExecution攜帶真實owner ID／現有classes及class-only契約。SelectedInstructions最前明定純class修改只用classChanges，去掉可重寫完整HTML的替代建議與開頭Grid範例偏向；真正文字／結構編輯仍可用完整HTML，不固定欄數或按中文關鍵字分派。模型仍負責語意與實際來源選擇，不保證所有需求首輪成功；有效內容保留既有複核與來源安全驗證。

CanvasKnowledgeService同一次請求擴充後，後續PrepareAsync(false)仍保留擴充狀態，防來源版本重查丟失先前支持提案的其他initializer片段。這是原始碼確認的另一路徑缺口，不宣稱本張截圖已到達該重查階段。TrySourceBackedClassEdit保留原嚴格判斷，新增具體原因（節點／子節點含格式空白、文字／註解、非class屬性、未知部署class），與sourceEvidence引用未對應分開；class-structure最終不再誤報一般styles。沒有自動放寬或忽略內容差異。

沿sandbox/ai-provider-contracts新增實際斷言：首輪含實際初始化owner，來源支持classChanges不經失敗修正即可完成內容複核與UI校正（3呼叫，無PlanDiagnostics）；錯data-dirid、未部署class、文字變更各有具體原因。知識fixture用1400行獨立資源驗證擴充後一般重查仍保留另一配置來源。同步shared-ai-regression人工規格，尚未執行斷言、MVC編譯或瀏覽器／模型驗證。僅靜態檢查，清單不代表通過；本輪不需Migration、Parallel或前端bundle。由使用者重編譯MVC，可能還原套件並產生bin/obj／既有資產流程，耗時依環境。

## 2026-11-25 第三輪有效提案缺少複核額度

使用者截圖中第3輪classChanges已「提案通過驗證」，卻立刻回前輪styles錯誤。原PlanAndValidate把內容複核與修正共用三輪：第3輪第一次有效時contentReviewed仍false，尚不能FinishKnowledgePlan，卻先break，最後沿用第2輪lastFailure。此為流程控制缺口，不是畫布拒絕已複核提案，也不能由模型summary當成已套用。

保留三次規劃／修正上限；只有第3輪已通過驗證的內容提案或待複核澄清，可再使用一次專用複核。該輪失敗立即停止，不再重試或降低內容／來源／權限驗證。通過後沿既有來源重驗與獨立UI語系校正；最壞情況為4次規劃／複核＋1次UI校正，不是每個失敗都增加呼叫。第3輪仍無有效提案維持3次停止。流程明示「通過靜態驗證，仍需內容複核」及專用複核階段，複核未完時不得沿用已修正的舊錯誤。

沿sandbox/ai-provider-contracts的AiCanvasPlannerChecks補真實fixture回歸：前兩輪Swiper Grid遭拒，第3輪來源支持classChanges安全具體化且補足引用，第4輪複核通過後UI校正，總5次且保留原資料／樣板；第4輪再回非法Grid則總4次停止、不套用、不進新修正循環。既有連續3次非法提案上限案例保留。人工shared-ai-regression補上述階段與實際前端套用／還原驗證。未編譯／執行fixture／真實模型或瀏覽器驗證，本輪只靜態閱讀、JSON與diff檢查；清單不代表通過。不需Migration、Parallel編譯或前端bundle；由使用者重編譯MVC，可能還原套件、產生bin/obj或觸發既有資產流程，耗時依環境。

## 2026-11-25 流程詳細內容額度修正

使用者截圖顯示兩輪完整system/context耗盡120K先到先用額度，後續回應、驗證理由與修正要求被裁為空字串；截斷的JSON亦無法解碼顯示，留下大量Unicode跳脫。CanvasAiTrace改為獨立顯示投影：第一輪按欄位顯示可讀節錄，後續只列出變更欄位及沿用欄位，優先原需求、驗證回饋與來源。字元裁切前先解碼JSON，明示節錄及原長度；實際模型system/context與重試次數完全不變，不宣稱修好輪播提案。

processViewer每輪請求摘要上限20K、回應／理由32K；單詢問仍120K／60事件、本頁詳細內容仍500K。額度不足先淘汰請求摘要，其次較舊回應，最後才是驗證／修正理由，不再讓前輪請求消耗後輪可用空間。舊紀錄已失去的內容無法補回，展開時改顯示明確未保留說明，不建立空白pre。保持純文字呈現、無額外模型呼叫／DB／HTTP紀錄。極端大回應仍可能節錄，不能宣稱保留完整封包。

沿sandbox/ai-provider-contracts的AiCanvasPlannerChecks新增投影斷言：長system／HTML仍小於20K、解碼需求可讀、重試只帶變更回饋及沿用標記、不重複長HTML／system，原始模型context未被修改。shared-ai-regression人工補三輪大型請求後模型回應與驗證理由可讀、跨多次詢問額度優先、舊截斷紀錄明確提示與非空白、關閉重開及重新整理一致。只做JS語法、JSON及diff靜態檢查；尚未編譯、執行隔離斷言或瀏覽器驗證。需MVC編譯與GrapesJS build:mvc；由使用者執行，會產生bin/obj及min資產並可能還原相依、耗時依環境。不需Migration或Parallel修改。

## 2026-11-25 使用者詢問下的即時處理流程

使用者要求入口放在送出的詢問下，不能等回覆或失敗後才出現。aiAssistantPlugin為每則新詢問建立獨立process，送出即顯示「查看處理流程」，busy期間仍可開啟；原生dialog顯示即時階段、總耗時、目前等待時間、每輪回應耗時、可展開選取複製的送出／回傳內容及驗證／複核要求。更新追加節點，不重建已展開內容；Esc／關閉後可重開，關閉不取消。最終套用、回滾失敗、必要設定、取消與重新整理中斷分開標示，服務端成功不當成前端已套用。舊對話不捏造流程，流程不加入模型History。

沿原Chat POST以Accept: application/x-ndjson選擇串流，所有站台、頁面編輯、AI權限、防偽及語系驗證仍在開始串流之前。CanvasAiRequest的TraceObserver雙formatter JsonIgnore，僅存在單次請求；沒有跨使用者／站台查詢端點、共用背景工作或新資料庫。設定／資源／結構、模型呼叫前後、驗證及下一輪要求依真實await事件flush，模型等待期間只顯示等待時鐘，不偽造模型思考或逐token回傳。最終結果另帶語意status，前端不能把串流HTTP 200當成功；少了result、異常順序或連線中斷不套用。相容未選串流的既有JSON呼叫及舊主機回應。

Trace只投影MVC送往AI服務的system／context與已轉換的提案或本地安全錯誤，不帶供應商HTTP驗證標頭、設定密鑰或上游原始錯誤。不是Gateway後續組裝的完整Ollama封包，也不是模型內部思考。單事件64K字元、單詢問詳細資料120K／60事件、本頁所有詳細資料500K；超過額度保留階段摘要及截斷提醒。HTML以textContent呈現；本機對話／版本原機制保存流程，清除一併移除，重新整理的running標為interrupted。沒有向伺服器保存原文日誌或新增模型呼叫。

AiCanvasPlannerChecks沿sandbox/ai-provider-contracts增加實際隔離斷言：provider呼叫前已收到model-request、settings/resources/validation及兩次模型事件順序、耗時單調、呼叫數與核定操作不變、雙formatter不可輸入TraceObserver、超大detail裁切提示。仍為獨立記憶體HTTP fixture，尚未執行，不代表真實HTTP串流或瀏覽器通過。shared-ai-regression人工規格補等待時開啟／關閉／重開、兩則問題對應隔離、失敗與修正回合、前端套用失敗、取消／斷線／換頁／重載／舊對話、截斷／惡意HTML與權限／跨站／防偽拒絕，不列自動通過數。

本輪僅靜態閱讀、JS語法與diff檢查，未執行build/test/bundle/模型/資料庫操作。需MVC重新編譯，並在packages/EtheriT.Coker.GrapesJS執行npm run build:mvc（已確認為vite build及copy-to-mvc），產生並複製既有min.js/min.css；本輪不編輯生成檔、不新增直接原檔引用。不需Migration或Parallel編譯。上述命令會產生bin/obj或前端產物、MVC編譯亦可能還原套件／觸發既有資產流程，耗時依環境；由使用者執行。

## 2026-11-25 回覆校正最小上下文

使用者回報32K更新後GPU負載增加但目錄四欄仍失敗。本輪未送推論；唯讀api/ps確認qwen2.5-coder:7b使用32768上下文，size_vram=6255678586 bytes。僅憑此與工作管理員截圖不能判定OOM或本次樣式失敗原因。內建瀏覽器舊分頁已關閉，新分頁停在登入；尚未取得本次plan diagnostics。

CanvasAiPlanning的最終UI校正改以白名單建立僅含語系、原需求、核定摘要／澄清及設定交接metadata的新上下文；不帶完整HTML、CSS、結構、來源、RejectedProposal或SelectedInstructions。核定HTML與操作留在服務內，只採用校正訊息，保留語系與內容審查流程。這降低成功路徑最後一輪的輸入負擔，不宣稱修好失敗規劃路徑或降低32K模型顯存配置。

沿sandbox/ai-provider-contracts的AiCanvasPlannerChecks更新斷言：台灣回覆／日文HTML分離，UI回傳操作不得覆蓋核定HTML；12K註解的大型class-only目錄在UI上下文不含原HTML或來源、上下文小於6000字元，完整HTML仍保留於最終結果。同步維護既有人工shared-ai-regression，沒有新增通過數。只做靜態檢查與diff，尚未編譯、執行斷言或瀏覽器修正後驗證；沒有bundle、Migration或Parallel來源修改。

## 2026-11-24 畫布模型上下文容量

重新登入實頁重現：熱門商品轉連結連續三次由Gateway拒絕EmptyProposal；目錄改四欄先生成不存在的layout-container，再重複Grid，未採用已提供的iej4_swiper。未儲存或發布。推論後唯讀查詢本機Ollama api/ps，實際qwen2.5-coder:7b的context_length為4096；Parallel原請求沒有options.num_ctx。這確認容量配置缺口，不代表已證明所有失敗只有此原因。

Parallel新增伺服器端Ollama:CanvasContextLength（預設32768）及CanvasMaxOutputTokens（預設8192），plan與ui-review皆明確傳至Ollama options.num_ctx／num_predict；普通聊天不帶options。設定有範圍與輸出保留檢查，HTTP請求不能覆寫執行額度。僅記錄額度、prompt_eval_count、eval_count及輸出是否達上限，不記錄需求、原始來源或生成內容。沒有新增固定欄數或關鍵字動作判斷。

Parallel獨立CanvasContractChecks增加真實服務額度傳遞、HTTP序列化不可指定額度，以及記憶體HTTP handler驗證實際Ollama JSON、一般聊天省略options與安全token metadata斷言。未執行、不綁MVC自動清單，不能列入MVC通過數。沿既有shared-ai-regression人工規格補編譯重啟後核對api/ps上下文、兩項實頁操作與還原。容量增加可能提高記憶體需求與延遲；若部署模型原生上限較低，應依模型能力調整設定。尚未編譯／執行隔離檢查／完成修正後瀏覽器驗證，無Migration或前端bundle需求。

## 2026-11-24 同步 Parallel Gateway 畫布契約 v2

編譯修正：移除BackofficeSandboxAiGenericChecks重複的GatewayResponse區域函式（CS0128），保留單一定義與既有v2回歸引用。既有provider-contracts案例仍適用，不新增重複案例。僅檢查定義／引用及diff，未執行編譯或案例。

使用者提供 D:/Ai整合/Parallel 並完成登入。CanvasEditingService 的生成Schema設additionalProperties=false，卻未宣告MVC使用的settingsActions、classChanges、來源分析及回覆語言欄位；EmptyProposal只看HTML／styles／textStyles。Gateway另強制UI使用網站語系，且最後訊息校正亦附重新執行原需求的指令。這是原始碼確認的契約衝突，尚未宣稱解決所有實頁失敗。

Parallel：AiChatRequest增加選用phase（預設plan／ui-review）及replyLocale；AiController驗證階段並回X-Canvas-Contract-Version=2。CanvasProposalContract以同一份有型別、列舉、額度及額外欄位限制的Schema約束生成與本地驗證。class變更、設定交接與來源分析不再一律視為空提案；普通空提案仍拒絕。ui-review只校正訊息，不再次附原編輯指令，回傳前移除操作／分析；規劃澄清亦移除classChanges。每請求維持最多一次模型呼叫，MVC仍檢查授權、站台／範圍、來源及HTML／CSS安全。

MVC：CanvasAiInput／CanvasAiClient分開傳網站語系、replyLocale與phase；最後校正使用ui-review並保留網站語系；移除自架不能用classChanges的舊指令。成功／422回應缺v2版本時明示Gateway未更新，503不進語意重試；InvalidCanvasContract只回白名單訊息，不暴露上游本文。

沿sandbox/ai-provider-contracts的AiCanvasGenericChecks補預設plan、日文HTML／繁中回覆與ui-review封套、舊Gateway拒絕及原有錯誤／呼叫數保留斷言。Parallel新增scripts/CanvasContractChecks執行器，以真實CanvasEditingService及fake provider檢查class／來源引用、設定交接、無操作UI校正、plan空提案及非法型別／任意command拒絕；不發HTTP、不連模型或客戶DB。獨立執行器未綁MVC自動清單，保留人工執行規格，不計自動通過數。兩端尚未編譯或執行斷言，不代表SQL／HTTP／模型／瀏覽器通過。

需分別編譯、重啟MVC及Parallel。MVC根目錄：dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"；Parallel根目錄：dotnet build "src/Parallel.Gateway/Parallel.Gateway.csproj"。可另在Parallel執行dotnet run --project "scripts/CanvasContractChecks/CanvasContractChecks.csproj"。命令可能還原套件及產生bin／obj，MVC既有BuildBundlerMinifier亦可能產生資產，耗時依環境；本輪未執行。無新Migration或前端來源更新需求。契約另記於Parallel的CANVAS_CONTRACT.md。

## 2026-11-24 持續失敗：Gateway 契約與模型上下文

使用者回報連結遭Gateway的EmptyProposal拒絕，輪播仍回本地styles失敗。這兩張截圖尚不能證明同一根因。內建瀏覽器登入已逾時，維持登入亦被伺服器拒絕，已請使用者重新登入以取得本輪實際診斷。docs/AI_INTEGRATION.md記載Parallel是Repository外且只有canvas-edit契約；已請提供該專案路徑，不猜測或繞過其Schema／安全驗證。

目前可確認的MVC缺口：ResourceKnowledge在32K預算下會由尾端刪除來源；只有class匹配數排序時，含大量裝飾class的CSS可能排在初始化JS之前。CanvasKnowledgeService改為優先目前owner對應JS，明確sourceQueries優先於一般相關性；沒有輪播owner時不提高JS順位。CanvasAiPlanning內容複核的回饋改為明確保留來源支持的JS class操作，避免「視覺需求優先style」再次引導成Grid。這不代表Gateway或實頁問題已解決。

沿sandbox/ai-provider-contracts的AiCanvasKnowledgeChecks增加CSS先載入且匹配更多裝飾class時，實際owner JS仍排第一的斷言；同步更新既有檢測清單。尚未編譯、執行斷言或完成本輪瀏覽器重現。沒有修改Gateway、DB、前端來源或generated assets；使用者既有生成資產保留。

## 2026-11-24 輪播規劃重試矛盾與來源檢索排序

內建瀏覽器重新登入後，在49／11019選目錄送「修改為四個一排」。實際診斷：第一次#catalog > .template被辨識為JS驅動並指向#iej4_swiper；第二／三次改為#layout-container，卻收到普通catalog_frame的Grid修正指引，最後回styles失敗。選取範圍確實包含初始化owner及.swiper；未儲存或發布。此為修正前重現，不代表修正後通過。

CanvasAiService統一frame／list／card的初始化owner判斷：外框含唯一輪播owner時，也使用相同來源class切換指引；普通目錄維持原CSS規則。CanvasAiPlanning明訂JS驅動結構優先於普通目錄Grid規格。CanvasKnowledgeService先排序整份來源再截取：優先目前owner的class宣告與明確查詢，擴大分析時另納入實際來源中的其他jQuery初始化宣告，避免檔案前段的通用swiper字詞吃完額度；來源檔排序亦優先owner相關來源。保留範圍／大小／片段數預算與來源指紋失效機制，不建立欄數表。

新增classChanges（targetId／remove／add）計畫格式，由AI依來源選class，後端只在原HTML的唯一實際目標移除既有token、加入已部署來源token，再以完整樹比較及既有來源引用／內容複核驗證；拒絕越界、重複目標、未知class、無變更及混合內容／樣式操作。轉換後回應仍是既有完整HTML／styles契約，前端不用新增命令；內容複核亦可回傳token變更，避免重複生成長目錄HTML。

沿sandbox/ai-provider-contracts補實際斷言：外框及runtime卡片Grid失敗皆指出同一owner，再接受來源支持的classChanges且保留metadata／樣板；未知class不修改原請求；1400行來源中後段目前initializer優先於前段通用字詞，擴大後可見另一個initializer。案例與人工驗收規格同步更新，尚未執行。需使用者編譯／重啟MVC後重測四欄、六欄及圖片／連結／資料來源保留；本輪僅後端來源與檢測文件，不新增前端bundle或Migration需求。

## 2026-11-24 實頁回歸：連結原文與輪播卡片選取器

編譯修正：移除CanvasAiPlanning失敗訊息switch重複的link-text分支（CS8510），保留既有訊息及規劃行為。檢查既有連結文字保留／錯誤回覆回歸案例仍適用，不新增重複案例；僅靜態檢查，未執行編譯或案例。

以內建瀏覽器在49／11019重現：熱門商品文字轉連結後變成「連結目的地」，原標題未保留；還原後選目錄送四個一排，前端回排列樣式未在畫布生效。未儲存或發布。此次是重現失敗，尚非修正後瀏覽器通過。

CanvasAiComponents／CanvasAiService：建立新連結時保留原片段文字及SelectedId，拒絕空白／相異data-text與目的地占位文字，失敗回原規劃預算修正；不按使用者語言關鍵字分派。輪播Grid拒絕範圍包含#catalog > .template複合選取器及單獨swiper-wrapper邊界，不讓模型藉卡片選取器繞過JS驅動結構。欄數仍依實際來源分析選擇class，不增加固定欄數表。

aiAssistantPlugin：點到輪播內層先納入具有直接.swiper子層的初始化owner；class原地更新後等畫布渲染再呼叫既有SwiperInit，重新取得現有DOM並確認實例有效；CSS更新後等待渲染才查computed style。Grid生效檢查使用當前邊界內實際匹配的元素，支援已驗證的目錄複合選取器，不能只把整段selector當成模型ID。內容替換後比對全部插入元件的文字與核定HTML，parser／元件造成缺字即還原，不顯示成功。異步套用期間換頁不載入舊頁快照。

沿sandbox/ai-provider-contracts新增斷言：新連結保留巢狀原文／ID，替換占位文字／改ID／空data-text拒絕並在預算內修正；輪播runtime卡片Grid計畫拒絕並改成有來源引用的class-only計畫。人工驗收補：標題轉連結保留文字與字型、設定視窗交接／取消；點輪播外框／卡片／清單送四欄再六欄，實際桌機與手機斷點及保存後重開；一般非Swiper目錄卡片Grid複合選取器正常，不再因查錯模型ID誤判；取消／換頁不覆蓋另一頁。只登錄規格及執行器，尚未執行，不計通過數。

需使用者編譯／重啟MVC及在packages/EtheriT.Coker.GrapesJS執行npm run build:mvc，後者依package.json執行vite build與copy-to-mvc，寫入dist和MVC模組資產，耗時依環境，未自行執行。本輪不改Public Swiper.js、MVC舊Grapes來源或DB schema，無新增Migration及create-bundles需求。

## 2026-11-24 正式 AI 記憶改存既有資料庫（目前有效規格）

本節取代下方 App_Data/AiKnowledge 檔案持久化規格。正式記憶使用既有 CokerDbContext，分為目前記憶 AiMemoryEntries 與歷史 AiMemoryRevisions，不自動匯入或刪除舊檔案。系統來源分析共用；網站分析限定授權網站及功能；個人語系限定網站與本人。記憶不能擴大目前登入者權限。

DbAiMemoryStore 每次使用獨立 DbContext，避免保存呼叫者未完成的業務變更。ScopeKey＋MemoryKey 唯一索引；GUID 樂觀併發憑證要求更新者持有先前版本，重複新增、舊版本及不存在資料的更新拒絕。相同內容不新增版本，更新目前值及歷史用一次 SaveChanges 交易；來源事實合併衝突最多重新讀取三次。DB 暫不可用時不回退檔案、不宣稱記憶保存成功，來源仍可當次分析；記憶 payload 限 JSON object／3MB。網站及使用者 FK 採 Restrict，正式刪除前需另定記憶保留／清除政策。

既有 sandbox/ai-provider-contracts 串接 AiMemoryStoreChecks：獨立 InMemory 驗證新服務實例重讀、版本／記錄者、無變更不增歷史、過期／重複／不存在更新拒絕、系統／站台／使用者／功能／分類隔離、錯誤歸屬拒絕、併發屬性及唯一索引模型；AiCanvasKnowledgeChecks 的共用資訊洩漏檢查改查隔離 DB。尚未執行，不代表 SQL 唯一約束、FK、交易回滾、同時插入競爭或瀏覽器驗證通過。人工需於隔離 SQL DB 套用 migration 後驗證上述關聯限制、兩個請求同時更新、DB 停機、重啟後分析重用及來源異動失效；不得使用客戶資料進行寫入檢測。

已準備 AddAiMemoryStorage migration、Designer 與 Snapshot，未執行 EF 指令或更新資料庫。使用者可在 Visual Studio 套件管理主控台（預設專案 EtheriT.Coker.EntityFrameworkCore、啟始專案 EtheriT.Coker.Web.MVC）手動執行 `Update-Database -Migration AddAiMemoryStorage -Context CokerDbContext`；請先確認連線為預期測試資料庫及先前待套用 migration。指令可能編譯／還原套件，建立兩張表、索引及 FK，並套用此前尚未執行的 migrations，會修改 DB schema；耗時依環境。本次沒有新增前端資產變更，不需額外 bundle；先前來源分析前端若尚未更新仍依下節執行。

## 2026-11-24 畫布來源分析、分層記憶與按需更新

本節取代下方歷史記錄中的固定Swiper class／1至6欄中介屬性規格。畫布每次送出目前實際載入的同源JS／CSS路徑；後端僅在既有授權檢查之後，以VirtualDirectory:Shared及MVC公開靜態資源對應本機檔案，追蹤bundles.json的輸入。不存在、過大、超出預算、外部URL、穿越路徑與無法驗證網站歸屬的upload／Layout路徑不讀取、不網路下載，缺資料不能當成不支援。網站目前可編輯CSS另外依授權站台及功能範圍分析。

新增CanvasKnowledgeService：用來源及部署檔內容SHA-256辨識版本，每次使用自動比對；修改、刪除、卸載或bundle輸入異動後，過期分析不供該次規劃使用。來源比部署檔新時提示模型以實際部署證據為準，新增class亦需存在於部署內容。首次提供相關程式片段交AI分析；後續保留來源引用與同段可驗證的class／參數／字面值事實，快取狀態明確為來源分析，不能宣稱執行驗證通過。失敗／找不到能力時，在原三次規劃預算內重新比對並擴大來源片段，模型可提出八個以內class／函式查詢，不可指定任意檔案或URL。回覆前再查版本，變更造成原計畫無效時不套用。

記憶儲存在非靜態目錄App_Data/AiKnowledge，不新增DB schema。共用來源只保存公開部署程式與來源引用，不保存客戶需求、畫布HTML、商品資料或個人習慣；網站CSS分析以站台／已授權功能／精確CSS指紋隔離，資料變動時不取其他快照的分析；個人目前僅保存已驗證回覆語系，依後端登入者與站台隔離。身分及權限範圍由Controller取得且JsonIgnore，不能從JSON指定；取得知識不增加權限，撤權／跨站仍於任何讀取前拒絕。未開放全域記憶搜尋或任意操作API。共用／網站來源快取各範圍保留最多256筆、原子寫檔；儲存失敗記錄安全診斷，不宣稱記憶已保存。

新增CanvasAiComponents：依來源證據接受原HTML僅class變動，節點、文字、註解與其他屬性逐一相同，未知class或混入內容修改不得走此例外。Swiper不再由後端固定欄數表轉class；AI讀實際初始化程式提出class計畫，原地套用既有元件並使用既有SwiperInit重新初始化。前端先核對完整結構再保留原有data屬性，不再在class比對之前一律拒絕目錄metadata。不存在初始化功能或未成功產生執行實例則回滾。來源不足先擴充分析；判定不支援選項需已擴大檢索、有效來源引用與實際選項，再用一般用語列出選項。既有設定modal、取消、圖片保留、版本還原及等待期間變更防護維持。

大型目錄的class-only內容審查改帶已驗證class差異，原HTML仍保留一次；訊息校正也只帶一份完整ApprovedPlan，避免原HTML／計畫／來源三重複製超過32K上下文。模型省略引用時，僅可從已取得且含該class的實際來源片段補足引用，不能猜造來源。身分、權限與來源選項欄位同時套用System.Text.Json及目前MVC的Newtonsoft JsonIgnore，新增兩種formatter的偽造欄位拒絕斷言。

沿既有sandbox/ai-provider-contracts執行AiCanvasKnowledgeChecks與更新後PlannerChecks：臨時目錄bundle追蹤、初次分析及引用事實重用、修改後失效、尚未部署的新class拒絕、部署更新後自動辨識、刪除不回舊知識、外部／跨站路徑拒絕；class切換保留整樹、未知class／文案及metadata混改拒絕；網站分析同站共用但跨站不讀、個人語系不同使用者不可讀、模型未引用的需求資訊不得進共用記憶；JS驅動目錄Grid計畫改為來源引用class計畫，舊中介屬性拒絕。所有檔案只在既有sandbox臨時根目錄，固定HTTP fixture無連外／客戶資料庫；尚未執行，不代表SQL／真實模型／瀏覽器通過。

shared-ai-regression人工驗收新增：四／六欄依實際Swiper.js與手機斷點、請求未支援數字時依來源列選項而非亂改Grid、更新／刪除隔離範例來源後不重編後端也會重新分析、重新整理及伺服器重啟後分析記憶重用、來源未bundle時不宣稱新功能可用、記憶寫入失敗、撤權／跨站／不同使用者隔離，及設定／還原既有流程。只新增人工規格，不新增自動通過數。

本次僅原始碼、檢測規格與靜態檢查，未執行build／test／restore／bundle／Migration或瀏覽器驗收。使用者需手動於Visual Studio編譯／重啟MVC（可能還原相依並寫入bin／obj），以及在packages/EtheriT.Coker.GrapesJS執行npm run build:mvc（已確認vite build後copy-to-mvc，更新dist及MVC模組產物）；耗時依環境。本輪未改MVC舊Grapes腳本及Public Swiper.js，不需為本輪額外執行create-bundles。暫未接商品資料操作、LINE登入、外部檔案下載、向量DB或通用個人習慣推斷。

## 2026-11-24 實頁重現：連結HTML拒絕與目錄內嵌Swiper

本次內建瀏覽器以實際頁面49／11019重現兩個失敗，未儲存或發布。選取Span送「調整為連結」：開發診斷第一回EmptyProposal，第三回本地HTML安全拒絕，當次尚無具體標籤／屬性原因，不可推定一定是metadata造成。選取目錄送「調整為四欄位」：依序是外框#selected禁止Grid、不存在#catalog、外框#layout-container禁止Grid。DOM實際為catalog_frame > six_swiper > swiper > catalog.swiper-wrapper，卡片由Swiper配置inline寬度；前一輪一般Grid修正未涵蓋此結構。

修正規劃資料辨識一至六欄既有Swiper版型、提供唯一catalog精確別名，樣式契約新增--coker-swiper-columns（僅1至6、既有對應Swiper根元件）。Swiper內Grid計畫回傳實際根ID與可用能力，前端沿既有版型class切換、destroy既有Swiper、清除isInit並重跑原SwiperInit；不重建目錄HTML／資料來源／樣板，重新初始化失敗回滾。此能力是元件契約，不以客戶中文句子或數字正則分派語意。

連結HTML安全驗證的具體原因回饋規劃，不再一律泛稱不安全；允許a上的系統data-link-type=link及經既有HTTPS／站內／錨點規則驗證的data-link-value，空值視為待設定。前端移除空href避免未設定連結回到當頁，仍拒絕javascript、任意data屬性與危險HTML；不放寬全域data-*。

沿既有sandbox/ai-provider-contracts新增目錄外框→catalog內Grid拒絕→Swiper能力修正的真實巢狀fixture，普通圖庫不得用Swiper能力、原生待設定連結metadata可通過、metadata中的javascript拒絕。固定HTTP fixture僅驗證本地資料與契約，尚未執行。人工需重測原兩句、實際4／6欄卡片寬度、手機斷點、目錄換頁／重載、連結modal與還原；尚未編譯或瀏覽器驗證本輪修正，不宣稱已通過。

本輪修改CanvasAiService／CanvasAiPlanning、aiAssistantPlugin及隔離斷言／清單，沒有改生成資產。需使用者手動編譯／重啟MVC（可能還原套件、產生bin／obj）及packages/EtheriT.Coker.GrapesJS的npm run build:mvc（生成dist並複製MVC模組），耗時依環境。本輪沒有再改MVC舊Grapes腳本，不需為本輪額外重跑create-bundles；上輪若尚未產生grapesjs-Coker6.min.js，仍需完成上輪指定流程。

## 2026-11-24 AI 交接至既有連結／目錄設定視窗

前端依已註冊的固定設定命令宣告AvailableSettings（link／directory），與目前HTML、結構及需求送交AI判讀，沒有網址／目錄關鍵字分派。模型可在原有計畫附settingsActions（最多一筆kind＋targetId）；後端只接受已宣告能力且目標為當前片段內唯一相容的a或目錄外框，越界、錯誤類型、任意command／未註冊能力皆拒絕。缺值的必要澄清可直接交接設定視窗；可先完成的連結結構修改則先驗證內容，再交接新的a。missingInput=link-destination／directory-source亦可對相容選取元件轉成設定交接。UI語系校正只能改訊息，不可改已驗證設定目標。

linkComponentPlugin註冊固定命令並沿用openLinkComponentEditor，僅在真正關閉而非檔案庫暫停時通知交接完成；目錄命令沿用原data-dirid trait及PopupDirectory，維持原有站台API、選擇驗證與確認／取消。AI不替使用者填猜測網址或選目錄。前端開啟前再次定位目前元件，保存設定前畫布，暫時隱藏聊天；關閉設定後同頁才返回聊天，若資料改變則保留設定後與設定前兩個版本。不自動送下一次AI請求、不自動保存伺服器。聊天保留設定入口可重新開啟；歷史目標失效不開其他元件；待處理、跨頁、編輯器銷毀不重新開啟舊聊天。

沿既有sandbox/ai-provider-contracts的AiCanvasPlannerChecks新增：Span先轉a再交接連結、既有連結／目錄純設定交接零HTML、最後語系校正無權替換設定目標、未宣告能力／不相容元件／越界ID／任意動作拒絕。新增斷言已綁既有executor，但尚未執行，不宣稱真實模型或瀏覽器通過。人工驗收：兩個設定視窗的開啟／關閉／取消／確認，link檔案庫暫停返回不提早重開聊天，目錄API失敗仍可關閉；設定後接新指令依最新資料、還原設定前／後、舊聊天重開、跨站／跨頁／唯讀與取消生成不開設定。這些人工項目保留review，不列自動通過數。

本輪只做來源修改、JS語法、JSON與diff靜態檢查；未編譯、執行檢測、bundle或寫入資料庫。手動編譯／重啟MVC可能還原相依並寫入bin／obj；packages/EtheriT.Coker.GrapesJS的npm run build:mvc更新dist與MVC模組；src/EtheriT.Coker.Web.MVC的npm run create-bundles更新grapesjs-Coker6.min.js等既有引用資產，其實際流程先檢查DevExtreme授權再yarn及gulp buildDev，可能下載相依、修改lock file、產生多個資產與啟動監看。三者耗時依環境，本次均未執行。

## 2026-11-24 對話語系、目錄動態卡片與修改前還原點（目前有效規格）

本節取代下方「建議尚未實作」與瀏覽器強制回覆語系的舊記錄。模型以結構化replyLocale／replyLanguageBasis判讀：明確指定回覆語言優先，其次充分明確的使用者輸入；引文、HTML待改文案、品牌、網址、數字與短句不作切換依據。continuity由後端維持已驗證ConversationLocale，首次才依瀏覽器預設；中性語言判讀不得抹去同語言的區域偏好。最後UI校正採已選語系，新增HTML仍依授權網站WebsiteLocale。前端只持久化成功或必要澄清的回覆語系。真實模型語言判斷列人工驗收，不把fixture當多語能力通過。

未提供網址時可先將文字改為無href的a，摘要需說明尚未設定並詢問目的網址；後續以對話承接。確實缺少link-destination／new-text／asset-source可用missingInput與唯一SelectedId作澄清證據，不再強迫虛構兩個競爭目標；寬度、間距等仍依當前資料推斷。

目錄結構依Directory renderer實際.catalog_frame／.catalog／.template／.templatecontent區分。外框設欄軌計畫須回AI修正；只允許授權HTML中既有目錄.catalog的精確範圍選擇器「#id > .template」保留至執行時，避免把複製商品卡片規則轉為隱藏樣板ID。Grid補齊直接卡片width:auto／max-width:100%／min-width:0／flex-basis:auto；資料來源、樣板及HTML不重建。前端驗證實際Grid卡片未縮至格寬一半以下，失敗回滾；尚未瀏覽器驗證，不能宣稱已重現或解決所有目錄版型。

AI齒輪設定使用原生dialog／showModal，含標題、關閉、Esc與背景遮罩。版本選取不立即還原，需明確按還原。每次送出前保存實際畫布，與歷史聊天有無版本無關；成功訊息保留修改前／修改後ID，新增頂部「還原上次AI修改前」。還原其他版本前亦保存當前畫布以便返回；重新載入的畫布不視為最後聊天版本。20版本／200對話上限、頁面與站台草稿隔離維持，本機還原不等於伺服器儲存。

沿既有sandbox/ai-provider-contracts擴充AiCanvasPlannerChecks：輸入語言選擇與短句延續傳遞、網站語系不變、目錄外框錯誤修正到catalog及runtime規則、非目錄／越界runtime選擇器拒絕、缺目的網址的單目標澄清。前端人工驗收：齒輪hover與鍵盤開啟／Esc／焦點返回、選版本不立即套用、重新整理且聊天保留後送新指令再還原修改前、手動修改後切版本與返回、20版上限、取消／失敗／跨頁隔離、目錄改4→6欄與換頁／重載卡片及桌機手機。未執行隔離檢測、編譯、bundle或瀏覽器。

使用者需手動編譯／重啟MVC（可能還原套件並寫入bin／obj），並在packages/EtheriT.Coker.GrapesJS執行npm run build:mvc；已確認package.json為vite build後copy-to-mvc，會更新dist與MVC產生資產，耗時依環境；本次未執行、不修改產生資產或資料庫。

## 2026-11-24 連結結構編輯與安全錯誤原因

截圖的上游拒絕尚未取得該次reason，不能認定為缺少設定。靜態修正CanvasAiPlanning：選取文字轉連結須走content並保留完整片段；未提供網址建立無href的可編輯a，不猜網址，摘要說明尚未設定目的網址。上游422僅保留CanvasAiClient已白名單映射的安全訊息，三次失敗後不再用通用錯誤蓋掉。

沿既有sandbox/ai-provider-contracts的AiCanvasPlannerChecks加入Span轉a且保留ID／文字／無href的服務斷言；登錄既有案例，不新增通過數。未執行編譯、隔離檢測、真實Gateway或瀏覽器；需人工驗證原句、提供網址、後續編輯網址、內容保留及實際導航，並重現上游拒絕核對具體安全原因。僅C#變更，需手動編譯／重啟，可能還原套件及寫入bin／obj，耗時依環境；不需bundle。

語系新建議（尚未實作，現行仍依下節）：明確回覆語言要求優先；充分且明確的使用者輸入可切換對話語言；短句、品牌、引用及混合語言不宜觸發切換，資訊不足沿用使用者既有語系或瀏覽器預設。中文區域偏好不能只由字形推斷；HTML文案仍依網站語系。不得把此建議視為已通過的功能。

# 後台功能檢測流程與維護規則

## 瀏覽器回覆語系與網站HTML內容語系分離（目前有效規格）

本節取代先前所有「摘要／澄清依網站語系」規格。前端每次請求送navigator.languages[0]／navigator.language為BrowserLocale；Controller以長度、語系標籤與CultureInfo檢查，建立回覆專用ReplyLocale。未取得有效偏好時依Accept-Language品質權重選有效語系，全部缺少才回退網站語系。WebsiteLocale仍僅由授權站台取得，瀏覽器不能覆寫網站內容語系。兩者明確放入模型上下文、規劃與問題審查。

ReplyLocale用於AI摘要與必要澄清，需區域詞彙、慣用語與句型，不做單純繁簡字形轉換；WebsiteLocale用於新增／改寫HTML標題、本文、caption、alt、title。未要求更動的原文、ID、class、URL不翻譯。規劃Gateway仍用網站語系處理HTML，最後獨立UI訊息校正呼叫改以ReplyLocale指定回覆語系，僅取顯示文字，不採它的HTML或操作。ApprovedPlan及當前需求是操作與數量依據，Source僅草稿，不得把六欄誤述四欄。

AiCanvasPlannerChecks沿原sandbox/ai-provider-contracts補明確瀏覽器偏好、Accept-Language品質排序與q=0排除、無效標籤回退、無偏好回退網站；新增台灣回覆／日文網站的實際服務隔離案例，固定模型日文HTML通過內容審查後UI回繁中，UI校正故意產出中文HTML仍只能改訊息、日文HTML不變。既有日文回覆案例改為明確ReplyLocale=ja-JP，其他案例明確傳入zh-tw回覆語系。使用者瀏覽器與網站語系不同的真實模型能力、區域用語及手機／權限站台隔離列人工驗收，不新增自動通過數。

修改來源為aiAssistantPlugin.js、CanvasAiController、CanvasAiService、CanvasAiPlanning與隔離案例／清單；未執行build、test、bundle或資料寫入。請於根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"並重啟MVC；於packages/EtheriT.Coker.GrapesJS手動npm run build:mvc（vite build && node scripts/copy-to-mvc.mjs）。前者可能還原相依並產生bin/obj；後者產生dist及複製MVC資產，可能修改多個產物，耗時依環境。尚未執行隔離案例或實頁驗收，不宣稱跨語系已通過。

## 連續欄數切換通過但摘要語系失守

2026-11-24內建瀏覽器續測同一品牌列：四欄4／4／4、六欄6／6、改回四欄4／4／4皆實際生效，原12圖片src與12連結href及順序保留。使用者指出回覆簡中，已讀取當次聊天確認前兩則為「将当前布局调整为每行四个项目。」「将每行显示的项目数调整为6个。」，第三則才為繁中；DOM lang及內嵌siteLocale均zh-tw，確定不是網站設定遺失。此輪排版成功不能宣稱整體語系通過。

缺口是樣式計畫驗證成功後直接回傳summary，語系僅受規劃提示約束。新增固定一次UI訊息獨立校正，傳遞WebsiteLocale與來源訊息、保留已驗證ApprovedPlan供既有Gateway協定使用；移除History避免舊簡中對話成為語系基準，只採用校正後summary／clarification，絕不採用其新增或變更的操作。原最多3次規劃＋1次訊息校正，合計最多4次HTTP模型呼叫，沿原整體逾時及取消。校正服務／格式失敗不回可套用計畫，不顯示未校正摘要。

AiCanvasPlannerChecks補簡中來源→固定繁中校正、zh-tw傳遞與History清空、校正回覆故意含#outside操作仍僅採原操作、校正無效JSON不套用；既有成功呼叫數同步包含校正，原id／executor不變。人工清單補每次四→六→四的文字及必要問題驗收。新增校正未編譯、未執行隔離案例、未實際模型驗收；不能保證只靠新提示就已修好實際語系。

本次只改後端／檢測規格，需手動於根目錄dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"並重新執行MVC，可能還原相依並寫bin/obj，耗時依環境。本次不執行、不需bundle；現有未儲存四欄畫面保留。

## 四欄原句成功、六欄後續被 Gateway 澄清欄位驗證拒絕

本次使用者編譯後，內建瀏覽器「換成四個一排」實際成功：Grid四軌239px、12子項4／4／4且寬度均239px，12圖片src與12連結href及順序與修改前完全相同。續送「6個一排」失敗，開發診斷實際reason為「模型以解說代替必要的澄清問題」（Gateway ClarificationNotQuestion）；原四欄仍完整。已取得與使用者截圖同類provider-validation，不再將單次四欄成功當穩定完成。

CanvasAiClient改用畫布專用回覆型別保留已知FailureReason；ReadCanvasFailureDetails沿既有4096-byte上限與固定錯誤白名單取reason，不暴露供應商message／本文，原ReadCanvasFailure字串入口保留相容。規劃流程以結構化ClarificationNotQuestion分類，回饋明確欄位修正：clarification留空、說明放summary、回傳當前需求與當前畫布的操作，不要求客戶重述；三次預算、權限及不可破壞原圖防護維持。不解析客戶語言或錯誤翻譯文字來分派。

BackofficeSandboxAiGenericChecks沿原sandbox/ai-provider-contracts新增已觀察Gateway錯誤reason傳遞、原始供應商假秘密不洩漏、修正指令包含summary與CURRENT；人工清單補四→六→四連續實頁驗證。新增修正尚未編譯／執行隔離案例，六欄仍未驗收成功；目前內建頁面保留未儲存的四欄，未儲存／發布。

本次只改後端／檢測規格，需於根目錄手動dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"並重新執行MVC；可能還原相依並寫bin/obj，耗時依環境。本次不執行、不需因本次修正重建前端。

## 不同說法重現未生效的 Grid 計畫

使用者回報「換成四個一排」遭上游拒絕，本次內建瀏覽器用同句重現卻得到成功訊息；DOM量測顯示display:flex、grid-template-columns雖為repeat(4,...)但12項仍6／6且各159px。已確認另一個真實不穩定情境：軌道設定缺少Grid display相依，不可將前次單一成功當整體穩定。已重載還原未儲存結果，未儲存／發布。使用者截圖的上游拒絕本次未重現，仍不可宣稱已解決。

CSS適配依結構化操作補齊缺少的display:grid，再沿既有Bootstrap子項寬度釋放；若計畫明確指定display:flex等非Grid模式卻同時設定Grid軌道，回交AI修正，不覆寫其明確選擇。none／initial／unset／inherit／revert不強制啟用Grid。前端套用後對目前修改子樹的Grid目標檢查實際computed display，未生效則沿快照回滾，不能只憑CSS內容不同顯示成功。

開發診斷另加Reason，取已安全分類的驗證／上游錯誤翻譯（最多1000字），不放供應商原文、HTML或需求，讓provider-validation不再只有泛分類。AiCanvasPlannerChecks沿原executor增加實際缺display計畫一次成功、13條規則與原HTML保留，以及明確矛盾三次拒絕且Reason完整。人工清單補computed結果與使用者上游失敗原因。新增案例未執行、修正未編譯或實頁驗收；既有桌面單次成功紀錄仍只代表該次觀察。

需手動於根目錄dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"並重啟；在packages/EtheriT.Coker.GrapesJS執行npm run build:mvc（vite build && node scripts/copy-to-mvc.mjs）。編譯可能還原並寫bin/obj；前端產生dist並複製MVC資產，可能修改多個產物，耗時依環境。本次不執行、不改生成檔。

## 四欄桌面實頁驗證結果

本次使用者編譯後，在已登入內建瀏覽器重新載入站台49／canvas11019，以實際品牌列送出「調整為四個一排」。本次模型回覆「將容器調整為四個一排」，實際DOM驗證display:grid，四軌各239px；12個直接子項top座標分組為4／4／4，各項寬度均239px，視覺確認品牌圖正常，不再縮成40px細條。逐一比較前後12張圖片src及12個連結href，內容與順序完全一致。

這次桌面瀏覽器情境已實際驗證目標別名與Bootstrap→Grid欄寬適配；不能擴張宣稱所有AI檢測通過。未驗證手機、其他語言、四→五→六連續切換、保存重開、SQL寫入或自動隔離案例。未儲存／發布頁面，保留目前未儲存的四欄畫面供使用者檢查；AI面板已關閉以顯示完整品牌列。驗證截圖保存於本次工作階段visualizations目錄，不新增自動通過數，不改既有案例ID或executor。本次僅更新驗證記錄，沒有新增程式碼或重新建置。

## 實頁定位成功後的 Bootstrap 子項二次縮放

本次內建瀏覽器確認目標別名修正後「調整為四個一排」成功，容器實際Grid四軌各239px，12項分三排，原12張圖片與12個連結順序及網址完全保留。然而子項仍col-lg-2，寬度成每個Grid格的1/6約40px，畫面變細條，不能視為完成。已重新載入原頁還原未儲存結果，確認恢復Flex與每項159px；未儲存或發布。

新增框架套用適配AdaptBootstrapGridItems：當已驗證計畫明確把容器改為grid／inline-grid且指定grid-template-columns時，對其已有ID的直接Bootstrap col子項補width:auto、max-width:100%、min-width:0，釋放Flex欄寬在Grid的殘留效果。只補模型未明確指定的屬性，不改class、gutter、HTML、圖片或連結，不根據使用者句子判斷。新增規則仍沿100項／CSS安全校驗。

AiCanvasPlannerChecks沿既有sandbox/ai-provider-contracts補實際根容器別名Grid計畫、12個col-lg-2子項釋放繼承寬度、13條規則、一次呼叫與HTML不變斷言；人工清單補實際圖片寬度，不能只看欄數或成功摘要。新增適配尚未編譯、執行隔離案例或瀏覽器驗收；本次只確認定位修正已生效及視覺衝突可重現。

本次只改後端與檢測規格，手動於根目錄dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"並重新執行MVC；可能還原相依並寫bin/obj，耗時依環境。本次不執行、不需bundle，登入頁面保留供後續確認完整四欄視覺。

## 已取得模型實際未命中名稱與明確目標別名

本次建置後內建瀏覽器實際重現，Development／Local診斷已可讀：當前選取ihpg4且availableIds有完整49個品牌元件，第一個計畫卻用#container、第三個用#layout-container，分類均targets-unmatched。已確認這次不是XPath計算，而是模型使用未宣告名稱；未儲存頁面。

新增TargetAliases作為API明確契約：只有唯一且具唯一ID的fragment根才宣告#container／#layout-container，#selected對應實際點選元件。若片段內已有相同真實ID，不宣告該別名；多根不猜根。計畫驗證前只將已宣告的完整ID token轉回真實ID，可搭配後代／子代選擇器，再走原normalizer、範圍與CSS驗證；其他未知ID仍拒絕。不以需求關鍵字分派、不任意將所有錯誤目標改成根、不改HTML／圖片／metadata。

AiCanvasPlannerChecks沿sandbox/ai-provider-contracts新增實際觀察到的兩種名稱，斷言TargetAliases宣告、根與兩子項精確映射、一次成功且HTML完全相同；補同名真實ID與多根不宣告根別名。尚未編譯或執行新增案例；瀏覽器只確認原始失敗計畫，修正尚待使用者編譯重啟後驗收。

本次只改後端／檢測規格，手動於根目錄dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"並重新執行MVC；可能還原相依並寫bin/obj，耗時依環境。本次不執行、不需bundle。內建登入頁面保留供後續確認實際四欄結果。

## Local 啟動環境的診斷可見性

重啟後內建瀏覽器重現同一未命中，且唯讀確認Razor已載入console診斷程式，但沒有後端診斷輸出。檢查launchSettings確認本專案另有ASPNETCORE_ENVIRONMENT=Local；先前僅允許Development，漏掉此啟動profile。補Local且RemoteIpAddress為IPv4／IPv6 loopback時允許，Local遠端／缺IP與Production（含本機）仍不允許。失敗回應附diagnosticsEnabled布林，Razor在沒有計畫資料時也輸出availability，避免再次無法區分環境關閉或零筆資料。此環境缺口不代表已確認模型selector未命中的根因。

AiCanvasPlannerChecks沿既有executor補Development、Local兩種loopback、Local遠端／null、Production loopback六項閘門斷言；人工驗收確認兩種啟動profile可見性與正式環境無資料。尚未編譯或執行上述案例。本次瀏覽器只重現失敗，未儲存頁面。

需手動重新編譯並重新執行MVC，於根目錄dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"。可能還原相依並寫bin/obj，耗時依環境。本次不執行、不需bundle，內建登入頁面已保留供後續讀取實際selector。

## 實頁重現與開發用 selector 比對

本次已在內建瀏覽器登入後，以實際站台49／canvas11019選取品牌列重現「調整為四個一排」未命中錯誤，未儲存頁面。唯讀確認root為iqprv、row g-3 text-center brand-img，12個直接div子項皆col-4 col-md-3 col-lg-2，含既有連結metadata與圖片。這不是少資料或單純選錯層；但既有日誌無實際selector且本機沒有持久化日誌，尚未取得模型計畫，未定位根因。

新增最多三筆記憶體PlanDiagnostics，僅含attempt/category/SelectedId/最多100個當前ID及最多100個經字元／長度限制的selector；不含HTML、需求、供應商本文或金鑰，JsonIgnore禁止作為客戶端請求欄位輸入。Controller只有Development且失敗才回傳，其他情況null；MVC adapter只寫開發console、不進使用者聊天畫面。登入、站台與編輯權限檢查不變，不新增公開診斷端點或持久化檔案。

既有AiCanvasPlannerChecks補三次失敗保存實際安全selector／當前ID、request序列化排除的斷言。人工驗收需開發環境失敗console可讀、正式環境與成功回應不含資料，以及原畫布／圖片不變。案例未執行；瀏覽器本次僅重現失敗，不能算修復驗收通過。

需使用者手動於根目錄 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" 並更新執行中的後端，再以已登入內建頁面繼續重現讀取console診斷。編譯可能還原相依並產生bin/obj，耗時依環境。本次不執行build、restore、bundle、不儲存頁面；Razor adapter變更不需因本次修改重建GrapesJS資產。

## 整頁祖先路徑與選取片段定位

定位器原先直接將整條 selector 套到選取片段，body／外層container等祖先不在fragment中時，即使尾端 #gallery／.imageList 與子項真實存在仍回傳未命中。新增受限重定位：僅當完整 selector 未命中，且可移除完全不在片段中的前綴，剩餘路徑以現存唯一 ID 或唯一fragment根為錨點時才解析；不搜尋整頁、不猜近似ID、不跳過已命中局部節點後的錯誤路徑。原 specificity 保留，最終仍轉單一既有ID並沿既有CSS白名單驗證。

AiCanvasPlannerChecks 沿 sandbox/ai-provider-contracts 增加 body #gallery > a、.page-wrapper .imageList > a、#page-outside #gallery > a 三種片段外祖先路徑，一次成功、僅兩子項且原HTML／metadata不變。這是定位器具體缺口，仍無本次實際模型 selector，不能確認截圖就是此原因。尚未執行編譯、案例、真實模型或瀏覽器。

本次後端與檢測規格變更，手動於根目錄 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"；可能還原套件並寫bin/obj，耗時依環境。本次不執行、不需因這次修改重建前端。

## 元件定位失敗細分與片段 scope

CanvasAiStyleNormalizer 新增診斷 overload，保留舊呼叫相容性。未命中、選擇器語法、重複ID、規則格式、規則數及命中數上限各自回傳固定分類；ValidatePlan 將具體修正方向交給AI，最後畫面顯示易懂原因，不暴露原始selector、ID或路徑。伺服器既有安全日誌亦可區分，而非全部歸類targets。這僅修正可觀察性，沒有本次實際模型回覆／日誌，不能斷定截圖是哪一類。

確認原轉換器不支援合法 :scope，補上片段根容器的 :scope > a 等定位，只在目前fragment內解析並轉成既有ID規則，不擴大到整頁。其他動態偽類仍拒絕。

既有 AiCanvasPlannerChecks／sandbox/ai-provider-contracts 新增未命中與動態偽類各三次拒絕後不同訊息，以及 :scope > a 一次成功、只命中兩個既有子項、HTML不重建的斷言。人工清單補五類錯誤核對。保留ID／executor，未執行隔離案例、編譯、瀏覽器或真實模型。

本次只改後端與檢測規格，請手動於根目錄 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"；可能還原相依並寫入bin/obj，耗時依環境。本次不執行、不需因這次修改重建前端。

## 當前快照優先與有依據的澄清

移除「審查過一次後所有澄清皆直接回傳」的缺口。當前需求／SelectedId／HTML／EditorStructure／CSS／computed style 優先，History 只補充需求意圖；舊助手提出的圖片／文字、置中或寬度問題不是事實，不可重新開啟已被目前資料解決的問題。

客戶可見的目標澄清需附 clarificationTargets（2～8個既有唯一 ID），由程式驗證彼此獨立、不是祖先／子孫、不是已由 SelectedId 指向其中一組的選擇。未提供依據或已被目前選取解決則內部繼續規劃，三次耗盡不顯示無依據問題、不套用內容。維持既有 Gateway 欄位；clarificationTargets 為可選澄清證據，若上游未保留該欄位則不會對客戶顯示未驗證問題。此版本可顯示的澄清限有結構證據的目標選擇，其他設計細節由 AI 沿用目前設定，不宣稱能判定所有語意歧義。

AiCanvasPlannerChecks 沿原 sandbox/ai-provider-contracts 增加舊助手問題＋現有圖片快照、連問兩次後改操作、連問三次不顯示、兩個獨立既有目標允許澄清、已點選其中一組圖片後不再詢問；人工清單增加改選／還原後以最新資料判斷。固定回覆僅驗證流程，未執行案例、編譯或真實模型／瀏覽器，不宣稱實際模型已成功套用。

本次只改後端與檢測規格，請手動於根目錄 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，可能還原相依並寫入bin/obj，耗時依環境；本次不執行，也不需因這次修正再產生前端資產。

## 框架與實際排列結構進入規劃上下文

確認先前 selected 通用提示未攜帶非 selected 提示中的 Bootstrap 說明。新增 EditorStructure，明列 GrapesJS、專案 package.json 確認的 Bootstrap 5.3、Coker imageList／imageItem、Bootstrap 斷點，並依 HTML 結構盤點 row／相簿／重複圖片容器、父層、直接子項 ID／數量／class／圖片數／隱藏狀態；最多8容器、每組48項並標記截斷。此盤點不讀需求關鍵字，也不直接決定客戶操作。前端樣式參考另附實際 componentType／parentSelector，仍受原預算限制。

AI 規劃與問題審查必須以結構為基準，Bootstrap row／col／row-cols 及 gutters 是既有框架設定，目前像素欄寬是可修改的基準，不可誤認容器放不下。指定四欄已授權調整子項寬度，保留容器並換行；不能再問保留現有寬度或自動調整。既有契約以 scoped CSS 表達相容欄寬，避免為換 class 重建自訂元件；未新增不相容 Gateway 欄位。

既有 AiCanvasPlannerChecks／sandbox/ai-provider-contracts 補上12品牌 Bootstrap row／row-cols-lg-6／col-lg-2／g-3，第一回覆誤問容器寬度不足、第二回覆固定子項25%計畫，斷言框架／數量／原class均送達、12項規則、原HTML完整且兩次呼叫。人工清單補桌面三排四個、原容器／間距／手機斷點保留及相簿。固定回覆僅驗證契約，不代表模型結構理解、視覺或實際站台已通過；未執行編譯、隔離案例、瀏覽器或真實模型。

請手動於根目錄 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，並於 packages/EtheriT.Coker.GrapesJS 執行 npm run build:mvc（vite build && node scripts/copy-to-mvc.mjs）。編譯可能還原相依並寫bin/obj；前端產生dist及複製MVC資產，可能修改多個產物，耗時依環境。本次不執行、不改生成檔。

## 無動作的驗證診斷與合法 CSS 運算

靜態追查確認前後端 CSS 值白名單拒絕乘號，會擋下依既有間距計算等寬的合法 calc((100% - 3 * 16px) / 4)。兩端同步允許乘法字元，原分號／URL／expression／javascript／import 防護不變。不以此宣稱已確認截圖的實際模型失敗原因。

規劃提示由空陣列模板改成含可執行樣式項目的格式範例，仍由 AI 選取真實目標和值，不從需求正則分派。修正請求累積 ValidationFailures，避免只帶最後一種錯誤造成來回失敗。服務新增可選 ILogger，拒絕時記錄 attempt、provider、category 與已校驗的固定原因，不記錄 HTML、需求、RejectedProposal、金鑰或原始供應商本文。用戶錯誤區分空計畫、目標、CSS、格式與上游拒絕，不再把執行失敗推給客戶補充需求；開發分類只留日誌。

既有 AiCanvasPlannerChecks／sandbox/ai-provider-contracts 新增合法乘法計畫一次成功、三次空計畫拒絕且不要求補充，以及第三次修正包含前兩次失敗的斷言。人工清單增加四欄原句與伺服器拒絕分類核對。未執行隔離案例、編譯、真實模型或瀏覽器；缺少實際請求與日誌，不能宣稱截圖問題已重現或修復驗收通過。

請手動於根目錄 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，並於 packages/EtheriT.Coker.GrapesJS 執行 npm run build:mvc（vite build && node scripts/copy-to-mvc.mjs）。編譯可能還原套件並寫 bin/obj；前端產生 dist 並複製 MVC 資產，可能修改多個產物，耗時依環境。本次不執行、不改生成檔。

## 網站語系與可推斷細節不詢問客戶（目前澄清流程）

本節更新下節「澄清直接回使用者」行為。SelectedInstructions 明定所有 summary／clarification 使用授權網站 WebsiteLocale，含區域及繁簡變體；每次模型呼叫再附權威語系，不跟隨需求語言或歷史簡中回覆。未指定寬度、間距、排列方向、圖片比例與斷點時，沿用現有 CSS、computed style、元件結構及視覺慣例；必要時選保守相容預設。每排數量已明確就足以規劃，不要求客戶提供像素寬度、間距或 CSS 選擇。

首次澄清不直接顯示，將完整 ReviewProposal、原上下文、網站語系與「先推斷既有設定」的具體回饋交回 AI 審查；能完成就回可執行計畫，仍有真實且無法推斷的客戶可見選擇才顯示簡單問題。仍沿三次總呼叫預算；審查不是判斷中文關鍵字，也不新增語言白名單。前端補收 row/column gap、margin、padding、box-sizing、object-fit 與 aspect-ratio，保留 40 元件／16000 字元 JSON 預算。

既有 AiCanvasPlannerChecks／sandbox/ai-provider-contracts 新增截圖原句＋簡中技術問題草稿，斷言第二次送回語系、完整問題、實際間距後取得固定四欄計畫、不顯示草稿問題；真實兩組圖片選擇經第二次審查仍可回問；日文網站中文需求仍帶 ja-JP 並傳回固定日文摘要。沿案例 ID／executor，不新增自動通過數。固定模型回覆僅驗證流程與契約，不代表真實模型語系／推斷能力通過；尚未執行隔離案例、編譯或瀏覽器。

請手動於根目錄執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，並於 packages/EtheriT.Coker.GrapesJS 執行 npm run build:mvc（vite build && node scripts/copy-to-mvc.mjs）。編譯可能還原套件並寫入 bin/obj；前端產生 dist 並複製 MVC 資產，可能改動多個產物，耗時依環境。本次不執行、不修改生成檔。

## AI 規劃與驗證取代語言關鍵字分派（目前有效流程）

本節取代下方歷次記錄的中文欄數／放大／連結捷徑與零模型預期。CanvasAiService 移除所有以需求文字正則分派的局部處理；保留既有 Gateway editMode／styles／textStyles／html／clarification 契約作為可驗證編輯計畫。所有需求原文與近期對話交 AI 理解，站台語系控制新增文案，不限制輸入語言。新增 CanvasAiPlanning partial 統一規劃、驗證與最多三次總模型呼叫（內容修改另需一次 AI 核對，也計入三次），每次重設 PreserveContent 並以原 HTML 為基準。校驗失敗回傳具體 ValidationFeedback 與可容納的失敗計畫；澄清直接回使用者，429／權限／網路／服務失敗不自動重送。模型呼叫數累計，未知次數不猜測。

樣式操作不重建 HTML；無效 selector／CSS、空計畫、與已知 computed style 完全相同的計畫與遺失圖片的內容回覆皆不套用。內容替換目前要求原圖片（含重複圖片／source）保留；移除或換掉原圖片的能力仍受保護限制，不能宣稱已支援所有編輯動作。內容審查的 ReviewProposal 完整保留於預算內，無法容納時拒絕，不假稱已審查。

前端不再從需求句子判斷欄數／字級或是否擴大範圍；以渲染結構提供最多四層內最近的排列容器作編輯邊界，SelectedId 保留實際點選子元件，交 AI 決定最小目標。未選取／wrapper 不送出；原 ID 範圍、大小限制、取消、等待變更、權限與站台隔離維持。class-only 回覆原地更新，不以語言判定；替換前後及實際套用後檢查圖片完整，失敗沿快照回滾。不宣稱只檢查圖片數即可驗證排版效果。

既有 AiCanvasEdits 保留輸入邊界、JSON 總預算與 selector 正規化，改呼叫 BackofficeSandboxAiPlannerChecks：六種輸入原文與 SelectedId／locale 傳遞、固定樣式計畫保留自訂清單、區塊外修正、JSON／CSS 三次內修正、刪圖三次拒絕、澄清一次、429 一次與內容額外審查。沿 sandbox/ai-provider-contracts 原 ID／executor，不新增通過數。這是純記憶體 HTTP 回覆與獨立 InMemory fixture，不連真實模型／客戶資料庫；不能據此宣稱日文／越文模型理解、SQL 或瀏覽器通過。shared-ai-regression 與片語人工規格已重寫，不再要求中文捷徑零模型。舊記錄保留作變更歷史。

尚未執行編譯、隔離案例、瀏覽器或真實模型。使用者需於根目錄手動 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，並於 packages/EtheriT.Coker.GrapesJS 手動 npm run build:mvc（vite build && node scripts/copy-to-mvc.mjs）。編譯可能還原相依並寫入 bin/obj；前端產生 dist 並複製 MVC 模組資產，可能修改多個產物，耗時依環境。本次不執行、不修改生成檔。

## 五個一排與一般欄數

先前欄數解析僅允許二、三、四、六，因此截圖的 5個一排／修改為5個一排落入模型後被內容保護拒絕。改為辨識 1～12 的數字及中文，超出範圍或數字溢位明確拒絕且不呼叫模型。Bootstrap 無法平均分配十二格的欄數（如五、七）改走 scoped Grid 純樣式；已有 Grid 時後續六／四欄也更新 Grid，避免只改 Bootstrap class 卻殘留舊 Grid。圖片清單沿原純 CSS 路徑保留 HTML 與元件。

既有 AiCanvasEdits／sandbox/ai-provider-contracts 補上五欄原句、中文五與其他 1～12 欄數、0／13／超大數字拒絕，以及 Bootstrap Grid 五→六→四的規則斷言。shared-ai-regression 補 12 圖五欄五、五、二的視覺驗收與再切換六／四，沿用案例 ID 與 executor。未執行隔離案例、編譯或瀏覽器，不能視為畫布已通過。

本次不改前端，請於根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"；可能還原相依並產生 bin/obj，耗時依環境。本次不執行 build、test 或 bundle。

## 四欄後以短句改回六欄

截圖的「6個一排」未包含原辨識要求的修改動詞，落入模型 HTML 流程後被內容保護拒絕。明確欄數解析現接受省略動詞的數字／中文短句，例如 6個一排、六個一排、4個一排、四個一排，並支援請幫我改成等前綴；仍以整句匹配，複合需求不會只執行部分指令。沿既有純 CSS 圖片清單流程覆寫同一 #id 的 grid-template-columns，原圖、連結與 HTML 不變。

既有 AiCanvasEdits／sandbox/ai-provider-contracts 增加四欄 CSS 與成功對話存在時，五種短句／前綴各自回傳指定四或六欄、零模型、46 條 scoped 規則與原 HTML 不變的斷言。shared-ai-regression 補 12 品牌四→六→四及還原後再次修改的人工驗收。沿用 ID／executor，未執行隔離案例或瀏覽器，不宣稱畫面已通過。

本次只有後端與檢測規格變更，不需因這次修正再產生前端資產。請於根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，可能還原相依並產生 bin/obj，耗時依環境。本次未執行編譯、測試、bundle。

## 圖片清單直接修改每排數量

精確欄數指令除 Bootstrap 外，新增圖片清單純 CSS 路徑：在選取片段定位最內層、直接子項皆含圖片的唯一重複項目容器，改 grid 欄數與項目寬度，HTML 完全不變。自訂 data-*、原圖、連結、子元件及標題均保留，不送模型重寫 HTML，也不因既有 data-* 被安全 HTML 重建流程拒絕。多組候選仍澄清；缺少可用 ID 明確拒絕，不回退重建。hidden／d-none／backstageType 樣板不納入項目。Bootstrap 遇既有自訂屬性亦可改走此路徑。

前端 ID 準備涵蓋整個選取片段，與最多 40 個 computed style 預算分離，避免圖片項目超過 40 時後段不能定位。純 CSS 路徑沿既有 scoped ID 與最多 100 條安全規則檢查；目前圖片清單指定欄數會作用於所有螢幕寬度，不宣稱保留原手機欄數。

AiCanvasEdits／既有 sandbox/ai-provider-contracts 新增 45 圖、data-*、外層標題、零模型、原 HTML 完整相同、46 規則與末項定位、缺 ID 拒絕斷言；原破壞性模型回覆案例改用仍走模型的欄數說法，繼續檢查刪圖防護。shared-ai-regression 補上相簿、一般卡片、超過 40 項、手機、還原與保存重開。案例 ID／executor 不變，尚未執行隔離斷言或瀏覽器。

請手動編譯 MVC，並於 packages/EtheriT.Coker.GrapesJS 執行 npm run build:mvc（vite build && node scripts/copy-to-mvc.mjs）。編譯可能還原相依、寫入 bin/obj；前端產生 dist 並複製 MVC 資產，可能修改多個產物，耗時依環境。本次不執行編譯、測試、bundle，不修改生成檔。

## 排版成功卻清空純圖片品牌列

截圖顯示成功後品牌列空白。靜態追查確認原 content 回覆可整段替換，文字檢查不能保護沒有文字的圖片；尚無實際請求／回覆可判定是模型刪圖或 GrapesJS 重建自訂元件造成。排版需求現由後端比對完整節點結構、深度、非 class 屬性、圖片／連結網址、ID、重複圖片與文字，僅允許 class／CSS 調整。前端套用前再比對 DOM，將 class 更新至既有元件，不刪除重建元件樹，保留自訂類型與子層；定位失敗不套用。取消與原有回滾流程維持。

AiCanvasEdits 沿既有 sandbox/ai-provider-contracts 增加純圖片空容器、刪一張相同網址圖片、改圖址、改連結四種實際服務拒絕斷言，以及完整樹只改 class 可通過。shared-ai-regression 人工驗收補元件實例、子層及自訂資料保留、錯誤沒有成功版本、設定選修改前版本還原。沿用案例 ID；尚未執行隔離斷言、編譯或瀏覽器，不宣稱已重現實際清空根因或通過視覺驗收。

手動重新編譯 MVC（dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"）並於 packages/EtheriT.Coker.GrapesJS 執行 npm run build:mvc（vite build && node scripts/copy-to-mvc.mjs）。編譯可能還原套件並寫入 bin/obj；前端產生 dist 並複製 MVC 模組資產，可能修改多個產物，耗時依環境。本次不執行、不修改生成檔；先由設定還原到修改前版本再驗收，不儲存空白結果。

## 畫布排版參考資料合併超限

最新截圖的「畫布或對話太長」來自 CanvasAiService 合併模型 context 後的 32000 字元檢查；新增 CSS／排版參考與重複 SelectedTarget 文字後，個別合法欄位仍可能合計超限。模型訊息內層 JSON 改用保留中文的編碼，避免中文及 HTML 字元跳脫造成膨脹；此字串只作模型輸入，不插入網頁，外層 HTTP JSON 仍沿原序列化流程。

實際序列化後超限時，先省略可選 CSS 並標記截斷，再省略 HTML 中已有的 SelectedTarget 重複文字，最後由尾端移除完整樣式參考項目，至少保留第一筆。完整 HTML、目前指令、AllowedSelectors、屬性限制與近期對話都不截斷；必要資料仍超限時回傳明確的小區塊提示，不宣稱清除對話即可解決。不提高 Gateway 限制、不自動重送、不改權限或站台範圍。

既有 sandbox/ai-provider-contracts 的 AiCanvasEdits 增加合併超限精簡、中文不膨脹、原始 HTML／指令／selector／近期澄清對話完整、樣式陣列有效且保留第一筆，以及必要內容超限拒絕的實際 helper 斷言。shared-ai-regression 增加截圖原句與原有對話的人工回歸。維持案例 ID／executor；未執行隔離斷言、編譯、瀏覽器或真實模型，不能宣稱畫布已驗證通過。

本次只改後端與檢測規格，不需因這次修改重建前端。請於根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" 確認編譯；可能還原相依並產生 bin/obj，耗時依環境且可能較長。本次未執行。

## 畫布選取層級與排版子層

選取片段是可編輯邊界，不再暗示只能調整根節點。明確欄數指令可定位外層容器內唯一 Bootstrap row，保留其他標題與說明；多組 row 回傳澄清且不套用。前端僅對每排／欄數意圖，在所選片段沒有 row／grid／橫向 flex 排列時，最多向上四層尋找最近排列容器，不能選到整頁 wrapper；定位後在畫布顯示實際目標，一般文字或圖片需求不擴大。原取消、站台／資源與等待期間變更檢查繼續綁定這個實際目標。

computed style 補上寬度、grid、flex、間距與對齊，先收集直接子層再收集深層，保留最多 40 元件及 16000 字元有效 JSON 預算。selected 請求提供最多 8000 字元既有 CSS 作為參考並標記截斷；仍不得把 class 規則套到區塊外，整體請求大小限制維持。

既有 AiCanvasEdits／sandbox/ai-provider-contracts 補上外層包住唯一品牌列時調整子層且保留標題／說明、多組排列澄清且零修改的執行斷言。shared-ai-regression 人工規格補上選取外層、row、內層圖片／連結、四層與 wrapper 邊界、文字改色不擴大、排版參考大小、取消／還原及權限站台隔離。保留案例 ID；前端人工規格不列自動檢測數。上述隔離斷言、瀏覽器與模型驗收均未執行。

使用者需手動編譯 MVC，並於 packages/EtheriT.Coker.GrapesJS 執行 npm run build:mvc（已確認為 vite build && node scripts/copy-to-mvc.mjs）。編譯可能還原相依並產生 bin/obj；前端流程產生 dist 並複製 MVC min.js／CSS 等資產，可能修改多個產物且耗時依環境。本次不執行 build、test、bundle，也不修改生成檔。

## 品牌畫布四個一排未提出修改

截圖的 EmptyProposal 是服務未提出修改，與輸入大小驗證不同。selected 提示補上明確欄數是可執行排版需求、完整 HTML 與圖片／連結保留規則。對精確的「修改為四個一排」「幫我改為四個一排」等欄數指令，已知 Bootstrap row 的直接 col 子項由本機調整 md 與更大斷點欄寬；保留手機欄數、ID、其他 class、圖片網址、連結與順序，不呼叫模型。未知容器、複合需求及不安全 HTML 不走局部捷徑，維持模型與原驗證流程。

既有 sandbox/ai-provider-contracts 的 AiCanvasEdits 增加兩個原句、12 品牌完整保留、桌面四欄與手機兩欄、零模型呼叫，以及複合需求／未知容器交模型的隔離斷言。沿用案例 ID 與 executor；shared-ai-regression 補上桌面三排四個、手機、連結、還原、唯讀／跨站與等待期間修改的人工驗收。未執行隔離案例、編譯、瀏覽器或真實模型，不代表四欄視覺結果已通過。

本次只變更後端來源與檢測規格，無新增前端資產變更。請於根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"，確認 C# 編譯；可能還原相依並寫入 bin/obj，耗時依環境且可能較長。本次不執行。

## 選取容器排版請求的輸入大小

「指令或畫布內容不符合限制」是 Chat 在模型呼叫前的欄位驗證，不代表模型拒絕四欄指令。插件收集最多 40 個元件的 computed style 時，新增序列化總長 16000 字元預算，省略空白及超長單一值，參考資料達預算就停止收集，不截斷 JSON，也不截斷選取 HTML。HTML／CSS 超限在送出前明確提示；Chat 保留既有大小與權限限制，拆分為內容、樣式、對話、樣式參考及無效欄位提示。

既有 sandbox/ai-provider-contracts 的 AiCanvasEdits 新增四個一排合法請求、樣式參考邊界及超限、HTML／CSS／對話超限分類斷言，不連模型或客戶資料庫。shared-ai-regression 人工規格補上含 40 個以上子元件的品牌容器排四欄、檢查請求樣式參考為有效且不超限 JSON、只影響所選容器；未執行隔離檢測、編譯或瀏覽器驗收，不宣稱四欄結果已通過。

需手動重新編譯 MVC 及在 packages/EtheriT.Coker.GrapesJS 執行 npm run build:mvc；編譯可能還原相依並產生 bin/obj，前端流程產生 dist 及複製 MVC 資產，可能修改多個產物，耗時依環境。本次不執行上述流程。

## AI 設定工具列顯示回歸

AI 面板標頭改用專屬 div 工具列，避免宿主針對頁面 header 的樣式或顯示控制影響設定／關閉按鈕；以面板直屬 CSS 明確設定正常定位與不壓縮高度。更新 shared-ai-regression 人工規格，核對編輯器一般／全螢幕及窄螢幕下標題、設定與關閉均可見；設定可展開版本與清除入口，長對話捲動不帶走工具列。未執行瀏覽器驗收或 bundle，不能視為通過；需依下方既有 build:mvc 流程手動更新資產。

## 畫布 AI 聊天與本機版本

右側改為聊天、底部輸入與目前選取提示，移除修改範圍及獨立版本工具列；送出固定 selected、autoDetect=true，只處理送出時選取元件，未選取或選到 wrapper 不送出。保留 HTML/CSS 校驗、取消、內容變更與跨資源防護。成功套用的回覆以穩定版本 ID 綁定「還原此版」；設定內保留版本時間／需求摘要選擇器及「清除本機內容」。還原會新增對話紀錄，不自動發布或保存頁面。

既有資源識別鍵保存最多 20 份版本與 200 則對話，舊版僅有版本的資料仍可從設定還原；送往服務只包含最近最多八則 user／assistant 及有效的 8000 字元內 JSON，不送版本資料。清除先確認，只移除目前資源的本機版本及對話，保持畫布與伺服器內容；取消不清除。版本淘汰後舊對話不提供失效還原按鈕。

更新 shared-ai-regression 人工驗收規格：選取／未選取、送出即顯示、成功版本連結、錯誤與取消無成功版本、設定展開、舊紀錄相容、重開與跨頁隔離、兩種還原入口、未存修改確認、清除確認及窄螢幕捲動。保留既有案例 ID，不新增自動通過數；未執行瀏覽器、build、test 或 bundle。修改只涉及插件 JS/CSS 及檢測文件，不新增後端或資料庫操作。

需使用者於 packages/EtheriT.Coker.GrapesJS 手動執行 npm run build:mvc（vite build && node scripts/copy-to-mvc.mjs），產生 dist 並複製 MVC 模組資產，可能修改多個產物且耗時依環境而定；本次不執行，也不修改既有生成檔。

## AI 設定選單預設不開放

NavigationProvider 的 AiSettings 選單預設 Enable=false；沿用既有網站功能權限，只有本站明確授予 AiSettings 才能開放，再依使用者角色判斷檢視與編輯。單獨授予 AiSettings.View 或系統維護身分不能開啟停用的網站功能；既有明確開放的網站維持可用。不變更頁內 AiEnabled 開關、金鑰或 JavaScript，不新增資料庫變更。

既有 sandbox/ai-settings 執行器新增隔離斷言：無網站功能授權時不可見及不可編輯、使用者 View 授權不能開放、本站明確開放後可用、撤銷後再次不可用。權限資料只寫入獨立 InMemory fixture。人工驗收另確認選單、直接頁面及相關 API 均遵守網站功能與角色權限，其他站台不受影響。未執行編譯、檢測或瀏覽器驗收，不代表已通過。這次選單修正不需重建前端資產。

## 畫布修改方式統一自動判斷

移除 aiAssistantPlugin 的「修改方式」選單，使用者只選修改範圍並描述需求。selected／canvas 請求固定 autoDetect=true，初始 preserveContent=true；既有模型結果與後端局部處理決定實際修改方式，前端仍檢查後端回傳 preserveContent。new 範圍仍為 autoDetect=false／preserveContent=false，用於新建內容。保留後端欄位以相容既有客戶端，不新增權限或改變站台隔離，原文保留與 HTML/CSS 套用檢查維持。

更新 shared-ai-regression 人工規格：畫面沒有修改方式選項，selected／canvas／new 各範圍的參數正確；局部放大＋連結、純樣式、明確改寫及新建內容均能沿既有流程處理。取消、等待期間變更、權限／跨站拒絕與本機版本還原不變。這是待執行的瀏覽器驗收，不新增自動案例或通過數；本次未執行編譯、測試或 bundle。

需使用者於 packages/EtheriT.Coker.GrapesJS 手動執行 npm run build:mvc，實際為 vite build && node scripts/copy-to-mvc.mjs，會產生 dist 並 minify／複製 MVC 的模組 JS、CSS 等資產，可能改動多個產物，耗時依環境而定。本次不自行執行，不以 MVC 的 create-bundles 替代此套件流程。

## 局部放大與連結不得刪除未指定文字

修正使用者原句「協助我把入口兩個字變大\n修改為連結」未被局部處理接住，模型自行選 content 後整段替換的問題。新增 TryPresentSelectedPhrase，完整識別已支援的放大／縮小、色碼與待設定網址連結組合，在原 HTML 上處理；不認識的其他操作仍交給模型，不忽略未理解的子指令。兩個字放大以繼承字級加 4px，其他文字、字型與內容保留。放大單一片語使用既有文字 span，連結組合只包覆指定原文，href 留待編輯，零模型呼叫。

另在 selected 的外觀／連結請求加入完整原文比對，模型即使回傳 editMode=content，也不能用只有指定兩字的 HTML 覆蓋整個標題；文字不同即不套用。明確文案改寫／刪除等操作不由這條外觀保護規則攔截，既有文字替換流程維持。

擴充既有 BackofficeSandboxAiCanvasChecks／sandbox/ai-provider-contracts：原句保留「品牌入口」、僅入口成連結且放大、只放大不刪品牌、外觀請求中模型回傳只有入口時拒絕、保留完整文字的模型連結內容仍可套用。使用獨立記憶體 fixture、不連外，尚未執行。人工重現需先回到未被截斷的本機版本，再送原句確認四字保留、只入口放大並可設定網址；此修正不會推測或重建先前已刪掉的內容。未執行編譯、檢測或瀏覽器驗收；只修改後端，不需 bundle／Migration。

## 選取區塊 CSS 與待設定網址的局部連結

AI 回覆的靜態 ID／class／標籤、後代／直接子代與逗號群組選擇器，先在目前修改 HTML fragment 中定位，再由 CanvasAiStyleNormalizer 轉為前端既有可套用的 #id 規則；缺 ID 時僅補 ID，保留原文與 class，處理相同屬性的 specificity／先後順序。不把 class 規則發布到全站，未命中修改範圍或不支援的動態 selector 不套用，仍保留 CSS 屬性／值與 HTML 檢查。前端協定不變，不需 bundle。

「把入口兩個字換成連結\n顏色變成 #336589」這類指定原文＋連結＋明確色碼，由既有局部連結流程直接處理，不呼叫模型；未提供網址時建立可後續編輯的 a 元件且不填 href、不猜網址。保留其他文字與字級，色碼只作用於該連結；原有完整 HTTPS 網址流程保留。重複目標或不在選取區塊時仍不任意擴大範圍。

新增 BackofficeSandboxAiCanvasChecks，綁至既有 sandbox/ai-provider-contracts：class／標籤／直接子代／群組定位、同目標屬性優先順序、補 ID 不改原文與 class、區塊外零套用、實際 CanvasAiService 的 class 回覆成功、危險 CSS 值仍拒絕，以及使用者原句的零模型呼叫／只連結入口／保留品牌／href 留空／指定色碼回歸。所有寫入僅在現有獨立 InMemory fixture 與暫存金鑰，不寫客戶資料庫、不連外；未執行，不宣稱瀏覽器或 SQL 通過。

人工驗收：指定「品牌入口」區塊，使用原句後確認入口成為可編輯連結、顏色為 #336589、品牌與字級不變，之後從連結編輯功能填入網址；另測跨子節點、重複文字、提供完整網址、class／標籤樣式回覆只影響選取區塊，以及不安全 CSS 仍不套用。尚未執行編譯、隔離檢測或瀏覽器。需使用者手動編譯 MVC，可能還原套件並更新 bin/obj，耗時依環境；無 Migration 或資產變更。

## 測試連線成功文案

系統預設與外部供應商測試成功的使用者訊息統一為「連線成功」，不加入生成範圍、JSON 或儲存狀態等技術說明。實際檢查流程與失敗結果不變。更新既有 preview-permissions-and-no-write 人工規格，核對成功彈窗及狀態文字均為「連線成功」，失敗不可顯示成功；尚未執行編譯或實際驗收。本次只修改 C# 與檢測文件，不需 bundle。

## 通用 AI 與畫布適配器分層

新增 Application.Shared/Ai/AiContracts（含 IWebsiteAiService）、MVC 的 WebsiteAiService、AiInputValidation 與 CanvasAiClient；Application Service 可引用共用契約而不反向依賴 MVC。AiClient 移除 canvas-edit、HTML、語系、畫布錯誤解析及固定 JSON 假設，改處理多輪 user／assistant 訊息、inline 圖片、文字／JSON 格式與輸出上限。CanvasAiService 改依賴 CanvasAiClient，保留原畫布校驗；設定頁固定 JSON Test 更新至通用契約。畫布入口 readiness 移至 CanvasAiAvailability 檔，未改其權限／可用性語意。通用服務每次讀取本站設定、尊重開關與取消／逾時；不新增無業務權限邊界的公開 Chat API。

系統預設只有已知畫布 Gateway，保留原協定；通用任務明確回傳 501 且不送 HTTP、不默默回退。外部三家支援文字與 PNG／JPEG／WebP Base64 圖片轉換；各功能仍負責上傳完整性、資料存取、提示詞與業務結果驗證。圖片張數／MIME／檔頭／Base64／大小、訊息角色／數量／長度、輸出上限不合法時零模型呼叫。沒有串流、工具／SQL 執行或客服、商品新增功能。

新增 BackofficeSandboxAiGenericChecks，由既有 sandbox/ai-provider-contracts 呼叫（保留案例 ID／數量），使用隔離記憶體設定與純記憶體 HTTP handler：三家純文字不強制 JSON、多輪 assistant 映射、inline 圖片欄位、非法角色／圖片／張數及 token 限制零 HTTP、通用 self 不支援、舊 Gateway workflow／HTML／語系與呼叫數、已知 422 錯誤不洩漏，以及共用服務讀取加密本站設定／停用後即時拒絕。設定寫入只在獨立 InMemory 與臨時金鑰 fixture，不碰客戶資料庫。原 provider-contracts 的 JSON／截斷／錯誤與模型清單斷言仍保留。

尚未執行上述案例、編譯、瀏覽器或真實供應商，不代表 SQL／圖片分析／畫布已通過。新增內部人工規格確認畫布權限與前端契約不變；沒有新增自動通過數。此修改沒有前端資產或 Migration。整合範例、限制與建議手動編譯命令見 docs/AI_INTEGRATION.md；命令可能還原套件並寫入 bin/obj，耗時依環境而定，未由 Codex 執行。

## 帳戶模型清單與下拉選擇

AI 設定新增「載入模型」及名稱＋ID 下拉，保留自訂模型 ID。使用者明確點擊才查詢，不在開頁、切換或保存時連外。查詢可以使用未保存的新金鑰及 Claude 工作區，未填模型仍可查詢；只有這條模型查詢路徑呼叫 Prepare(requireModel:false)，保存與生成原模型必填規則維持。Models POST 沿用編輯權限、防偽、本站與版本驗證；保留已存金鑰時前端不回填金鑰，後端解密讀取，替換時僅經同源 HTTPS 傳入新金鑰。查詢不保存、開放功能或生成，不使用客戶資料庫做測試寫入，不快取不同站台的憑證或模型清單。

新增 AiModelCatalog，以既有禁止轉址 WebsiteAi HTTP client 對三家固定 HTTPS 目的地執行 metadata GET；Claude 帶工作區與版本，Claude／Gemini 支援分頁，Gemini 只取 generateContent，模型 ID 去重並符合保存格式。限制 30 秒、最多 20 頁、每頁 256 KiB／最多 2000 選項，重複 cursor、超限、非 JSON、HTTP 或網路錯誤都拒絕且不回傳部分清單／供應商原文、不重試／回退。OpenAI 清單未提供 Responses 相容性能力，列出 API 回傳且符合 ID 格式的模型；清單不是測試通過，選擇後仍需保存並測試。新模型取不到或不在清單時可以自訂。切換供應商、金鑰操作、新金鑰或工作區即清除舊選項；查詢失敗保留目前模型，用 co.sweet.error 回饋，模型名稱用 textContent 輸出。

新增 BackofficeSandboxAiModelChecks，從既有 sandbox/ai-provider-contracts 執行器實際呼叫：首次無模型 Prepare 成功但保存 Prepare 拒絕、固定目的地／GET／驗證標頭／無金鑰 URL、Claude workspace／分頁／去重、Gemini 去除 models/、生成方法篩選與 pageToken 編碼、OpenAI ID、空清單、400／401／403／429／500 不洩漏、不重試、非 JSON／超大／重複 cursor 拒絕、網路錯誤及 self 零連外。沿用原自動案例 ID／數量，未執行。

新增模型選擇人工規格（不綁 executor，不列使用者自動通過數）：金鑰尚未保存就載入再選擇保存；舊模型不在清單時保留；自訂模型可改；切換三家、金鑰與工作區後不可選舊清單；唯讀不可查詢；缺防偽、跨站、舊版本及撤權拒絕；慢網路與失敗不清除使用者設定；查詢前後設定及版本不變，Test 仍無 Body。沒有新增 Seed、schema 或 Migration。

本次僅靜態檢查，未執行 build、檢測、瀏覽器、真實供應商呼叫或 bundle。建議使用者編譯 MVC（可能還原套件並寫入 bin/obj，時間依環境），並在 src/EtheriT.Coker.Web.MVC 手動 npm run create-bundles；此流程先檢查授權，再 yarn && gulp buildDev，可能下載相依、修改 lock file、產生大量資產與啟動監看，可能耗時較長。

## 儲存成功不要求重新開啟編輯頁

保存成功彈窗只顯示「AI 設定已儲存」。前端既有 apply(data) 即時套用保存回應與版本，Test 與 CanvasAiService.GenerateCore 均在呼叫時讀取本站最新設定；更換供應商、模型、金鑰與 Claude 工作區 ID 不需額外重開或自動重載編輯器。人工回歸需保存後直接測試最新設定，再於已啟用 AI 的編輯器送出新請求核對最新供應商／工作區；不自動發出付費測試或生成。已開啟編輯器的 AI 入口啟用顯示仍由初始化判定，這次不宣稱已實作跨頁入口同步。尚未執行瀏覽器或外部驗收，未執行 bundle。

## AI 設定共用彈窗回饋

保存與測試結果統一使用 co.sweet.success／error，收到有效保存回應且 apply 成功後才顯示成功；不再以頁首或按鈕旁文字作為操作結果回饋。測試費用及重新載入確認改用 co.sweet.confirmAsync，確認期間鎖定操作，取消不送 API；確認後仍保留原防偽與站台比對。後端文字先 HTML 編碼再交給共用彈窗的 html 參數，避免當作標記解析。

更新既有 preview-controls 人工回歸：捲至底部，成功、前端驗證失敗、防偽取得失敗與保存 API 失敗皆顯示共用彈窗；處理中停用、結束恢復。外部測試與重新載入顯示系統確認窗，取消及連點無 API，確認一次只執行一次，測試結果成功／失敗亦用共用彈窗，錯誤中 HTML 字元顯示原文；窄螢幕可閱讀。尚未執行瀏覽器驗收，不新增自動通過數。只修改 Razor 與 JS 原始碼，需手動執行 MVC 的 npm run create-bundles；可能下載相依、修改 lock file、產生大量資產及啟動監看，耗時依環境而定。本次未執行。

## Claude 工作區 ID

新增選填 AiClaudeWorkspaceId（StoreSet ID 40、群組 9、文字、預設空白），AI 管理參數由四個改為五個；沿用本站明細、通用寫入保護與版本指紋。只有 Claude 顯示欄位並送出 anthropic-workspace-id；空白不送，支援已綁定工作區金鑰。切換至其他供應商保存時清空工作區 ID。限制 wrkspc_ 後接 ASCII 英數、總長不超過 100，拒絕標頭注入。工作區 ID 非密鑰，允許回填；金鑰維持加密及遮罩。Test 仍無 Body，只用已保存設定。

擴充既有 sandbox/ai-settings 與 sandbox/ai-provider-contracts：五筆設定、工作區保存重讀、單獨變更更新版本且保留金鑰、換供應商清空、Claude 正確標頭、空白省略、其他供應商不帶入，以及無效／超長／換行 ID 拒絕。保留穩定案例 ID 與數量；未執行，不能宣稱真實 Claude 或 SQL 驗證通過。

人工驗收：完成 Seed 部署、編譯及資產更新後，保留原金鑰，填入具有存取權的工作區 ID 並保存，重開比對；未保存時不能測試。分別測試已綁定金鑰＋空 ID、未綁定金鑰＋有效 ID、錯誤／無權限工作區、跨站保存拒絕、唯讀停用及切換供應商。此項設定缺 Seed 時沿用既有拒絕讀寫行為，不在執行時補建；部署前需先套用 Seed。

未建立 Migration 或修改既有 Migration／snapshot。建議由使用者於 Repository 根目錄執行並審查：

```powershell
dotnet ef migrations add AddClaudeWorkspaceIdSetting --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
```

命令可能編譯及還原套件，會建立 Migration 與更新 snapshot，耗時依環境而定。預期只新增 StoreSet ID 40；必須確認 ID 沒有衝突，且沒有夾帶其他尚未套用的 Seed／schema 差異。既有站台新明細未存在時使用空白，不變更原金鑰。審查、備份與確認目標環境後，再自行執行：

```powershell
dotnet ef database update --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
```

此命令會套用所有待處理 Migration 並寫入資料庫，可能鎖定資料、編譯、還原且耗時較長。本次未執行。MVC 需手動 npm run create-bundles（先檢查授權，再 yarn && gulp buildDev），可能下載相依、改 lock file、產生大量資產與啟動監看；未由 Codex 執行。

## API Key 非 ASCII 字元回歸

WebsiteAiSettingsService.Prepare 在儲存前拒絕非可見 ASCII 金鑰，AiClient 在建立外部請求前使用同一驗證，避免 HttpClient 寫入標頭才拋出 Unknown 連線例外。既有設定讀取不新增此限制，讓管理者仍能進入頁面更換錯誤金鑰；測試回傳安全設定錯誤，不回傳原金鑰，不修改或猜測字元。

擴充既有 sandbox/ai-provider-contracts 執行器：中文、全形、遮罩及零寬字元不可保存，已存錯誤金鑰不可呼叫 HTTP，錯誤不洩漏假金鑰；案例 ID 與自動案例數不變。尚未執行編譯、隔離檢測、瀏覽器或外部 API。人工驗收需先以完整有效金鑰更換並儲存，再點測試；不可用 Console 列表遮罩內容代替原始金鑰。

## AI 連線失敗分類

AiClient 依 HttpRequestException.HttpRequestError 區分 DNS、安全連線、網路、Proxy 與無效／中斷 HTTP 回應，對使用者回傳固定可理解提示；伺服器 warning 日誌僅記錄供應商鍵值、錯誤分類及內層例外型別，不記錄金鑰、請求內容或原始例外訊息。未知錯誤維持明確失敗，不重試、不回退、不略過 TLS 驗證。

擴充既有 sandbox/ai-provider-contracts 執行器與穩定案例 ID：純記憶體 handler 模擬六種連線錯誤，斷言 502、分類提示、不洩漏例外中的假金鑰及僅呼叫一次。尚未執行，不代表實際 DNS、憑證或 Claude 串接通過。由使用者重新編譯啟動 MVC 後，再點測試取得分類；本次僅修改 C# 與內部檢測資料，不需重產 bundle。

## AI 已儲存設定連線測試

WebsiteAi/Test 改為無 Request Body 的 POST，由後端依登入者目前授權站台讀取已儲存的供應商、模型及解密金鑰，固定測試訊息仍由後端建立；不接受前端草稿覆寫。保留編輯權限、防偽、前端 Token 站台比對、30 秒逾時、費用確認及不保存／不開放功能的行為。未儲存變更時停用測試並提示先儲存。API Key 欄位仍供更換並儲存金鑰使用，保留金鑰時儲存送出空字串，測試則不送出任何設定欄位。

更新既有 preview-permissions-and-no-write 人工規格，涵蓋空 Body、後端使用已存設定、草稿不可測試及舊客戶端傳入設定不可覆寫等回歸。未新增自動通過數；未執行外部呼叫、瀏覽器、build 或 bundle。此修改不代表原連線 502 已解決。前端維持引用 AiSettings.min.js，需手動重新產生資產。

## AI 設定保存與供應商共用呼叫

AiEnabled 改為單一布林 checkBox，DefaultValue=false，不建立「關閉／開放」StoreSetItems。AI 專用頁原本即使用單一開關，因此不修改共用多選 checkbox 元件，也不需因本次調整重產前端資產。StoreSetDetail 仍依站台保存 true／false，沒有本站明細為關閉；只保留四個供應商選項，ID 33～36 不重新編號。已同步既有 AddWebsiteAiStoreSettings 的 Up／Down、Designer 與 snapshot，移除選項 ID 31、32 並將參數 ID 36 的型別改為 4。sandbox/ai-settings 的斷言改為 checkBox＋無選項＋預設 false，並檢查取消勾選確實保存 false；尚未執行。

若 AddWebsiteAiStoreSettings 已套用，修改原檔不會改變已存在的資料庫。需另行審查修正 Migration，將 StoreSet ID 36 的 type 更新為 4，並移除屬於該參數的選項 ID 31、32，保留 StoreSetDetail 既有 true／false 與供應商選項。因 snapshot 已同步目標狀態，後續產生的 Migration 可能為空，需人工補齊並審查 Up／Down，不可直接宣稱資料庫已修正。若需要建立後續修正 Migration，可由使用者自行執行下列指令；會新增 Migration／修改 snapshot，可能編譯及還原套件，耗時依環境而定：

~~~powershell
dotnet ef migrations add UseCheckboxForWebsiteAiEnabled --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
~~~

套用修正仍使用下方 database update 指令，由使用者確認環境、備份及內容後決定；會寫入資料庫，可能鎖定資料並耗時較長。本次未建立／執行上述命令，也未查詢或更新資料庫。

AI 設定的客戶顯示名稱統一為「系統預設 AI」，不揭露部署方式；內部 self 鍵值與路由維持。同步修改 Seed、使用者指定的新 Migration 插入文字及其 Designer／snapshot 對應標籤，未重新產生或套用 Migration。若該 Migration 已套用，修改既有檔案不會更新資料庫，需另外審查 Seed 資料更新。sandbox/ai-settings 增加預設選項顯示名稱斷言，preview-controls 人工規格要求供應商、摘要、金鑰提示、測試結果與錯誤訊息皆不顯示部署方式；本次未執行檢測或瀏覽器驗收。

SystemManagement.AiSettings 已接上本站設定的讀取、保存與測試。保留 preview-controls、preview-permissions-and-no-write 穩定 ID，內容更新為設定保存、畫布開關、權限、防偽、跨站、兩分頁版本衝突、連線測試不保存及錯誤不回退的人工驗收；未綁定 executor，不列自動通過數，尚未執行。

新增 settings-isolation → sandbox/ai-settings、provider-contracts → sandbox/ai-provider-contracts，分別驗證加密保存、遮罩、通用設定拒絕保留鍵值、金鑰保留／清除、換供應商拒用舊金鑰、預設關閉、舊版及跨站拒絕，以及三家固定目的地與格式轉換、錯誤不洩漏／不重試／不回退、過大及非 JSON 回覆。使用既有獨立 InMemory 容器、臨時 Data Protection provider 與假 HTTP handler，不連外，不寫客戶資料庫。已實作執行器與斷言但本次未執行；不能宣稱 SQL、瀏覽器、真實供應商或加密金鑰持久化驗證通過。

AI 設定依既有結構由 StoreSetSeed 定義：StoreSetGroup ID 9「AI 設定」；StoreSet ID 36～39 為 AiEnabled、AiProvider、AiModel、AiApiKey；AiEnabled 為單一 checkBox、DefaultValue=false，不建立 StoreSetItems；僅 AiProvider 使用 StoreSetItems ID 33～36，分別為系統預設 AI／OpenAI／Gemini／Claude。站台值各自寫入四筆 StoreSetDetail，只有 AiApiKey.value 加密，purpose 綁定站台及供應商。已移除 Entity 的 AiSettingsKey 常數與整包 JSON 保存，儲存不再新增群組、參數或選項；Seed 未部署完整時拒絕保存及使用，不在執行時補建。介面供應商選項改讀 StoreSetItems。版本由四筆明細的指紋計算，不新增業務參數或資料欄位。

關聯式保存仍使用執行策略內的 Serializable 交易，InMemory 不驗證 SQL 鎖定及 rollback。無本站明細預設關閉；外部金鑰不存在時走原自架 Gateway。共用 AI 呼叫流程不變。通用設定查詢可看到正常參數定義與非敏感值，但金鑰必須遮罩；通用寫入拒絕四個 AI 參數，必須經 AI 設定頁的權限、版本與金鑰處理。先前版本若已保存 __AiSettingsV1，保留原資料且不自動轉移／刪除，通用讀取仍遮罩；新功能不採用舊整包資料。

部署前需確認 ASP.NET Core Data Protection key ring 可持久化、備份及在多台 MVC 主機間共用，並限制存取。不可刪除 key ring 或任意變更應用程式隔離設定，否則既有設定可能無法解密；此時明確拒絕使用，不自動回退或清空。此階段使用框架既有 key ring 設定，未替使用者操作部署或寫入金鑰檔。前端與 API 不回傳密文或原文。外部測試是固定 JSON 回覆檢查，需使用者點擊並同意可能費用；自架測試僅健康檢查，不代表模型生成或畫布流程通過。頁面載入不做付費推論，外部設定的可呼叫狀態不是測試通過。

MVC 頁面引用 AiSettings.min.js，維護 AiSettings.js 原始碼。使用者需於 src/EtheriT.Coker.Web.MVC 手動執行 npm run create-bundles；實際流程先檢查 DevExtreme 授權，再執行 yarn && gulp buildDev，可能下載相依、修改 lock file、產生大量資產及啟動監看，耗時依環境而定。本次未執行 bundle、build、test 或資料庫操作。

本次原始碼調整清單（路徑以 Repository 根目錄為準）：

| 檔案 | 調整與目的 |
| --- | --- |
| src/EtheriT.Coker.Core/Models/StoreSet.cs | 移除先前加入的 AiSettingsKey，Entity 回復原結構。 |
| src/EtheriT.Coker.EntityFrameworkCore/Migrations/Seed/StoreSetSeed.cs | 新增 AI 群組、四個參數與四個供應商選項；不執行資料更新。 |
| src/EtheriT.Coker.Application.Shared/Common/AiStoreSettingNames.cs | 集中參數名稱與金鑰遮罩判斷；不是 Entity 欄位。 |
| src/EtheriT.Coker.Application/StoreSet/StoreSetAppService.cs | 保留正常參數定義及非敏感值，遮罩 API Key；通用寫入拒絕四個 AI 參數，避免繞過專用權限及加密處理。 |
| src/EtheriT.Coker.Web.MVC/Services/Ai/WebsiteAiSettingsService.cs | 讀取 Seed 定義與選項，分筆保存本站值、單獨加密金鑰、版本與金鑰操作驗證。 |
| src/EtheriT.Coker.Web.MVC/Services/Ai/AiClient.cs | IAiClient 共用介面、固定供應商轉換、錯誤映射、大小限制及依本站設定判斷可用性。 |
| src/EtheriT.Coker.Web.MVC/Services/Ai/CanvasAiService.cs | 改用本站設定與共用 AI 呼叫，保留原畫布解析及安全驗證。 |
| src/EtheriT.Coker.Web.MVC/Controllers/api/WebsiteAiController.cs | 安全設定讀取、專用防偽配對、儲存及不保存的草稿測試。 |
| src/EtheriT.Coker.Web.MVC/Controllers/api/CanvasAiController.cs | 移除模型呼叫失敗時污染全域自架可用性狀態的操作。 |
| src/EtheriT.Coker.Web.MVC/Program.cs | 註冊設定、共用呼叫、本站可用性、Data Protection 及禁止轉址的 HTTP client。 |
| src/EtheriT.Coker.Web.MVC/Views/SystemManagement/AiSettings.cshtml | 預覽頁改為實際設定介面，新增保留／更換／清除操作，支援儲存及測試狀態。 |
| src/EtheriT.Coker.Web.MVC/wwwroot/js/SystemManagement/AiSettings.js | 讀取／保存／測試、防偽更新、版本與站台比對、忙碌及讀取失敗控制、金鑰清除與費用提示。 |
| src/EtheriT.Coker.Web.MVC/Views/Shared/GrapesComponents/_ScriptComponents.cshtml | 畫布入口依本站開關與所選服務判斷，不再一律檢查自架服務。 |
| src/EtheriT.Coker.Web.MVC/Diagnostics/BackofficeSandboxAiChecks.cs | 新增實際隔離保存、保護與供應商轉換斷言；未執行。 |
| src/EtheriT.Coker.Web.MVC/Diagnostics/BackofficeSandboxChecks.cs | 登錄兩個新的隔離執行器與頁面綁定。 |
| src/EtheriT.Coker.Web.MVC/Diagnostics/backoffice-cases.json | 新增兩個自動案例並更新兩個既有人工規格，保留原 ID 及其他既有修改。 |
| docs/BACKOFFICE_FUNCTION_TESTS.md | 更新執行器、驗收範圍、部署與手動準備說明。 |

建議手動執行（尚未執行）：

~~~powershell
dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
~~~

此修改涉及 C# 型別、DI、EF 查詢與 Razor，需要確認編譯結果。命令可能自動還原套件並寫入 bin／obj 等產物，實際耗時依環境而定。完成資產及編譯後，再於測試環境手動驗收前述操作；首次儲存會新增本站設定資料。未執行上述命令或案例，不表示驗證已通過。

### Seed 資料更新（尚未執行）

這次沒有新增資料庫欄位，但 HasData 的新增定義仍需經專案 Migration／部署流程寫入既有資料庫；只改 Seed 原始碼或重新編譯不會插入資料。本次未建立或執行 Migration、未更新資料庫；依使用者要求，已手動同步現有 AddWebsiteAiStoreSettings、其 Designer 與 snapshot 中的 AI 定義。

建議 Migration 名稱 AddWebsiteAiStoreSettings，由使用者自行決定執行：

~~~powershell
dotnet ef migrations add AddWebsiteAiStoreSettings --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
~~~

此命令可能編譯及還原套件，會建立 Migration 並更新模型 snapshot，耗時依環境而定。請審查應僅新增 AI 群組、四個參數及四個供應商選項；其他尚未登錄的模型差異不可直接套用。

完成審查、備份及確認連線環境後，才由使用者決定：

~~~powershell
dotnet ef database update --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
~~~

此命令會寫入指定資料庫並套用所有待處理 Migration，可能鎖定資料與耗時較長。先確認沒有同 ID 的客製資料：群組 9、參數 36～39、選項 33～36；尤其先前整包版本若曾在執行時新增資料，可能占用這些 ID。不可盲目覆蓋或刪除；需另行盤點並確認資料轉移方案。舊 __AiSettingsV1 不會被本次程式自動搬移、採用或刪除；新站台設定仍預設關閉，需管理者重新確認及儲存。缺 Seed 時介面提示未部署並停止保存，不產生替代資料。

本次同步擴充 sandbox/ai-settings 的群組／選項來源、四筆獨立明細、保存不新增定義及缺 Seed 拒絕斷言，維持原案例 ID 與數量；尚未執行。瀏覽器需人工比對供應商選項、保存重開、空金鑰、密文遮罩及跨站。AiSettings.js 已修改，仍需使用者在 MVC 目錄手動 npm run create-bundles；作用、產物與耗時如前述。

## 執行範圍

MVC「系統檢測 → 後台功能測試」的開始按鈕會真正呼叫已登錄的執行器。
它不執行 dotnet test、build、restore、bundle、Migration，也不透過 HTTP 遍歷所有 GET Action。
這些開發／產物操作仍依根目錄 AGENTS.md 由使用者控制。

目前登錄 223 個自動檢測案例：160 個列表查詢／條件／排序／分頁檢查、16 個設定或統計檢查、
47 個隔離操作案例。實際適用數量依目前站台版本與啟用功能篩選，不固定為 223。
原本的 160 個較廣泛人工驗收規格保留在同一份內部清單；尚未綁定 executor 的規格不列入自動檢測畫面及通過數。
這不是宣稱原本的完整瀏覽器與外部服務驗收已全部自動化。

## 三種實際執行方式

1. 頁面基本檢查：確認 MVC 入口已註冊及 Razor View 可解析。不渲染或執行業務 Action。
2. 唯讀整合檢查：呼叫白名單中已追蹤的實際 Application Service，使用目前站台資料。
   列表限制最多兩筆，驗證 DTO 必要欄位及序列化、互斥條件的空列表、識別欄位篩選、遞增／遞減排序及 Skip / Take 分頁。
   沒有樣本或不足兩筆時，相依檢查標為未執行，不能當作通過。
   設定、元件、網站地圖、流量及營收使用各自的回應與資料條件檢查。
3. 隔離業務檢查：每個案例建立獨立 DI 容器、EF Core InMemory 資料庫、測試網站與帳號，以及獨立暫存目錄。
   呼叫實際業務服務新增、修改、刪除，再清除追蹤並重新查詢資料核對結果。
   已涵蓋商品、庫存、會員價格、批次庫存、跨站保護、庫存警示、規格、證照、文章、目錄、廣告、標籤、
   分群、會員角色、箱型、跑馬燈、版頭／頁尾／全站設定、表單批次處理／回覆、信件建構、檔案回收／還原／刪除與路徑界線。

InMemory 只用來驗證隔離資料中的業務邏輯。它不等同 SQL Server，不驗證真實資料庫的外鍵／唯一限制、交易、
定序、SQL 翻譯與所有關聯式行為；真實 SQL 查詢由唯讀整合檢查另外覆蓋。
目前也未提供完整瀏覽器點擊、所有匯入匯出、登入工作階段及金流／物流外部契約測試。
不得將頁面基本檢查或記憶體資料檢查描述成整個功能或整站驗收通過。

## 資料安全

- 唯讀查詢期間以 AsyncLocal 範圍啟用 EF SaveChanges 與 SQL Command 攔截器，阻擋資料寫入。
  允許分頁 FETCH NEXT，但仍拒絕會推進序號的 NEXT VALUE FOR。
  SQL 僅允許受檢查的 SELECT，拒絕非查詢命令與修改資料／結構的關鍵字；服務吞掉資料庫例外時仍判為失敗。
  不得因 HTTP GET、方法名稱含 Get 或交易 rollback 就認定安全。
- 訂單正常列表原有逾期訂單維護保持預設啟用；診斷專用 GetAllListForDiagnostics 省略逾期訂單維護，避免查詢順便改單。
- 隔離容器的 CokerDbContext 與型別化 DbContextOptions 都明確改用新的 InMemoryDatabaseRoot；不得使用客戶連線字串。
  共用資料模型僅掃描 FullAuditedEntity 所在領域組件，不遍歷已載入的第三方組件，以免可選套件載入失敗阻斷新模型建立。
  組態不帶入客戶設定，快取與 HttpContextAccessor 也分開；不得使用真實資料當可修改的 fixture。
- 網路 HttpClient 與背景工作在隔離容器中阻擋。已登錄的隔離案例不使用靜態 Hangfire API 或未審查的直接網路呼叫。
- 郵件經實際信封、收件人及本文建構後，在伺服器內部 DiagnosticsSandboxScope 中攔截並存於記憶體；
  這個分支在建立 SMTP client 前返回，不連線、不寄出。外部請求的 header、cookie 或參數不能開啟此範圍。
  實際郵件服務是否可投遞不包含在此項通過結果。
- 測試檔案僅在系統暫存目錄 CokerDiagnostics / 隨機 GUID 下產生，執行後清理。
  清理前比對完整目錄邊界，不能刪除其他路徑。路徑保護檢查僅解析危險路徑，不寫出界檔案。

## 按鈕、進度與結果

已移除重複的「檢測紀錄」選單、History Action／View 與前台頁連結；後台、前台圖片連結、前台功能各自在測試頁查詢背景進度與最後結果。
畫面分別顯示前後台結果。前台已改用 Playwright 的獨立瀏覽器工作階段，驗證圖片實際載入／解碼、第三方框的內容與錯誤及公開連結目的地；不再一律要求人工確認。
前台圖片連結結果獨立存於 App_Data/PublicDiagnostics，功能結果另存於 App_Data/PublicFunctionDiagnostics，不合併到後台案例數；遵守網站／帳號、功能範圍隔離與內部例外不外洩規則。
執行範圍、網路限制與第三方判斷詳見 docs/PUBLIC_FUNCTION_TESTS.md；不可把隔離 handler 測試當成實際前台測試通過。
只提供目前網站／帳號的最後儲存結果，不是每次執行的歷史列表；逐頁複測可能混合不同時間結果。
各自測試頁預設列出未通過項目，可切換全部目前適用項目並複測；全通過、未執行與無紀錄均須明確區分。
範圍或規格改變時可讀取最後更新時間，但不展示舊範圍的通過數或明細，提示重新檢測。
前後台測試頁保留平台管理者驗證、固定網站／帳號、功能範圍篩選與錯誤處理；不將 Errors 字典傳入 View。
隨頁面移除刪除 SystemDiagnostics.History 與其人工案例；最新結果讀取及網站／帳號隔離仍由 sandbox/diagnostics-history 驗證，保留既有案例 ID 及執行器。
移除入口的人工回歸併入 result-controls：檢查選單、前台頁連結與舊 History 網址不再提供紀錄頁；此回歸尚未執行。

開始按鈕以具防偽驗證的 POST 提交整份前台或後台檢測，回傳 202，不在 HTTP 請求內執行案例。
目標頁面／網址由後端依目前站台、帳號與功能範圍產生；前端只傳站台、範圍指紋與是否複測，不接受任意 URL、JavaScript 或瀏覽器操作。
工作使用現有 Hangfire 儲存與 diagnostics 專用佇列，另設一個執行緒，不占用一般業務佇列；以分散式鎖限制此檢測方法同時執行一份。
同一網站／帳號同時僅接受一份前台或後台工作；工作狀態、進度及停止要求存於 Hangfire 的專屬 hash，不新增資料表或 Migration。
每頁建立新的 DI scope，以 BackgroundOperationContext 固定網站及帳號，重新檢查平台管理者與功能範圍；權限撤銷或範圍變更中止。
頁面每五秒查詢狀態，進度變更時重新載入目前適用的結果；離開、關閉或重新整理頁面不取消工作，返回可恢復顯示。
停止透過具防偽驗證的 POST 提出要求，執行器每兩秒檢查；排隊工作可直接取消。執行中的停止須等待目前不接受 CancellationToken 的舊服務結束，已完成結果保留。
每頁取消期限三分鐘，整份工作取消期限四十五分鐘；不接受取消訊號的舊服務仍須等待其返回。前台既有瀏覽器、網路與數量上限仍適用。逾時、中斷與查詢失敗不得顯示為完成或通過。
Hangfire 自動重試設為零；網站關閉造成的 Hangfire 重新排隊可從已保存頁數繼續，執行時仍重驗範圍。失敗、刪除或遺失的工作標為中斷，不會永遠鎖住開始按鈕。
Hangfire 在 MVC 程序內執行，網站停止或 IIS 回收期間不會持續執行；仍需部署環境確保程序可持續運作。
重啟後恢復需要保留 Hangfire 儲存及結果 App_Data；兩者都不是每次執行歷史清單。同機 Hangfire 不提供與 MVC 的權限隔離，Playwright 仍在 MVC 發布內容。

預設只列未通過項目，#failed / #all 與 history.replaceState 切換不重載、不重跑檢測。
尚無完成或還原結果時只顯示「開始檢測」，隱藏複測及兩個結果篩選按鈕；即使網址帶 #all 也不顯示未執行清單。
前後台在狀態尚未確認、提交中、排隊中、執行中與等待停止時，隱藏開始／重新檢測與複測按鈕；有目前工作時顯示停止按鈕。
第一頁完成後可切換結果篩選；確認工作結束後恢復開始／重新檢測，有結果才顯示複測，沒有失敗時複測停用。
result-controls 已補上述按鈕顯示及離開返回的人工回歸情境，尚未執行瀏覽器驗收。
`SystemDiagnostics.Backoffice.result-controls` 為內部人工瀏覽器回歸規格，涵蓋無紀錄、停止、部分結果、紀錄還原及全部通過，不計入自動檢測數。
重跑前清除本次目標頁面的舊狀態，避免把前次通過誤當成本次結果。
每頁完成後將最後結果以原子檔案取代方式保存在 ContentRoot / App_Data / BackofficeDiagnostics，按網站、使用者隔離；不位於 wwwroot。
每組網站／使用者只保留一份最新紀錄，不因記憶體快取清除、24 小時經過或服務重啟而失效。
功能範圍指紋包含頁面、來源及案例執行器、步驟、預期結果與功能依賴；規格或範圍不符時不載入，下一次完成檢測會取代舊範圍紀錄。
重新編譯不再以組件識別碼直接使紀錄失效。歷史結果僅供複測參考；業務原始碼修改後仍需手動重新檢測。
重新整理會載入目前仍適用的歷史結果並標示最後更新時間；它不是本次重新執行的結果。
不寫入客戶資料庫。部署須保留 App_Data 並允許應用程式身分讀寫；多台主機需使用同一持久化儲存，否則各自保存結果。
讀寫失敗會記錄內部日誌並提示使用者，不將未存檔結果宣稱為已儲存。舊版只存在記憶體或瀏覽器頁面的結果無法追溯轉存。
`SystemDiagnostics.Backoffice.history-storage` 綁定 `sandbox/diagnostics-history`，在獨立暫存目錄驗證新實例還原、網站／帳號／範圍隔離及複測更新保留其他頁；不遞迴執行檢測 API。
`SystemDiagnostics.Backoffice.model-and-query-guards` 綁定 `sandbox/diagnostics-guards`，檢查記憶體模型、軟刪除與實際命令攔截器的分頁／寫入判斷；命令不連線也不送至資料庫。新增斷言未執行前不得宣稱通過。
「複測未通過項目」僅重跑有失敗的頁面，包含該頁所有案例，維持相依查詢與 fixture 的完整性；其他頁保留原結果。
提交前即清除本次目標頁的持久化舊結果；停止或失敗時，未完成頁保持尚未檢測，其他非重測頁保留原結果。

內部人工回歸規格（未綁定執行器，不計入自動檢測通過數）：
- `diagnostics-history-refresh`：完成檢測後重新整理，同網站同帳號應顯示原結果與時間；切換帳號、站台或不相同功能範圍不得載入該份紀錄。
- `diagnostics-history-retry`：有失敗結果時點選複測，僅重跑含失敗的功能頁，重新計算結果，其他頁結果保留；沒有失敗時按鈕停用。
- `diagnostics-history-expiry`：服務重啟後原紀錄仍可載入；範圍／規格不同時顯示尚未檢測；部署目錄不可寫時須提示未儲存，不得把空紀錄當成通過。

使用者只看易懂的項目與結果。原始碼路徑、案例 ID、Controller / Action、入口盤點、排除原因及規格保留內部。
例外僅記錄伺服器日誌，不將原始錯誤、資料內容或憑證回傳給使用者。
為避免執行環境未提供日誌輸出，檢測結果檔另外以 Errors 字典保存案例例外（含內層例外與堆疊）或失敗斷言。
此為 App_Data 中的內部維護資料，不加入 ViewModel、使用者畫面或下載 API；維護時只取需要的案例，分享前移除機敏資料。
提交複測時清除目標頁舊證據與結果，完成後以本次結果取代；其他頁證據保留。取消前未完成的頁面保持尚未檢測。
已在 history-storage 執行器加入錯誤還原、通過後清除舊錯誤及保留其他頁錯誤的斷言；登錄不表示已執行通過。

## 前台拆分回歸

新增 SystemDiagnostics.Functions，綁定 sandbox/public-functions，驗證操作證據、兩種類結果隔離與工作種類還原；既有 public-diagnostics 增加 HEAD／GET 回退。
新增功能頁人工驗收：實際輪播／版型／分類操作、嵌入、無觸發、未就緒、超限、離開返回與兩種類結果／停止隔離。均尚未執行，不宣稱通過。

## 背景工作回歸

新增 sandbox/diagnostics-background，使用記憶體 IStorageConnection 替身驗證實際工作狀態儲存器：
網站／帳號隔離、舊工作不可修改新工作、進度跨實例還原、停止要求保存、終態不可重啟、Hangfire 失敗／遺失狀態與重測範圍。
另使用獨立暫存目錄驗證前台重測只移除目標頁。未連接 SQL、啟動 Hangfire Server 或瀏覽器，不代表背景端到端驗證通過。
background-lifecycle 保留人工驗收：離開返回、跨分頁重複提交、停止、權限撤銷、功能變更及網站重啟。
新增與修改的案例均尚未執行。

## 新增、修改功能時必做

本次回歸細項：未綁標籤目錄刪除的成功回應、先建立頁尾再以實際 ID 保存 HTML/CSS、
上傳路徑的正反斜線父層跳脫與相鄰前綴目錄、訪客熱圖 1–7 星期編碼及 168 個唯一時段。
分別由既有 directory-crud、template-footer、file-path、traffic-heatmap 執行器驗證；未執行不得視為通過。

1. 閱讀 AGENTS.md，從本次變更的 View、Partial、JavaScript 追蹤直接相關 API、DTO 與 Service。
2. 盤點真實操作及成功／無效輸入／邊界／權限／跨站隔離／失敗分支。不可只新增一個選單或 HTTP 200 測試。
3. 在 Diagnostics/backoffice-cases.json 新增或更新 page / case，使用穩定唯一 ID，保留來源、步驟與預期結果。
4. 若可自動執行，必須實作白名單執行器並綁定 executor；僅填入文字步驟不算已實作。
   - 列表流程：BackofficeReadOnlyChecks，同時指定頁面、識別欄位、必要欄位及明確 Service 呼叫。
   - 設定／統計：BackofficeObjectChecks，編寫實際回應及資料條件。
   - 寫入／檔案：BackofficeSandboxChecks 與其 partial，編寫獨立 fixture、實際操作及重新查詢斷言。
   - 只許登錄固定程式操作，不能讓清單指定任意 URL、SQL、反射方法或外部命令。
5. 更新 Supports 白名單。載入清單時會拒絕未知或頁面不匹配的 executor，不能默默略過錯字。
6. 不可為了消除待建置項目，就把人工規格綁到只檢查入口的執行器；不涵蓋的範圍需保留於內部規格並明確說明。
7. Bug 修正需補能重現問題的斷言；保留未變更 ID，不因排序或標題變動重新編號。
8. 靜態核對 JSON、唯一 ID、來源路徑、executor 對應、介面簽章與 Git diff，說明未執行的驗證。

每個 page 要有 controller、action、title、module、sources、cases。每個 case 要有 id、title、steps、expected、mode。
mode 使用 review / isolated / external；executor 是已實作程式的識別，不是可以執行任意程式的腳本。
沒有執行器的較廣泛人工規格可以保留，但不出現在自動檢測清單，不計入通過。

## 站台適用範圍

NavigationProvider.BuildDiagnosticsScopeAsync 先套網站功能設定，再套版本上限，遞迴保留有效父層下的啟用功能。
平台管理者不因此取得站台方案沒有的功能；形象站不納入訂單、營收或檢貨單。
跨功能 case 的 requiredFeatures 必須全部啟用，例如 ContactUsExported、DirectoryFacet 或 OrderManagement。
登入／忘記密碼／歡迎頁是明確登錄的共用入口；其他無功能映射入口預設不納入。

入口描述資料仍與全部內部規格比對 MissingPages / StalePages，排除需記錄 reason；結果只在伺服器模型，供維護者偵錯查看。
此比對不能自動辨識既有頁面新增按鈕或規則，所以開發時仍必須維護案例與執行器。

## 資產、套件與驗證

清單以 EmbeddedResource 置入 MVC 組件，更新後需重新編譯啟動。
MVC View 引用 Backoffice.min.js，原始碼為 wwwroot/js/SystemDiagnostics/Backoffice.js；由使用者手動執行 npm run create-bundles。
該 script 先檢查授權資產，再執行 yarn 與 gulp buildDev，會產生前端資產及啟動監看，可能下載套件及更新 lock file。
不由 Codex 執行。

隔離容器使用 Microsoft.EntityFrameworkCore.InMemory 10.0.10，與本專案 EF Core 版本一致，沒有升級既有套件。
新增 PackageReference 不表示已還原或已編譯成功；還原、編譯及實際執行由使用者依 AGENTS.md 決定。

建議手動檢查：形象／購物站範圍、未授權帳號、逐頁進度、停止後狀態、重跑清除舊結果、hash 切換、
空資料／不足資料的未執行狀態、隔離 CRUD 與郵件擷取、暫存目錄清理，以及一般寄信／訂單列表既有行為。

## 前台功能擴充回歸

新增五個綁定執行器的隔離案例：購物車新增／數量／刪除與所有權、加價購資格與優惠價、結帳優惠門檻、紅利有效期限與折抵限制、付款金額／站台／物流限制。
public-functions 同步核對讀取 API 白名單、拒絕寫入型 GET、站台與數量限制及部分進度。以上案例本次未執行；不代表 SQL 或瀏覽器交易驗證通過。

本次新增 sandbox/directory-all-content（Page.Index，依賴 ProductList 與 Article）：以獨立記憶體站台驗證全商品／文章的公開條件、會員瀏覽限制、站台範圍、分頁、最大筆數、不寫搜尋紀錄與未知來源拒絕。另補前台連結與畫布來源切換人工規格。均尚未執行；不代表 SQL 翻譯或瀏覽器通過。

新增 sandbox/menu-content-cache：先建立空頁的暖選單 JSON 快取，驗證發布新增／清空內容後 menu 版本與 hasContan 自動更新，只存草稿及其他站台版本不變；使用獨立記憶體資料庫，未執行，不代表 SQL 或瀏覽器驗證通過。人工複驗需確認前台重新載入後主選單可點擊狀態更新，不需再編輯選單。

menu-content-cache 補充：版本只於有／無內容切換時更新；有轉有、空轉空與草稿重用版本。空白 body／段落／nbsp 與樣式文字不算內容，發布後清空正式及編輯 HTML/CSS；讀取不復原空殼，純圖片保留。上述新增斷言未執行。

新增 sandbox/search-keyword-codec（Page.Index）：固定 UTF-8 Base64Url 協定向量、中文／emoji／特殊字元往返、無前綴舊關鍵字原值、非法格式回退。只驗證共用 C# 編碼類別，不表示 JavaScript、IIS 或瀏覽器已驗證；尚未執行。

## 自訂搜尋後台管理

新增 sandbox/cust-search-settings，沿用 SearchManagement.CustSearch.edit ID 綁定實際隔離執行器。涵蓋商品／文章固定項目、列表預設切換、三類混合範圍、全部旗標、預設切換、軟刪除、失效／跨站參照拒絕及不修改 Directory／搜尋紀錄。測試使用獨立 InMemory；尚未執行，不表示 SQL filtered unique index、Serializable 交易、API 授權或瀏覽器已通過。
editor 與 delete 人工規格補 API 權限、防偽、快速切換、錯誤保留表單、失效選項及取消操作；不計入自動通過數。前台 GetSearchList／SearchReleInfo 尚未接此階段設定，不宣稱後台預設已於前台生效。schema 與手動更新流程見下節。

# 自訂搜尋後台設定與手動更新

## 本階段範圍

後台列表／單筆／範圍選項／新增修改／刪除改用 Search API，不再呼叫 Directory API。商品 -2、文章 -1 以唯讀虛擬項目提供，名稱、範圍、顯示及順序固定，不提供編輯或刪除；只能由列表 SetDefault 選為本站預設，首次選取時保存該站設定。舊版已保存的系統名稱等覆寫不再套用，只保留預設用途。自訂項目可混合全部／指定標籤商品、全部／指定標籤文章、全部／指定選單。

同類標籤／選單預定採 OR、多類結果合併去重；本階段只保存範圍，前台消費尚待下一階段，不宣稱已生效。預設必須顯示；清除／刪除預設後，後台讀取回退至既有站台自動選擇。有商品時優先商品，否則文章；不在讀取時寫入資料。

API 每次依目前授權站台及 CustSearch 功能權限檢查讀取／新增／修改／刪除。設定預設透過獨立 SetDefault 操作並需修改權限；AddUp 忽略傳入預設值，修改自訂項時保留原預設。POST 需防偽 Token。所有範圍 ID 必須屬本站且有效。讀取／儲存錯誤不可變成空範圍的成功；原文顯示使用文字輸出。

## 必要 schema 變更（未建立或執行 Migration）

CustSearch 新增：Description（nullable nvarchar(150)）、IsDefault（bool 預設 false）、SystemTargetId（nullable bigint）、ScopeJson（nullable nvarchar(max)）。既有三個 SearchAll 旗標保持。ScopeJson 保存 ProductTagIds、ArticleTagIds、MenuIds，不使用可清除的 JsonObjects 快取存放業務設定。

新增兩個只套有效資料的 unique filtered index：站台＋SystemTargetId（非 null），站台＋IsDefault（true）。切換預設於關聯式資料庫使用 Serializable 交易，先清除舊預設再保存新預設；InMemory 不模擬此交易，不能當成 SQL 驗證。

建議手動建立 Migration：

~~~powershell
dotnet ef migrations add CompleteCustSearchSettings --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
~~~

此命令可能編譯與還原套件，會新增 Migration／更新 snapshot，耗時依環境而定。先檢視產物，確認僅包含預期的欄位及索引；本次未產生任何 Migration。

完成審查及備份後，由使用者自行決定是否執行：

~~~powershell
dotnet ef database update --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
~~~

此命令會改變指定環境的資料庫 schema，可能需要鎖定與較長時間；不得在未確認連線環境前執行。原始碼不可先於 schema 單獨啟用，否則讀取新增欄位會失敗。

既有 CustSearch 資料保留，新欄位為空值／false；不刪改舊標籤關聯，也不推測無法區分商品／文章的舊標籤所屬範圍。舊資料若沒有完整範圍，需管理者於表單重新確認後保存；空範圍不允許保存。

## 前端資產與手動驗收

MVC 頁面仍引用 CustSearch.min.js。由使用者在 src/EtheriT.Coker.Web.MVC 執行 npm run create-bundles。實際 script 先檢查 DevExtreme 授權，再執行 yarn && gulp buildDev；可能下載相依、修改 lock file、產生大量資產並啟動監看，耗時依環境而定。未由 Codex 執行。

手動核對：兩個系統項目、混合範圍保存重開、顯示／排序、切換預設、全部旗標、失效範圍、取消／軟刪除、跨站隔離、無權限及防偽失敗。不得只以 HTTP 200 作為儲存成功。

## 下一階段前台接入

GetSearchList 需載入顯示項目、站台名稱／排序覆寫與預設。SearchReleInfo 需依自訂範圍查詢並套用公開／期間／站台／會員權限；同一解析器亦需供上下則使用。
既有正整數 1／2 有站台歷史行為、3 有舊商品搜尋相容語意；串接正數 CustSearch ID 時必須另外辨識新自訂來源，不可直接覆蓋既有路由。後台此階段不產生新的前台自訂搜尋連結，也不改動既有前台判斷。

建議手動編譯指定 MVC 專案（尚未執行）：

~~~powershell
dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
~~~

此命令可能自動還原套件並寫入 bin／obj，耗時依環境而定。完成 schema 及資產更新後，再於測試環境啟動並依功能清單驗收。

## 搜尋設定版面與共用標籤選擇回歸

列表使用單選控制直接保存預設；兩個固定項沒有編輯／刪除入口且 AddUp 後端拒絕固定 ID。表單不再包含預設欄位，縮短基本資料與三類範圍排列。商品／文章標籤共用既有 TagSelectModal 與 TagListModalInit，各欄位各自保存 tagList，讀取明細只載入已選標籤名稱，不預載全部標籤；搜尋、群組及分頁沿用共用模組。選單下拉限制高度及寬度。
原 sandbox/cust-search-settings 補 SetDefault、固定項拒絕、一般保存不可修改預設、選取名稱與不預載全部標籤斷言。editor 人工規格補單選預設失敗還原、共用標籤兩欄切換、清除／取消／確認及緊湊／窄螢幕版面；尚未執行。此次沒有新增 schema 變更，未執行 bundle／build／Migration。

精簡操作補充：儲存按鈕直接送出一次，不再顯示第二次確認；返回僅在有未保存變更時詢問。預設切換只改目標旗標，不從表單重寫名稱或範圍，另補隔離斷言。

## 搜尋預設設定 HTTP 400 回歸

SetDefault 回傳無欄位 errors 的 HTTP 400，符合防偽驗證拒絕的回應；尚未取得伺服器驗證日誌，因此不宣稱已確認唯一原因。比照 Contact 匯出流程，Search API 新增經讀取權限檢查、no-store 的 GetAntiforgeryToken；前端在新增／修改／預設／刪除 POST 前取得最新 Cookie／RequestToken 配對，更新 hidden 與 header，取得失敗就不寫入，不自動重送業務 POST。原 ValidateAntiForgeryToken 不移除。
editor 人工規格補舊頁 Token／Cookie 更新、先取 Token 再 POST、Token 失敗零寫入、直接缺 Token POST 拒絕及預設失敗還原。未執行 API、瀏覽器或資料庫寫入測試；只核對原始碼、JS 語法、JSON 與 diff。MVC 需重新編譯及手動 npm run create-bundles；資產影響與命令見前述章節。

## 商品搜尋選項依可見資料判斷

HasSearchableProductsAsync 為後台與現有前台 GetSearchList 共用條件：站台等級可用商品、本站、未刪除、Visible、未下架且永久或位於有效上架期間。沒有符合商品時不回傳固定商品項，Options.HasProducts=false，編輯區不提供新增商品範圍，後端亦拒絕設定商品預設或新增／變更商品範圍。
既有商品範圍保留，可保存未變更的範圍或明確移除，不因商品暫時下架而自動刪除。純商品自訂項在無商品時 IsAvailable=false，不可設為有效預設；混合項仍可使用文章／選單部分。有效預設回退文章，但不於讀取時重寫已存偏好；商品恢復後可重新提供。點已勾選的自動回退項同樣送出 SetDefault，使管理者能明確保存目前選擇。
原 sandbox/cust-search-settings 補無商品、不可見／下架／過期／未開始／刪除／跨站商品、有效商品恢復、最後可見商品消失、範圍保留與移除及預設回退斷言。使用隔離 fixture，尚未執行，不表示 SQL 或瀏覽器通過；editor 人工規格同步更新。未新增資料庫欄位或 Migration，未執行編譯、bundle 或資料庫操作。

搜尋設定列表顯示順序回歸：移除欄位 SortOrder／SortIndex，預設排序改由 GetAll 的載入選項提供，避免顯示多欄排序箭頭及順位 2；保留外部明確排序供原列表唯讀檢查使用。系統列的順序數字留白，自訂列顯示其 SerNO；欄名維持「排序」並加寬至 110px；數字僅作排列先後，不是前台顯示內容。editor 人工規格補橫向標題、無標記及系統列留白／自訂列順序與分頁；尚未執行瀏覽器驗證。

搜尋設定編輯版面回歸：移除編輯卡片 col-xl-10／col-xxl-9 的額外限寬，與列表及頁面內容同寬對齊；移除 small、form-control-sm、btn-sm，恢復系統標準文字與控制項尺寸，保留緊湊同列配置。editor 人工規格補寬螢幕對齊、標準字級與窄螢幕換行；未執行瀏覽器或編譯驗證。本次只改 Razor 與檢測說明，不需重產前端 bundle。

搜尋設定操作一致性：編輯標頭沿用商品頁的左側 keyboard_backspace 返回箭頭＋標題、右側儲存；保留有變更才確認返回的既有邏輯。商品／文章／選單範圍改為 col-auto 類別與全部勾選、col 選擇器，不再以 1／2／9 百分比欄寬分配短文字。標準字級與全寬維持。editor 人工規格同步更新，尚未執行瀏覽器驗證；本次只改 Razor，不需重新產生 bundle。

## 搜尋設定 SQL Server 重試策略與交易回歸

MVC Program 已啟用 EnableRetryOnFailure，但 CustSearch SetDefault／AddUp 原本直接開始手動交易，會與 SqlServerRetryingExecutionStrategy 不相容。新增共用 ExecuteAdminTransactionAsync：由 CreateExecutionStrategy.ExecuteAsync 包住完整 Serializable 交易，失敗結果不 commit，DbUpdateException 在策略外處理，使可重試的資料庫錯誤有機會重做。重做前僅清除本站 CustSearch 的已追蹤狀態，重新查詢資料。新增項目保留已配置 ID，以便提交成功但確認遺失時檢查原項目存在，避免再次插入。
原 sandbox/cust-search-settings 補四次預設反覆切換、每次只有一個本站預設斷言；尚未執行。InMemory 不驗證 SQL Server 重試或真正的 rollback。editor 另補啟用 EnableRetryOnFailure 的隔離 SQL Server 人工驗收及暫時連線失敗情境，不得用客戶資料庫寫入來自動檢測，也不把記憶體結果宣稱為 SQL 通過。此次未執行編譯、測試、Migration、bundle 或資料庫操作。

搜尋設定編輯標頭整理：列表專用預設說明於編輯時隱藏；標頭左側維持返回箭頭＋標題，右側為顯示開關與儲存。名稱與搜尋提示排第一列，描述與較窄排序排第二列，不再把顯示開關掛在描述旁。顯示開關移出 fieldset 後，custSearchSetControls 明確維持載入／儲存／無權限時的停用規則，保留原欄位 ID 與保存資料。editor 人工規格同步更新，未執行瀏覽器驗證。此次涉及 CustSearch.js，MVC 需手動 npm run create-bundles；可能下載相依、改 lock file、產生資產並啟動監看，未由 Codex 執行。

## 商品與搜尋編輯頁樣式共用

原商品灰色標頭／表單底色綁定 ProductContent／ProductForm，搜尋頁未套用。將相同規則抽至 wwwroot/css/CokerCore/editor.css，加入既有 CokerCore.min.css 輸入，兩頁以 backoffice-editor 明確套用；移除商品頁重複配色規則，仍使用既有 --color-gray-bg-dark 與全站字級／按鈕色票。搜尋表單白色內容卡沿用商品 card p-2，顯示開關改用既有 selectedItem＋visibility／visibility_off 圖示，保留欄位 ID 及權限／忙碌停用。
ProductManagement.ProductList.edit 與 SearchManagement.CustSearch.editor 人工規格補兩頁配色對照、圖示切換、窄螢幕與商品原操作回歸；共用樣式為選用，不自動改動其他功能。未執行瀏覽器、build 或 bundle，沒有新增 schema 變更。
MVC 應由使用者手動 npm run create-bundles，讓 CokerCore.min.css 與 ProductList.min.css 同步更新；既有流程先檢查授權，再執行 yarn && gulp buildDev，可能下載相依、更新 lock file、產生大量資產及啟動監看，耗時依環境而定。不得直接引用 editor.css 繞過 bundle。

## 搜尋日誌輸入與訪客識別回歸

新增 `Page.Index.search-log-validation`，綁定 `sandbox/search-log-validation`。使用獨立 InMemory 資料庫、測試簽章及實際 Token／搜尋日誌服務，驗證缺少、損壞、過期、跨站與全零 UUID Token 不落日誌；有效匿名 Token 搭配空白、undefined／null 及超長關鍵字不落日誌。有效中文、加號關鍵字保留原 Token UUID，去除前後空白，同日同目標去重，不同目標分開記錄。

人工回歸：以新訪客直接開啟搜尋網址，確認 Token 建立後有效搜尋寫入非零 UUID；模擬 Token 建立失敗或刪除 Token 後直接呼叫搜尋 API，內容仍可查詢而不新增無效日誌。既有異常資料不自動修改。上述案例及瀏覽器驗收尚未執行；隔離案例不代表 SQL 或正式環境驗證通過。

## 搜尋初始化與 Token 更新流程回歸

擴充既有 `sandbox/search-log-validation`：以實際 Token 服務驗證匿名有效 Token 重用、過期 Access Token 透過 RefreshToken 更新、匿名 UUID 保留、舊 RefreshToken 不被誤作廢及更新後日誌 UUID 一致；簽入基礎設施以隔離替身處理，不驗證真實 Cookie 驗證管線。未增加自動案例數。

擴充 `Page.Index.search-keyword-links` 人工瀏覽器驗收：慢網路首次進站多目錄共用初始化；搜尋 API／上下則等待 Token；到期前更新；Token 失敗不送搜尋且可重試；缺少輸入、空白、undefined／null 在前台阻擋；動態關鍵字屬性及 jQuery 快取同步。對應來源為前台 site.js、coker.api.token.js、coker.core.js、coker.api.directory.js、coker.feature.search.js、Search.js 及 Directory boot.js。瀏覽器規格仍未綁定自動執行器，不計自動通過數。上述執行器與人工情境均未執行。


## 文章列表大型內容回歸

ArticleAppService.GetAllList 不再投影正式／草稿 Html、SaveHtml、Css、SaveCss；列表只載入既有中繼欄位，內文仍由編輯／畫布 API 取得。保留既有標籤搜尋與記憶體分頁邏輯，因此尚未解決大量文章中繼資料全量載入的擴充性問題；不能據此宣稱正式站空白畫面唯一原因或 SQL 耗時已驗證。

沿用 ContentManagement.Article.sandbox-article-crud 與 sandbox/article-crud，新增獨立 InMemory 大型內容斷言：兩篇文章每個內文／樣式欄位各 256 KiB，另加其他站台文章；分兩頁查詢確認總筆數、順序、站台與軟刪除隔離，回應內文／樣式為空且單筆序列化小於 8 KiB，原始內容保持完整。不增加自動通過數。

人工驗收：以原異常站台資料於測試環境開啟文章管理，核對列表請求狀態、等待時間與回應大小；測試標籤／標題搜尋、排序、分頁、開啟文章與畫布後正式／草稿內容及樣式完整。若仍空白，需保存失敗請求的完整 URL、HTTP 狀態、回應與對應伺服器日誌，再判斷其他初始化請求或例外。DevTools 快取遭逐出訊息本身不等於 API 回應失敗。

本次僅靜態檢查與 Git diff，未執行編譯、隔離檢測、瀏覽器或 SQL 驗證，未連正式站、未修改資料庫。沒有前端資產變更，不需 bundle。使用者可手動執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" 確認 C# 編譯；可能還原相依並寫入 bin/obj，耗時依環境且可能較長，本次未執行。


## 文章內嵌圖片在儲存與匯入時強制轉存

文章 SaveContenInternal 在確認目前站台、有效文章及既有編輯權限後，透過 IFileUploadAppService.NormalizeInlineImageSourcesAsync 解析 HTML 的 src。data:image 的 PNG／JPEG／GIF／WebP／BMP 支援 Base64 及百分比原始位元組編碼，確認檔頭、宣告 MIME 及圖片尺寸後，沿用現有 htmlConten 上傳與圖片縮放／轉換流程，替換成本站檔案網址；不下載一般遠端網址。相同圖片位元組以站台及內容摘要去重，同一篇重複引用、重試與再保存共用已存在的本站圖檔，缺實體檔時重建。新方法不新增公開 API。

限制：單張 10 MiB、單次不同圖片合計 25 MiB、最多 50 個 src、單張最多 4000 萬像素；仍受既有 HTTP 請求與上傳格式限制。內嵌 SVG 等其他格式、無效編碼、內容格式不符、blob 及含 data／blob 的 srcset 都明確拒絕，請使用上傳後的圖片網址。先驗證全部輸入，再開始建檔，避免後續無效圖片造成部分新增。實際磁碟或資料庫故障仍沿用既有上傳的錯誤／未引用檔管理，沒有新增跨檔案／SQL 交易保證。此次只處理文章 HTML src，不轉換 CSS 背景、其他功能的內文或瀏覽器暫存圖。

ImportConten 只在草稿保存成功後，從已轉存的 dto 建立正式發布內容，避免發布原始 Base64；前台依舊沿 ResolveFrontUploadPath 移除後台站台路徑。拒絕時不繼續發布。內容儲存／發布查詢明確限制本站及未刪除文章，即使系統管理者也不會先替其他站台建立圖檔。含內嵌資料或超過 1 MiB 的失敗內容不整份寫入操作日誌，只記文章 ID 與長度。

ArticleManager.js 的儲存與發布 callback 在服務拒絕或 HTTP 失敗時 reject deferred，避免一直等待；不重送寫入或自動覆蓋目前畫布。已保存的圖檔網址於重開畫布後載入，當前畫布內原始 src 不會在儲存期間被強制重載；首次貼入大型 HTML 仍可能讓瀏覽器變慢。既有文章不在讀取時自動轉存，只於下一次成功儲存／匯入處理，不執行批次修復、Migration 或資料變更命令。

新增 ContentManagement.Article.inline-images，綁定 sandbox/article-inline-images 與 BackofficeSandboxInlineImageChecks：在獨立 InMemory 及暫存上傳目錄，使用實際服務驗證 Base64／百分比 PNG 轉存、同圖去重與實體檔、草稿與正式檔案引用、一般網址／文字／CSS 保留、草稿不發布、重開畫布內容、重複儲存／匯入不增檔，以及發布路徑。以新的有效圖片放在錯誤輸入前，驗證無效編碼、偽造檔頭、內嵌 SVG、blob、內嵌 srcset、數量與單張大小超限時不建檔、不改草稿／正式內容；另驗證跨站寫入拒絕。測試不連外、不使用客戶資料庫。上述斷言尚未執行，不代表 SQL、圖片原生套件部署或瀏覽器已通過。合計大小、尺寸邊界及多種圖片格式另需手動驗收。

更新既有 Article.canvas 人工規格：使用可編輯／唯讀帳號，貼入大型或重複圖片、儲存並重開、發布後核對前台及樣式、重試檔案數不增加、無效圖片及 HTTP 失敗提示且等待結束、修正後可再次保存。唯讀／跨站不可產生圖片或改文章。這些人工規格不列自動通過數。

本次只做靜態閱讀、JavaScript 語法解析、JSON／案例 ID／executor 綁定與 Git diff 檢查，未執行編譯、測試、bundle 或正式環境操作。
使用者可於根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" 確認介面及 C# 編譯，可能還原相依、寫入 bin/obj 且耗時較長；本次未執行。
前端仍引用既有 ArticleManager.min.js；請在 src/EtheriT.Coker.Web.MVC 手動 npm run create-bundles，以套用 callback 修正。已確認 package.json 先檢查 DevExtreme 授權，再執行 yarn && gulp buildDev；可能下載相依、更新 lock file、產生大量資產及啟動監看，耗時依環境，本次不自行產生 .min.js。


## 文章更新後僅詢問本次失去引用的圖片

ArticleAppService 在儲存／匯入前，從這篇文章的草稿、正式內容、電子報、CSS 與描述等欄位收集已登錄的本站圖片 ID；成功保存並更新引用後比較新舊集合。沒有移除圖片、圖片仍用於正式內容、同篇其他欄位或其他內容時不提供回收詢問。只在有移除候選時才呼叫既有 FileReferenceScanner，檢查實際內容、綁定、同路徑及相關尺寸圖，不在每次一般保存掃描整站或列舉磁碟。沿用 FileReferenceIndexingService 的路徑解析（改為 internal 共用），不新增另一套引用判斷。

回傳資訊只有數量、確認憑證及檢查失敗旗標，不將內部案例、來源路徑或圖片 ID 顯示在使用者畫面。確認憑證由 DataProtection 保護，綁定目前使用者、站台、文章、保存後內容指紋、最多 200 個本次候選及 15 分鐘期限；日誌不保存憑證。前台共用 ArticleAppService 的新增清理相依採選用，不要求前台註冊後台檔案管理服務，前台讀取流程維持。

ArticleController 僅在目前站台版本及有效父層功能允許、使用者可編輯文章或目錄且有檔案管理刪除權限時提供確認。RecycleUnusedImages POST 需防偽，另有經相同權限檢查且 no-store 的 GetImageCleanupAntiforgeryToken；前端確認後才取最新 Token/Cookie 配對，將快照站台放在 header/query，再送一次清理，不自動重送。清理服務重新核對使用者／站台／文章／期限／內容指紋與編輯資格，重新掃描候選引用，並由既有 MoveToRecycleBinAsync 在實際搬移前再次檢查完整檔案家族引用。只回收本次已移除且仍無引用的本站圖片，不掃除整站其他閒置檔，不永久刪除。

ArticleManager 在保存成功後，有候選才顯示「文章已儲存／已儲存並發布」與圖片數量，提供「移到回收桶／保留圖片」。取消不送清理請求、不新增清理候選或搬檔；畫布內容、目前文章或站台於提示期間改變時也保留。確認期間阻擋同畫布重複儲存／發布。清理失敗明示文章已儲存，部分搬移結果不宣稱全部保留或全部成功。grapesjs-Coker6.js 的共用儲存／發布 callback 支援 handledFeedback，文章清理已提示時不再用一般成功彈窗覆蓋；其他功能仍顯示原成功提示。圖片可由既有回收桶還原；本機歷史版本不是正式引用，還原含已回收舊圖的版本前需先還原圖片。

新增 ContentManagement.Article.unused-image-cleanup，綁定 sandbox/article-image-cleanup，requiredFeatures=FileManagement。獨立 InMemory／暫存圖片與臨時保護金鑰斷言：草稿換圖但正式仍使用舊圖不提示、發布替換後才提供本次移除確認、取消不搬圖及不新增候選、偽造／錯文章／錯站台／錯使用者／逾期確認拒絕、提示後新增未建索引的共用引用仍保留、內容更新後的舊確認拒絕、重新取得確認後回收、重放不搬其他圖、保存內容不變及可還原。沒有連客戶資料庫或執行上述斷言，不代表 SQL、並行交易、HTTP 防偽管線或瀏覽器通過。

新增 unused-image-cleanup-browser 人工規格（無 executor、不列自動通過數），涵蓋沒有候選不詢問、一般成功提示一次、保留／確認、提示期間畫布／文章／站台變更、角色撤權、功能或父層停用、跨站與防偽拒絕、其他內容重新引用、HTTP／搬檔失敗、重複點擊、回收還原及其他功能原儲存提示。不自動清除本機 AI 版本，也不宣稱所有歷史圖檔都已掃描。

本次僅靜態閱讀、修改來源、檢查 JavaScript 語法、JSON／唯一 ID／來源路徑／executor 綁定及 Git diff，未執行編譯、檢測、bundle、Migration、正式環境或實際資料搬移。
建議使用者於 Repository 根目錄手動執行 dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" 確認 C# 與介面編譯；可能還原相依並產生 bin/obj，耗時依環境且可能較長。
在 src/EtheriT.Coker.Web.MVC 手動執行 npm run create-bundles，以更新 ArticleManager.min.js 與 grapesjs-Coker6.min.js。已確認現有 script 先檢查 DevExtreme 授權，再 yarn && gulp buildDev，可能下載相依、更新 lock file、產生大量資產及啟動監看，耗時依環境；本次不產生 min.js。

回收後重新插入同一張 Base64 圖片的補充：InlineImageSources 以本站與內容摘要命名的 OriginalFileName 尋找有效且有實體檔的圖檔；新建上傳使用獨立 GuidKey，避免已回收紀錄與重新建立的圖共用鍵值，讓既有引用掃描／檔案家族查詢產生重複鍵例外。保留舊版內容鍵查找以相容本階段已產生的有效圖檔。新增隔離斷言確認重新插入後使用不同識別，再移除仍可正常產生清理確認，原回收圖仍可還原；尚未執行。

去重另核對伺服器配置的「站台＋內容摘要＋上傳 ID」GuidKey 標記，不單憑可由使用者指定的 OriginalFileName。新增隔離情境以同名紀錄指向另一張圖片，確認重新插入仍建立正確圖檔，不誤用偽裝檔名；尚未執行。SaveCanvasImageAsync 的新選用參數只由內嵌圖片流程啟用，既有外站圖片匯入維持原鍵值規則。


## 圖片隔離案例編譯型別修正

修正 BackofficeSandboxArticleCleanupChecks 與 BackofficeSandboxInlineImageChecks 的 15 處 long → int 隱含指派。Article Entity.Id 為 long，但既有 ArticleSaveContenDto.Id 與 SearchIDDto.Id 為 int；呼叫 SaveConten／ImportConten／GetConten 時改用 checked((int)entity.Id)，沿用現有目錄隔離案例的做法，避免靜默截斷。不變更正式 DTO、Entity 或資料庫欄位；RecycleUnusedImages 的 long Id 維持原樣。

同步註記既有 inline-images 與 unused-image-cleanup 案例的 fixture 型別要求，保留原 ID、executor 及業務斷言，不新增自動通過數。僅靜態型別／直接引用、JSON 與 diff 檢查，未執行編譯或隔離案例，不能宣稱已編譯通過。本次不涉及前端資產，不需重新 bundle。請使用者在 Visual Studio 重新編譯 MVC；會寫入 bin/obj 並可能還原相依，耗時依環境而定。

## 2026-12-03 全站、選單、文章與商品搜尋收錄

StoreSetSeed 新增 SEO 群組的 SiteNoIndex 與勾選選項，預設 false；StoreSetDetail 沿用站台隔離保存。WebMenu／MenuItemDto 新增 NoIndex，選單表單提供禁止此頁搜尋收錄，沿用既有 toggle 與保存流程。這是搜尋收錄設定，公開網址仍可瀏覽；選單設定不連動子頁、文章、商品或外部跳轉目的網址，各語系子站各自設定。文章、商品前台服務依 !Visible 回傳 NoIndex，沿用既有下架／刪除拒絕讀取規則，不改列表或發布行為。

SearchIndexRules 集中全站值解析、工具頁及最終 noindex 規則；PageController 同步輸出 HTML robots 與 X-Robots-Tag。Sitemap 依各站全站開關篩選首頁與全部內容，選單收錄以目前資料庫狀態覆核舊快取；文章、商品維持顯示且未下架／刪除才收錄，技術證書亦受全站開關限制。RobotsController 保持 Allow，讓搜尋引擎讀到 noindex；禁止收錄不等於存取保護或立即移除既有搜尋結果。

新增 SystemManagement.SEO.search-indexing、ContentManagement.Article.search-indexing、ProductManagement.ProductList.search-indexing，分別綁 sandbox/search-indexing、sandbox/article-indexing、sandbox/product-indexing，實作 BackofficeSandboxSearchIndexChecks。使用既有獨立 InMemory／暫存目錄，驗證設定預設／保存／取消、選單保存重開／站台隔離、舊快取排除、主子站 sitemap 隔離、工具頁與全站優先，以及文章／商品顯示、隱藏、下架、跨站與 sitemap 同步。另新增 search-indexing-browser 人工規格，涵蓋唯讀／權限、首頁、子頁、別名／跳轉、實際 HTML／HTTP 標頭與 sitemap；未綁 executor 的人工規格不列使用者自動檢測或通過數。

僅完成靜態閱讀、JSON 唯一 ID／executor 綁定與 Git diff 檢查；尚未編譯、執行隔離案例、瀏覽器或 SQL 驗證。未執行 Migration、build、test 或 bundle。保留既有文件、功能清單、bundles.json 與 gulpfile.js 修改。本次只新增 Razor 控制項，沿用現有通用 JavaScript，沒有修改 JavaScript 來源或生成資產，不需為本次變更重建 bundle。

請於 Repository 根目錄手動執行（確認連線指向預期測試資料庫）：

```powershell
dotnet ef migrations add AddSearchIndexControls --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
dotnet ef database update AddSearchIndexControls --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
```

第一條編譯／可能還原相依，產生 Migration、Designer、Snapshot；請先檢查生成差異只包含預期變更，再執行第二條更新資料庫 schema 與 SEO 設定種子資料。WebMenu.NoIndex 為非 nullable bool，既有資料應以 false 相容，原 Visible 不改寫；StoreSet／storeSetItem 新增 ID 41／37，須核對資料庫沒有自行使用這些 ID。未套用前不要啟用依賴新欄位的版本。兩條指令都可能較久，耗時依相依、編譯及資料庫環境而定，本次未產生或套用。

建議在 Visual Studio 分別編譯 MVC 與 Public，可能還原相依並產生 bin/obj、耗時依環境；再由後台執行上述隔離檢測，並依人工規格在隔離測試站驗收。

本次來源檔案對照：

| 檔案 | 修改與目的 |
| --- | --- |
| src/EtheriT.Coker.EntityFrameworkCore/Migrations/Seed/StoreSetSeed.cs | 新增全站禁止收錄設定與勾選選項，供 MVC SEO 動態表單使用。 |
| src/EtheriT.Coker.Core/Models/WebMenu.cs | 新增預設 false 的 NoIndex 持久欄位，保存單頁收錄選擇。 |
| src/EtheriT.Coker.Application.Shared/Dto/WebMenu/MenuItemDto.cs | 傳遞選單 NoIndex，沿用 AutoMapper 雙向保存與讀取。 |
| src/EtheriT.Coker.Web.MVC/Views/Shared/MenuEditor/_MenuEditorForm.cshtml | 新增單頁禁止收錄開關與範圍說明，沿用既有 toggle。 |
| src/EtheriT.Coker.Application.Shared/Dto/WebMenu/GetFrontContenOutputDto.cs | 新增前台 NoIndex，供頁面統一輸出收錄指示。 |
| src/EtheriT.Coker.Application/Article/ArticleAppService.cs | 不顯示文章回傳 NoIndex，保留直接網址瀏覽。 |
| src/EtheriT.Coker.Application/Product/ProductAppService.cs | 不顯示商品回傳 NoIndex，保留直接網址瀏覽。 |
| src/EtheriT.Coker.Application/WebMenu/WebMenuApplication.cs | 選單禁止收錄或不顯示時回傳 NoIndex。 |
| src/EtheriT.Coker.Application.Shared/Common/SearchIndexRules.cs | 集中設定解析、公開資格與工具頁／最終 noindex 規則。 |
| src/EtheriT.Coker.Web.Public/Controllers/PageController.cs | 讀取本站全站設定，結合內容狀態輸出 HTML robots 與 HTTP 標頭。 |
| src/EtheriT.Coker.Application/Sitemap.cs | 篩選各站全站設定、首頁與最新選單狀態，避免與前台指示矛盾。 |
| src/EtheriT.Coker.Web.Public/Controllers/RobotsController.cs | 補註保持爬取的原因，不以 Disallow 阻止讀到 noindex。 |
| src/EtheriT.Coker.Web.MVC/Diagnostics/BackofficeSandboxSearchIndexChecks.cs | 新增全站／選單、文章、商品的隔離斷言與 sitemap 比對，尚未執行。 |
| src/EtheriT.Coker.Web.MVC/Diagnostics/BackofficeSandboxChecks.cs | 綁定三個新執行器與頁面，沿用既有站台適用範圍篩選。 |
| src/EtheriT.Coker.Web.MVC/Diagnostics/backoffice-cases.json | 登錄三個隔離案例、一個人工整合驗收，擴充既有選單人工案例並保留 ID。 |
| docs/BACKOFFICE_FUNCTION_TESTS.md | 記錄規則、檔案範圍、Migration 指令、相容性與未執行的驗證。 |

## 2026-12-03 搜尋引擎收錄獨立分區

Views/SystemManagement/SEO.cshtml 將 SiteNoIndex 顯示為頁首獨立「搜尋引擎收錄」卡片，並從原 Google 群組的呈現中排除，避免暗示只對 Google 有效及重複欄位。沿用既有 StoreSet 定義、設定鍵、checkbox 選項、同一表單及 SEOSetting.min.js 載入／保存，保留已存值；不變更資料庫群組或使用者已產生的 Migration／Snapshot，不需要新 Migration 或 bundle。

更新既有 SystemManagement.SEO.load 與 search-indexing-browser 人工規格：獨立卡片順序、Google 區無重複開關、既有 Google／CDN 欄位完整、開關勾選／取消保存重開與其他設定不受影響。保留 ID 與 executor；此為呈現調整，未新增自動案例或宣稱通過。僅靜態閱讀、JSON 與 diff 檢查；未編譯、執行檢測或瀏覽器驗收。請在隔離測試站重新載入 SEO 設定，核對分區與既有值，再手動驗證保存與取消。

## 2026-12-03 由 Seed 群組管理搜尋引擎收錄（取代前節 View 特殊分區）

修正分區來源：StoreSetSeed 新增 StoreSetGroup 10「搜尋引擎收錄」，SiteNoIndex（StoreSet ID 41、原 key 及選項不變）改隸該群組。SEO.cshtml 移除指定 key 的額外卡片與排除分支，恢復通用群組呈現。SystemManagementController.SEO 明確查詢群組 10、1、8；StoreSetGroupOutputDto 新增 Id，StoreSetAppService.getAll 依呼叫者的群組順序輸出，讓顯示順序與資料查詢一致，不在 View 特判設定項目。SearchIndexRules 宣告群組常數，Public PageController 的批次讀取包含新群組，從新群組解析 SiteNoIndex；sitemap 仍依相同 key 讀取，保存流程與 StoreSetDetail 不變。

BackofficeObjectChecks 同步 SEO 群組範圍；BackofficeSandboxSearchIndexChecks 加入群組歸屬／順序、Google 群組不含此項及新群組批次讀值斷言。backoffice-cases.json 更新原 search-indexing 及 search-indexing-browser 的步驟與預期結果，保留 ID／executor，不新增通過數。上述隔離斷言及瀏覽器驗收尚未執行；僅檢查來源、直接引用、JSON 與 Git diff。沒有修改 JavaScript 或生成資產，不需 bundle。

使用者已表示刪除原 Migration，因此本輪不新增第二支搬移 Migration；由使用者依目前完整原始碼重新產生單一 AddSearchIndexControls。Codex 不修改 Migration／Designer／Snapshot，也不執行建立或套用命令。

```powershell
dotnet ef migrations add AddSearchIndexControls --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
dotnet ef database update AddSearchIndexControls --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
```

請先檢查生成結果涵蓋 WebMenu.NoIndex、搜尋引擎收錄群組 10、SiteNoIndex 歸屬群組 10 與勾選選項；依目前 Snapshot／資料庫基準決定新增或更新資料，既有設定項目 ID／key 及站台值保持。新增群組 ID 10 須與既有自訂群組不衝突。建立命令可能編譯／還原相依並產生 Migration／Designer／Snapshot，套用命令修改資料庫 schema／種子資料，可能耗時較長且依環境而定；本輪均未執行。重新產生前，Migration 檔案與 Snapshot 基準須一致。驗收請在測試環境保存開關、重開 SEO、比對 Public HTML robots／HTTP 標頭與 sitemap，並確認 Google／CDN 既有設定保持。

## 2026-12-03 全站收錄開關與 sitemap 解耦（取代先前全站排除規則）

Sitemap.cs 移除 IStoreSetAppService 相依與 SiteNoIndex 讀取，固定依已配置的主站／子站產生網站地圖，不因全站禁止收錄排除站台或清空 sitemap。保留原有內容層級篩選：單頁 NoIndex／Visible／上下架、文章商品顯示及下架／刪除、技術證書有效期間，以及工具頁排除。Public 的全站 noindex 與 robots.txt 回應不在本次變更中改寫；RobotsController 僅修正註解，避免暗示全站開關會影響 sitemap。

BackofficeSandboxSearchIndexChecks 移除 sitemap 建構時的設定服務參數，將原本主站消失／全站清空的斷言改為比較全站啟用前、主站啟用、主子站全部啟用、主站關閉時的完整網址與 lastmod，相同內容狀態下必須完全一致。既有單頁、文章與商品自身狀態篩選的斷言仍保留。backoffice-cases.json 更新原 SystemManagement.SEO.search-indexing 與 search-indexing-browser 的步驟／預期，保留 ID 及 executor，不新增通過數。尚未執行上述隔離案例。

StoreSetSeed.cs 修正 SiteNoIndex.memo，移除「並從網站地圖移除」，明確說明 sitemap 依內容自身設定產生；不改開關 ID、key、群組或站台保存值。本次行為修正不涉及 schema 變更，無須為程式行為本身新增欄位；已套用種子資料的資料庫，說明文字不會因修改 Seed 原始碼自行更新。Codex 未修改既有 Migration／Designer／Snapshot，也未執行任何資料庫命令。

若要更新已套用種子的站台說明，建議由使用者於根目錄產生並檢查僅更新 memo 的 Migration（尚未套用的開發版本可依原流程重新產生單一 AddSearchIndexControls，須與 Snapshot 基準一致）：

```powershell
dotnet ef migrations add UpdateSearchIndexDescription --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
dotnet ef database update UpdateSearchIndexDescription --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
```

建立命令可能編譯／還原相依並產生 Migration／Designer／Snapshot；套用命令更新目標資料庫種子說明，預期不改 schema 或站台值。若生成其他變更，先檢查來源與目前基準，不直接套用。耗時依編譯、套件及資料庫環境，可能較久。本次均未執行。

修改檔案：Application/Sitemap.cs（解除全站設定相依）、Web.Public/Controllers/RobotsController.cs（註解）、EntityFrameworkCore/Migrations/Seed/StoreSetSeed.cs（設定說明）、MVC/Diagnostics/BackofficeSandboxSearchIndexChecks.cs（回歸斷言）、MVC/Diagnostics/backoffice-cases.json（案例規格）及本文件。僅靜態閱讀、直接引用、JSON／案例 ID／executor 綁定與 Git diff 檢查；未編譯、執行測試、bundle、Migration 或實際 HTTP／瀏覽器驗收。沒有 JavaScript 來源變更，不需要重新 bundle。

人工驗收：在隔離測試站記錄 sitemap 的 loc／lastmod，勾選並保存全站禁止收錄後重新讀取，確認內容未變、首頁及已公開文章／商品仍列出；關閉開關再比對。另切換單頁禁止收錄、文章／商品不顯示／下架，確認仍依原內容規則排除；檢查頁面的 noindex 仍依全站或內容設定輸出。清單登錄與靜態檢查不代表上述驗收通過。

## 2026-12-03 全站開關正式連動 robots.txt（取代先前固定 Allow 行為）

Web.Public/Controllers/RobotsController.cs 注入既有 IStoreSetAppService，依 Public WebConfig:SiteId 主站讀取 SiteNoIndex。啟用時回傳 User-agent: * 與 Disallow: /，省略 Sitemap 宣告；關閉時維持 Allow: / 與原 DefaultUrl 建立的 Sitemap 宣告。讀取設定失敗或開放時 DefaultUrl 無效回傳 503。將原 3600 秒公開快取改為 NoStore／None，避免新回應繼續快取舊開關；先前瀏覽器／代理及搜尋引擎既有快取不保證立即清除，人工驗收需強制重新整理或停用快取。

Application.Shared/Common/SearchIndexRules.cs 新增共用 RobotsContent，MVC/Diagnostics/BackofficeSandboxSearchIndexChecks.cs 在既有 sandbox/search-indexing 中依實際保存／讀回的開關值斷言完整 Allow／Disallow 文字與 Sitemap 宣告的有無。MVC/Diagnostics/backoffice-cases.json 更新同一隔離案例與人工 search-indexing-browser：GET／HEAD 回應、快取標頭、主站身分、讀取失敗／無效 URL，以及 sitemap 內容不因開關改變。保留原案例 ID／executor，未新增自動通過數。這些斷言僅共用文字產生器，不冒充實際 Controller／HTTP 驗證；尚未執行。

robots.txt 位於網域根目錄，主站 Disallow: / 涵蓋該網域所有路徑（含語系子站），不能將它描述為只影響主站路徑。子站個別的頁面 noindex 仍由既有站台設定處理。Sitemap.cs 不讀取全站開關，其內容自身篩選保持；不因停止宣告 Sitemap 而關閉 /sitemap.xml。禁止爬取不保證已收錄網址立即消失，也可能使爬蟲無法再讀到頁面 noindex。

本輪只修改上述四個原始碼／清單檔及本文件，不變更 Entity、Seed、Migration、Designer、Snapshot 或 generated assets；不需新的 Migration 或 bundle。僅來源／直接引用、JSON 唯一 ID、快取／分支與 diff 靜態檢查；未編譯、執行檢測、存取實際 HTTP 或操作資料庫。請使用者在 Visual Studio 編譯並重新啟動 Public，可能還原相依並產生 bin/obj，耗時依環境；確認已勾選並保存 Public 主站設定後，以 Ctrl+F5 重讀 /robots.txt，預期 Disallow: /。再手動取消保存，應恢復 Allow: / 與 Sitemap 宣告，同時比較 /sitemap.xml 內容不變。

## 2026-12-03 文章、商品與選單單頁收錄規則確認

本輪確認 ArticleAppService.GetFrontConten 與 ProductAppService.GetFrontConten 已依 !Visible 回傳 NoIndex，WebMenuApplication.GetFrontConten 已依 NoIndex／!Visible 回傳，PageController 透過 SearchIndexRules.PageDirective 同時指定 HTML robots 與 X-Robots-Tag，Shared/_Layout.cshtml 輸出 meta。未發現文章漏接，不另行修改已完成的正式功能。

修改 MVC/Diagnostics/BackofficeSandboxSearchIndexChecks.cs，補強實際文章、商品、選單服務回傳值到共用頁面收錄規則的斷言：隱藏／單頁禁止為 noindex, follow；文章商品恢復顯示且全站開放時取消單頁禁止；全站禁止仍覆蓋已顯示內容。保留原隱藏／上架／下架／跨站及 sitemap 斷言。MVC/Diagnostics/backoffice-cases.json 同步更新原文章、商品與 SEO 收錄案例的步驟／預期，保留 ID／executor，不新增通過數。個別內容不逐筆加入 robots.txt，robots 僅維持全站開關控制；sitemap 與全站開關保持獨立。

本輪只修改上述隔離執行器、功能清單及本文件。僅靜態閱讀、JSON／唯一 ID、直接引用及 diff 檢查，尚未執行隔離案例、編譯、HTTP 或瀏覽器驗收，不宣稱文章實際頁面已通過。沒有正式功能、資料庫或前端來源變更，不需 Migration／bundle。使用者請於測試站分別將文章與商品不顯示，確認直接網址的 meta robots 及 X-Robots-Tag 為 noindex, follow，sitemap 不列該網址；恢復顯示且全站開放後確認取消禁止、網址回到 sitemap。選單禁止收錄另做同樣確認；robots.txt 不增加個別文章／商品規則。若要執行新增隔離斷言，需由使用者在 Visual Studio 重新編譯 MVC（可能還原相依與產生 bin/obj，耗時依環境），再於對應站台適用的後台功能檢測執行。

## 2026-12-24 內嵌圖片全面另存

NormalizeInlineImagesAsync 取代 NormalizeInlineImageSourcesAsync，同時處理 HTML（src、srcset、style、style 標籤）與 CSS；文章、選單、商品、廣告、頁尾、技術證照、電子報、元件存檔皆套用。SVG 由 InlineSvg 清除程式碼與外部連結後另存；GrapesJS 空圖佔位圖改用共用的 /images/set_image.svg。新增 sandbox/canvas-inline-images；尚未編譯與執行。
