# 指定站台的短期頁面耗時觀測

預設關閉。沒有設定 `PageDiagnostics:Enabled=true` 時，不建立計時器／階段清單、不讀寫觀測檔案，也不掛 SQL 攔截器；既有頁面標記只做空觀測狀態檢查。這不是所有站台常駐的詳細效能追蹤。

## 啟用方式

先由使用者編譯並更新 Web.Public；MVC 只需在要使用新增隔離檢測時編譯。未自行編譯、啟動、部署或改正式設定。

在 PowerShell 輸出一份有效的 15 分鐘設定（只輸出文字，不修改檔案）：

```powershell
@{ PageDiagnostics = @{
  Enabled = $true
  Host = 'kaodu.coker.ezsale.tw'
  UntilUtc = [DateTimeOffset]::UtcNow.AddMinutes(15).ToString('O')
  MaxRequests = 20
}} | ConvertTo-Json
```

把輸出的 `PageDiagnostics` 區塊合併到該 Public 應用程式的設定，由使用者更新／重啟應用程式後生效。不要覆蓋其他設定。設定在 middleware 建立時讀取，修改設定後需要重啟；不要提前產生已過期的截止時間。最長一小時、最多 100 次；缺網域、時間無效、已過期或超過一小時一律不啟用。其他網域不消耗額度；多個程序各有自己的額度，重啟會重新計算額度，但不延長原截止時間。

只觀測指定網域的 GET／HEAD、無副檔名且不是 `/api` 的請求；不擷取查詢字串、Cookie、登入者、SQL 文字／參數、HTML、Base64 或例外訊息。不是以網址參數開啟，也沒有公開診斷 API。

## 如何比對

啟用後依序開啟一次 `/kaodu/Home`、兩次 `/kaodu/catalog`，比較第一次與第二次的產物重建／命中。不要大量重新整理。

每次被擷取的請求會在伺服器既有 ILogger 寫入 `Page timing` Warning，並在回應完成後追加一筆 JSON 到：

```text
<Public 應用程式根目錄>/App_Data/Diagnostics/PageTiming/page-timing-yyyyMMdd.jsonl
```

這是私有的本機診斷檔；既有 middleware 阻擋外部 `/App_Data` 存取。需要應用程式帳號可寫入，失敗會在 ILogger 留下原因型別與追蹤碼，不阻斷原本的頁面。沒有新增資料表、排程或常駐清理工作。最多每次啟用記錄 100 筆；診斷完可由維運依既有紀錄政策保管檔案，將 Enabled 改回 false 並於下一次更新重啟。

用 `traceId` 關聯紀錄與回應標頭 `X-Page-Trace`；`page` 是路由 key，可直接比對 Home／catalog，不需要先會讀 F12。`firstByteMs` 是從應用程式 middleware 到 `OnStarting`（準備送出回應標頭）的時間，近似伺服器端的 TTFB，**不包含 IIS 前置排隊、代理、TLS 或外部網路**；不是實際網路第一個 bit 的封包量測。`pipelineMs`、`responseCompletedMs` 區分應用程式返回與回應完成；後者在用戶中斷連線等情況下不保證留下。

階段按 `StartMs` 排列；`DurationMs` 為耗時，`Completed=false` 表示擷取當時仍在進行。階段可巢狀與重疊，不能把所有耗時直接相加。超過 128 個明細停止新增，`droppedStages` 表示省略數量。`Server-Timing` 另提供回應開始時最多 16 組彙總，方便需要時查看。

