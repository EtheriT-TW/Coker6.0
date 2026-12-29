# MVC 與 Platform 部署設定

MVC（網站管理後台）與 Platform（客戶管理平台）共用登入 Cookie。
兩個專案的 appsettings.json 均列出 BackofficeAuthentication 欄位；
CookieDomain 與 DataProtectionKeysPath 的空字串是本機開發預設值，不是跨子網域正式部署的完整設定。
正式部署前必須在兩站的 appsettings.Production.json 或環境變數覆寫。
以下是設定片段，請合併到既有 JSON，保留其他設定，不要覆蓋整份檔案。

## MVC 正式環境範例

```json
{
  "SystemLinks": {
    "PlatformUrl": "https://platform.coker.ezsale.tw"
  },
  "BackofficeAuthentication": {
    "CookieDomain": ".coker.ezsale.tw",
    "DataProtectionKeysPath": "D:\\CokerShared\\BackofficeKeys"
  }
}
```

## Platform 正式環境範例

```json
{
  "SystemLinks": {
    "MvcUrl": "https://editor.coker.ezsale.tw"
  },
  "BackofficeAuthentication": {
    "CookieDomain": ".coker.ezsale.tw",
    "DataProtectionKeysPath": "D:\\CokerShared\\BackofficeKeys"
  }
}
```

## 新伺服器檢查清單

- 確認 ASPNETCORE_ENVIRONMENT 為 Production，且正式設定檔已部署；環境變數可能覆寫檔案設定。
- 兩站 ConnectionStrings:Default 指向同一個後台資料庫，且資料庫結構與發布版本相符。
- 將兩站 SystemLinks 改成實際網址；這些欄位只控制導覽連結，不會共享登入。
- 兩站 CookieDomain 使用相同、受信任的共同父網域；localhost 開發保留空字串。
- 兩站 DataProtectionKeysPath 指向同一組金鑰檔案。範例路徑需依伺服器調整；不同主機上相同的路徑名稱不代表共享金鑰。
- 建立金鑰資料夾，授予兩站 IIS App Pool 身分必要的讀寫權限；金鑰不可放在 wwwroot，不可隨發布清除，應限制存取並安全備份。
- 從舊伺服器移轉時保留原金鑰；若更換金鑰或 Cookie 網域，既有登入可能失效，需要重新登入。
- 兩站均套用設定並重啟，不是只發布 Platform；MVC 必須發布支援共用 Cookie 與資料庫 Session 的相容版本。
- 登入帳號需有系統維護角色（Role.Type = 0），且使用者、角色及對應關係均未刪除。
- 重新登入後，確認 platform 請求攜帶 .Coker6.Back.Auth Cookie，並測試登入、跨站切換與登出。不要分享 Cookie 值或連線密碼。

## 公告圖片資料夾

Platform 上傳的公告圖片存在 `VirtualDirectory:Announcements`，MVC 後台從同一個資料夾讀取。兩站的 appsettings.Production.json 都要填同一個完整路徑：

```json
{
  "VirtualDirectory": {
    "Announcements": "D:\\CokerShared\\Announcements"
  }
}
```

- 合併到既有的 VirtualDirectory 區段，不要覆蓋 UploadRoots 等設定；不可放在發布時會清除的目錄。
- Platform 的 App Pool 身分需要讀寫權限，MVC 的需要讀取與刪除權限（資料夾要先建立）。
- 兩站不在同一台主機時，改填兩邊都能存取的共用路徑（例如 `\\主機\共用\Announcements`，JSON 內反斜線要寫兩次）。
- MVC 每天 03:45 清除沒有任何公告使用、且超過 7 天的圖片（Hangfire 工作 AnnouncementImageCleanup）。資料夾只能給使用同一個資料庫的 Platform 與 MVC 共用；測試與正式環境共用會誤刪對方的圖片。
- 內容只存相對網址 `/announcement-files/檔名`；只提供 JPG、PNG、GIF、WebP、AVIF。
- 沒有設定時網站仍可啟動，但不能上傳或顯示公告圖片，Log 會有警告。修改 appsettings 的路徑後會自動套用，不必重新啟動；既有圖片不會跟著搬，要自行複製到新資料夾。用環境變數設定時仍要重新啟動。

## Platform 網站主機與 Worker 設定

主機以 `Provisioning:Servers` 為主：每台有 Worker 的主機在 Servers 填 `HostLocation`，網站編輯頁的主機下拉選單、IIS 繫結查詢、主機監控頁都讀同一份清單。沒有 Worker 的位置（NAS封存）放 `WebsiteHosting:ArchiveLocations`。`WebsiteHosting` 另外決定各版本預設主機與預設網址尾碼；啟動時會驗證，設定錯誤 Platform 會無法啟動，錯誤訊息會寫在啟動 Log。
`appsettings.json` 已列出 HOST-28／30／31 與 LOCAL-DRYRUN，金鑰都是空字串；正式環境在 appsettings.Production.json 或環境變數補上金鑰即可。

```json
{
  "Provisioning": {
    "AgentApiKeys": {
      "HOST-28": "<每台不同的長隨機字串>",
      "HOST-30": "<每台不同的長隨機字串>",
      "HOST-31": "<每台不同的長隨機字串>"
    }
  }
}
```

### 主機 Worker 檢查清單

- Servers 的 Id、IsDnsServer、AllowedDnsZones 依實際主機調整；負責 DNS 的那台才設 IsDnsServer=true 並列出允許的 Zone。
- Servers 的 HostLocation 是資料庫 Website.HostLocation 的既有字串，不可修改；只做 DNS、不放網站的伺服器 HostLocation 填 null。
- Provisioning:Servers 是陣列，覆寫時會依索引合併：正式設定若要覆寫 Servers，順序要與 appsettings.json 相同（HOST-28、HOST-30、HOST-31、LOCAL-DRYRUN）。
- 舊的 `WebsiteHosting:HostLocations` 已停用，正式設定若還留著，Platform 會無法啟動，部署前要先刪除。
- AgentApiKeys 每台使用不同的長隨機字串，不要提交到 Git，可改用環境變數（例如 `Provisioning__AgentApiKeys__HOST-28`）。正式環境要把 LOCAL-DRYRUN 的金鑰保持空字串，它才無法通過驗證。
- 每台主機的 Worker 設定 `ProvisioningWorker:ServerId` 要等於上面的 Id，`ProvisioningWorker:ApiKey` 要等於對應的 AgentApiKeys，`PlatformBaseUrl` 指向正式 Platform 網址，並確認 `DryRun` 已改為 false。
- 要改各版本預設主機或網址尾碼時，在正式設定覆寫 WebsiteHosting:DefaultHostByLevel（key 用簡約／形象／會員／購物，value 必須是某台 Servers 的 HostLocation 或 ArchiveLocations）或 DefaultUrlSuffix（必須以 . 開頭）。
- 部署後到 Platform 的主機監控頁確認三台 Worker 都在線，再到網站編輯頁確認主機下拉選單與預設值正確。

## AccessDenied 注意事項

目前 Platform 的 LoginPath 與 AccessDeniedPath 都是 /Home/AccessDenied。
因此這個畫面可能代表未收到 Cookie、無法解密 Cookie、Session 無效，或真正沒有系統維護權限，不能只依畫面文字判定。
