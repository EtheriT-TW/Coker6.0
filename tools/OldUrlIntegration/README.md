# 舊網址本機整合測試

在 Windows 的 Cocker 根目錄執行

```powershell
pwsh -NoProfile -File .\tools\OldUrlIntegration\Run.ps1
```

需要 PowerShell 7、SQL Server Express LocalDB（可執行 SqlLocalDB）、可編譯 .NET 10 的 SDK、.NET 10 和 ASP.NET Core 10 的參考組件與執行環境。兩個 Web 專案須已有還原好的套件。腳本以 `--no-restore` 編譯，會更新專案的 obj 中繼產物，另將編譯輸出寫到本次暫存目錄。無須開啟 Visual Studio、IIS、SQL Server 服務或修改 hosts。

## 結果

每個斷言印出 PASS 或 FAIL。HTTP 案例列出實際狀態碼、Location 和預期值。以最後的 RESULT 檢查通過與失敗數。有任何斷言失敗就以非零狀態結束，PowerShell 隨後會顯示命令失敗。若沒有 RESULT，代表流程未完成，請查看前面的建置或執行例外。

## 隔離方式

- 每次執行產生唯一的 CokerUrl_ 加 GUID，同名的 LocalDB 執行個體與暫存資料夾只供該次使用。以目前 EF 模型的 EnsureCreated 建立新資料庫，Hangfire 鎖也使用同一個測試資料庫。沒有傳入外部連線字串的參數。
- 網站、帳號、選單、商品、檔案和匯入版本均為測試資料。匯入工作直接呼叫 SiteCrawlBackgroundJob.Run。固定的 legacy.invalid HTML、圖片與附件由測試傳輸提供，不需瀏覽器驅動或 AI 金鑰。
- 前台由 Web.Public 的實際進入點啟動，只使用暫存的 Upload、HTTPS 憑證和隨機本機連接埠。測試客戶端只向 127.0.0.1 發送請求，指定 Host 並驗證本次憑證，不自動跟隨轉址，不安裝信任憑證。
- 執行完畢會停止測試主機，清除本次的 LocalDB 執行個體及暫存資料夾。請讓腳本跑完清理流程，強制結束 PowerShell 可能留下測試檔案。

## 覆蓋範圍

包含實際匯入、重匯、人工修改保留、查詢與分頁、語系與站台隔離、固定 301 與 no-cache、.coker.ezsale.tw 替代網址、靜態檔案與保留目錄、選單改名與上下架、軟刪除、清除與還原匯入、全站清除還原、取消匯入，以及重匯後還原舊版本的唯一索引衝突。

不涵蓋正式 IIS、DNS、實際外站下載、JavaScript 渲染、後台 UI、Hangfire 排程派工或 Migration 升級。測試對照網址同時使用 .php 和 .asp。舊站一律為 .asp，.php 由 ScanPathBlockMiddleware 擋下，即使有對照也應回 404。