| 階段 | 用途 |
| --- | --- |
| controller / razor | 分開 Controller 資料準備與 View／Layout／頁首／頁尾輸出 |
| site-data / page-setup | 站台基本資料、設定與前置資料 |
| menu-read / menu-prepare / legacy-repair | 選單內容讀取、準備及舊內容修復 |
| html-sanitize / sanitize-hit / sanitize-rebuild | 清洗流程，以及狀態命中或實際重新清洗 |
| published-assets / published-files | 發布片段與圖片版本產物 |
| published-read-validate / published-lock / published-rebuild / published-write | 檔案／資源驗證、等鎖、重建及寫檔 |
| seo-description / seo-artifact | SEO 描述及其產物 |
| render-artifact / artifact-read / artifact-lock / artifact-build / artifact-write | 其他版型衍生產物讀取、等待、重建及儲存 |
| catalog-prefill | 頁中目錄預載 |
| sql-read / sql-scalar / sql-write / sql-failed | 沿用 EF 已量測的命令執行時間；每筆對照附近頁面階段，無 SQL 或參數內容 |

SQL 命令時間不等於全部資料庫耗時：連線建立、重試間隔及 reader 後續讀列／物件建立可能落在外層服務階段。沒有包到細分點的時間可先依 Controller／Razor 和明細之間的空檔定位，再追加必要標記；本輪尚未確認線上 catalog 真正慢在哪一段，也沒有以猜測調整快取、清洗或資料庫。

## 驗證範圍

修改檔案（均為原始碼／文件，沒有 generated assets）：

| 檔案 | 變更 |
| --- | --- |
| Application.Shared/Common/PageRequestTiming.cs | 請求專屬的有界階段計時與未啟用空處理 |
| Application.Shared/Common/PageTimingCapturePolicy.cs | 網域、期限、請求額度與並行限額 |
| Web.Public/Middlewares/PageTimingMiddleware.cs | 啟用判斷、回應起始、標頭與私有 JSONL |
| Web.Public/Services/PageTimingFilter.cs | Controller／Razor 分段 |
| Web.Public/Services/PageTimingSqlInterceptor.cs | 取用 EF 既有命令時間，不取 SQL 內容 |
| Web.Public/Program.cs | 掛接 middleware／filter／條件式 SQL interceptor |
| Web.Public/Controllers/PageController.cs | 站台資料、前置設定、SEO 及目錄預載標記 |
| Application/WebMenu/WebMenuApplication.cs | 選單讀取、準備與舊內容修復標記 |
| Application/Processor/HtmlSanitizeService.cs | 清洗命中／重建、發布資源標記 |
| Application/Processor/PublishedHtmlFiles.cs | 發布檔案驗證、鎖等待、重建與寫檔標記 |
| Web.Public/Services/PageArtifactStore.cs | 衍生產物讀取、鎖等待、建立與寫入標記 |
| Web.MVC/Diagnostics/BackofficeSandboxPageTimingChecks.cs | 記憶體政策與請求隔離斷言 |
| Web.MVC/Diagnostics/BackofficeSandboxChecks.cs | 檢測範圍與 executor 綁定 |
| Web.MVC/Diagnostics/backoffice-cases.json | 新增隔離與人工驗收規格，保留原案例 |
| docs/BACKOFFICE_FUNCTION_TESTS.md、此文件 | 維護紀錄、設定、限制與驗證說明 |
| .gitignore | 只增加本操作文件的例外，避免被既有 docs 忽略規則排除 |

新增 `sandbox/page-request-timing` 隔離斷言，涵蓋預設關閉、主機隔離、截止時間、額度及並行、未啟用不建立觀測狀態、請求隔離、階段完成及 128 筆上限。尚未執行。

另須人工驗收：關閉／異網域無標頭與檔案；指定站台 Header／JSONL 追蹤碼對應；SQL 有／無命令兩種情境；首次與重訪；到期、用完額度、錯誤回應、唯讀目錄與連線中斷。未經驗收不宣稱 SQL／瀏覽器或正式環境通過。

建議使用者在根目錄手動執行：

```powershell
dotnet build src/EtheriT.Coker.Web.Public/EtheriT.Coker.Web.Public.csproj
dotnet build src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj
```

會編譯相依專案，可能自動還原套件及寫入 bin／obj，耗時依環境，可能較久。本次沒有執行。此次觀測沒有前端來源或資料庫 schema 變更，不需 bundle 或 Migration。
