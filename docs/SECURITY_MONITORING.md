## 2026-12-15 誤報排除與重複判定修訂

本節取代前節「不需新增 Migration」的結論。本輪新增 SecurityFinding.AssessmentKind（最長 30、舊資料預設空字串），由 CokerDbContext 設定預設值。正式 Lifecycle 區分 NotApplicable／Fixed／Affected／Unknown；NotApplicable 保留單一身份及事件作為去重／稽核依據，但不列入風險清單，包括「包含已關閉」與其計數。Fixed 仍保留風險歷史。不是刪除資料後下次重新新增；同一主機／CVE／產品仍使用既有 FindingKey 唯一索引。

SecurityFindingQuery 與 Index.cshtml 顯示獨立已排除數。SecurityMonitoringJob 將舊已關閉但無分類的已知不適用紀錄補分類，掃描結果分開統計排除與關閉；SaveFinding／Lifecycle 對已關閉項目收到 Unknown 不自動重開，有確定受影響或待重啟等證據時才更新同一筆。相同判定不重複加事件；原有 CVE 公告指紋防重通知保持使用。舊資料需有效主機盤點與重新掃描才能排除，離線或缺必要資訊不猜測安全。

修改檔案：Core/Models/SecurityMonitoring.cs（持久分類）、EntityFrameworkCore/EntityFrameworkCore/CokerDbContext.cs（預設值）、MVC Services/Security/SecurityFindingLifecycle.cs（判定與事件）、SecurityMonitoringJob.cs（沿用同一身份及關閉保護）、SecurityFindingQuery.cs（排除與計數）、Views/SecurityMonitoring/Index.cshtml（說明及已排除數）。BackofficeSandboxSecurityChecks.cs 沿既有 sandbox/security-monitoring 實作排除、兩種列表不可見、重掃單一 ID、同判定事件不增加、Unknown 不重開、真實再次受影響重開同 ID、Fixed 保留的獨立 InMemory 斷言；backoffice-cases.json 與 BACKOFFICE_FUNCTION_TESTS.md 同步維護。均未執行案例。

建議 Migration 名稱：ClassifySecurityFindingAssessments。由使用者在 Repository 根目錄執行，以下每條各為一行：

```powershell
dotnet ef migrations add ClassifySecurityFindingAssessments --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
dotnet ef database update ClassifySecurityFindingAssessments --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
```

或 Visual Studio 套件管理器主控台（PM>，每條完整貼上一行，不加反斜線或換行）：

```powershell
Add-Migration ClassifySecurityFindingAssessments -Project EtheriT.Coker.EntityFrameworkCore -StartupProject EtheriT.Coker.Web.MVC -Context CokerDbContext
Update-Database ClassifySecurityFindingAssessments -Project EtheriT.Coker.EntityFrameworkCore -StartupProject EtheriT.Coker.Web.MVC -Context CokerDbContext
```

建立命令可能編譯、還原套件，產生 Migration／Designer／Snapshot 與 bin／obj；套用命令會新增欄位，也可能套用前置 Migration，先核對產物及連線目標。舊資料不刪除，以空分類等待重新判斷；新程式讀取此欄位前須先套用 Migration。耗時依編譯、資料量及環境，可能較久。此次未建立或套用 Migration、未手寫產物、未執行 SQL／build／test／部署，也不需 bundle。

人工驗收：套用檢查後的 Migration 並更新 MVC，主機回報後連續掃描兩次；已排除項目從兩種風險列表消失、排除數增加，第二次不新增相同明細／事件／通知。確認真實修補歷史仍在，盤點不完整／來源不足不重新通報已排除／已修補項目；在隔離資料模擬版本退回或環境變更，有受影響證據時才重開同 ID。未宣稱已通過 SQL 或瀏覽器驗證。

# 資安監控

## 2026-12-15 已停止站台與部分盤點處理

本節補充同日誤報修訂。已定位 .30 的缺失路徑為停止站台的 /.well-known 輔助虛擬目錄；不是應用程式根目錄，也不能據此推論 Worker 沒更新。

- 新增 Application.Shared/Common/SecurityInventoryScope.cs，由 Worker 連結同一份來源。依既有 IIS 監聽 SiteBindings.State 判定 Started／Stopped，只收集 Started 站台內各 application 的 '/' 根 vdir，包含真實子應用，不收集 /.well-known／upload 等輔助 vdir。serverAutoStart 不代表即時狀態，未知站台狀態與無法解析的設定均標成範圍不完整。
- Provisioning.Worker/Monitoring/SystemMonitoringWorker.cs 將既有即時 IIS 資料傳給 SecurityInventoryCollector.cs；不新增設定，不對 IIS 執行任何狀態異動。成功盤點每小時更新，未完整時五分鐘重試。
- SecurityInventory JSON 新增 OsInventoryComplete／RuntimeInventoryComplete，無 DB schema 變更。Recorder 在新版明確證明 OS 盤點成功時可以保存部分結果，LastError 保留給整體／OS 失敗；元件警告保存在該次 Snapshot.Error。指紋包含分區完整度及警告，舊 Worker 的未知狀態仍採原保守規則。
- SecurityMonitoringJob 可以繼續用有效 OS 組建評估 Windows，但應用／Runtime 不完整的項目保持未知。只有 PackageInventoryComplete 的主機才參加 NuGet 比對與缺項結案；不能用另一台的成功查詢替部分盤點的主機結案。停止站台的套件退出本次啟用應用範圍，若日後重新啟動而再次命中，沿既有流程重新開啟。
- Index.cshtml 改顯示「最後有效回報」，分清楚舊資料與目前部分結果，缺少欄位不再一律提示需要更新 Worker。已啟用根目錄真正缺失時，實體路徑僅寫 Worker Logger，不放到使用者畫面。
- 擴充原 sandbox/security-monitoring 隔離執行器，實際呼叫共用範圍選擇、Recorder、Assess 與假 HTTP 掃描流程；涵蓋停止站台、輔助 vdir、子應用、未知即時狀態、部分結果保存與防止錯誤結案。尚未執行，也沒有宣稱真實 IIS／SQL／Windows 主機驗證通過。

本輪需更新 Worker、Platform 與 MVC，編譯指令沿下方三個專案，可能還原套件及寫入 bin／obj，耗時依環境。本輪不需新增 Migration 或重跑 bundle；前一節 ReconcileSecurityFindings 若仍未套用，仍需依其原流程處理。本次未執行 build、test、Migration、IIS 操作、部署或資料庫寫入。請人工在隔離環境確認停止站台殘留路徑不影響盤點、啟用站台根目錄失敗仍有警告、未知站台狀態不被假裝完整、OS 欄位可更新且舊套件風險不會誤關閉。

## 2026-12-15 誤報、風險關閉與 Platform 公告分離

本節為目前有效行為，取代下方第一階段原始規格中的「僅依產品範圍、不關閉歷史發現、每主機產品各發一則公告、Platform 系統管理者可看資安公告」。

- Worker 盤點新增 OsFamily、Architecture、InstallationType、RebootPending 與 PackageInventoryComplete，仍沿用原心跳，不增加 appsettings。需更新 AP 的 Worker，舊版資訊不足時保留待確認，不能假裝已修補。盤點指紋包含上述欄位，資訊改變會新增歷程。
- Windows 與 .NET 公告先比對 OS、產品發行版、架構及 Server／Server Core；Windows 不再命中 Linux／Mac OS。產品未提供明確適用條件或主機未回報必要欄位時保持未知，不以猜測判定不適用。
- 解析 MSRC 各產品的 Remediations Type=2、FixedBuild 及 KB。Windows 僅比較同一 major/minor/build 分支的組建修訂；後續累積更新可涵蓋舊修補，不以找不到舊 KB 判定有漏洞。程式沒有硬編碼任何 CVE 或 KB。
- Windows 達官方修補組建且無待重啟資訊時才關閉；待重啟保持追蹤，未回報重啟狀態保持待確認。Runtime 以同 major/minor 的已安裝、載入與應用程式內含版本核對，宣告的 framework 版本不能作為已修補證據。ASP.NET 公告優先檢查 ASP.NET Runtime；.NET Framework 缺乏可比較的檔案版本時維持待確認。
- 已存在項目經正面證據判定修補或不適用後關閉；成功且完整的 OSV 版本查詢不再列出該漏洞，或完整部署盤點已無該版本時也可關閉。來源失敗、部分查詢、離線、過期、舊 Worker 或缺少修補門檻，不因「沒有再次命中」就關閉。
- 新增 IsClosed／ClosedAtUtc／CloseReason／EvaluatedAtUtc／FixedVersions／FixKnowledgeBases／NotificationEligible，預設只列追蹤中；「包含已關閉」及「查看處理歷程」可查證據、關閉時間及重新出現。SecurityFindingEvents 保留建立、判定變化、關閉與重新開啟，不刪歷史。
- 資安提醒按 CVE 彙整跨主機與產品，保留一則目前提醒。重大修訂、受影響範圍改變或風險重新出現可產生新提醒；舊提醒保留為非發佈歷史。全部相關風險已確認關閉時停用該提醒，MVC 鈴鐺／列表／直接內容也不再顯示已關閉 CVE 的目前提醒。
- 資安提醒仍沿用 MVC 現有提醒傳遞機制與系統維護資格，但不屬於 Platform 的通用公告管理。Platform 列表、詳細 GET 與 PUT 統一使用 SystemAnnouncementVisibility.Platform；舊的 SystemAdministratorsOnly 資安資料也一律排除，系統管理者不能從一般公告管理編輯或重新發佈。
- 舊版通報不刪除、不透過本輪 SQL 清除。部署、主機回報與重新掃描後才依證據關閉既有誤報；未完整驗證的舊通報保留追蹤。沒有直接修改執行環境資料。

### 本次檔案變更

| 檔案（src 下，省略 EtheriT.Coker. 前綴） | 內容與理由 |
|---|---|
| Application.Shared/Common/SecurityInventory.cs、Provisioning.Worker/Monitoring/SecurityInventoryCollector.cs | 回報主機平台、安裝型態、架構、待重啟及盤點完整度，避免跨平台與安裝型態誤報。 |
| EntityFrameworkCore/EntityFrameworkCore/SecurityInventoryRecorder.cs | 驗證及指紋納入新增盤點資訊。 |
| Web.MVC/Services/Security/SecurityAdvisories.cs | 官方修補組建／KB 解析及適用、修補、未知、待重啟判定。 |
| Web.MVC/Services/Security/SecurityFindingLifecycle.cs | 關閉、重新開啟與判定歷程，不以失敗或缺資料當成修補。 |
| Web.MVC/Services/Security/SecurityMonitoringJob.cs | 項目重新評估、完整套件查詢後關閉、CVE 提醒彙整、舊提醒退役。 |
| Core/Models/SecurityMonitoring.cs、Core/Models/SystemAnnouncement.cs、EntityFrameworkCore/EntityFrameworkCore/CokerDbContext.cs | 關閉欄位、事件表、提醒 CVE／指紋、關聯與併發控制；Platform 通用公告範圍政策。 |
| Application/Announcement/SystemAnnouncementAppService.cs、Web.Platform/Controllers/Api/AnnouncementsController.cs | MVC 排除已結案的目前提醒；Platform 一般公告 API 全面排除資安提醒。 |
| Web.MVC/Controllers/SecurityMonitoringController.cs、Services/Security/SecurityMonitoringPage.cs、Views/SecurityMonitoring/Index.cshtml、Views/SecurityMonitoring/FindingHistory.cshtml、Middleware/AuthenticationMiddleware.cs | 追蹤中／已關閉、修補依據與處理歷程，子頁沿用系統維護權限。 |
| Web.MVC/Diagnostics/BackofficeSandboxSecurityChecks.cs、Diagnostics/backoffice-cases.json、docs/BACKOFFICE_FUNCTION_TESTS.md | 保留原案例 ID，擴充誤報與生命週期隔離斷言及內部人工規格。 |

### 使用者 Migration 與驗證

建議新增 Migration：`ReconcileSecurityFindings`。本次未建立／套用，也沒有手寫 Migration、Designer 或 Snapshot。

```powershell
dotnet ef migrations add ReconcileSecurityFindings --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
dotnet ef database update ReconcileSecurityFindings --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
```

建立命令可能編譯與還原套件，寫入 bin／obj 並產生 Migration／Designer／Snapshot；套用命令會新增歷程表、FK／索引與風險／提醒欄位，也可能套用先前待執行的 Migration。舊風險預設未關閉，舊公告的 CVE／指紋為 null，後續重新掃描才重整，不預先宣稱舊風險均已修補。需先檢查 Migration 及連線目標。時間依編譯、資料量與資料庫環境，可能較久，無法預先保證。

編譯指令沿下方三個專案；先由使用者套用經檢查的 Migration，再更新 Platform／MVC 與 AP Worker，等主機回報新欄位後重新掃描。無 JavaScript 或 generated asset 變更，不需 create-bundles。

新增隔離斷言已實作但未執行：Windows／Linux／Mac OS、Server Core、20348.6019 對 20348.5622、KB 取代覆蓋、Runtime 修補版與宣告版、待重啟／舊 Worker／缺修補資料、同 CVE 兩主機只一則目前提醒、關閉／重新開啟事件、來源失敗與未回報主機不關閉、完整 OSV 結果關閉，以及 Platform 共用政策不包含資安資料。人工另驗證 Platform GET／PUT、MVC 計數與直接內容、追蹤中／已關閉分頁、歷程拒絕與實際 Worker 待重啟。未執行 build、test、隔離案例、實際來源查詢、瀏覽器、Migration 或 SQL 寫入；不能宣稱已編譯或通過 SQL／主機驗證。

## 原始第一階段規格（上述修訂優先）

入口：MVC「系統檢測 → 資安監控紀錄」。授權沿用 `LoginUserData.isSystemUser()`，即有效的「系統維護」角色；一般站台管理者、只有平台 Administrator 的帳號都不因此取得權限。資料為全平台主機資訊，系統維護者切換站台仍查看同一批資料，不能由客戶網站功能授權擴大存取。

## 本次行為

- 沿用 Provisioning Worker 的 ServerId、驗證金鑰及 Platform 心跳，不增加 appsettings。
- Worker 啟動及每小時讀取 OS 名稱／Build、共用 .NET Runtime 安裝目錄、.NET Framework 登錄資訊、IIS 應用程式根目錄與 Worker 根目錄的 runtimeconfig／deps 清單，以及可讀取的 dotnet、w3wp 和 Worker 程序載入 CLR 版本。不讀取連線密碼，不執行安裝命令、不安裝更新。
- 已安裝、宣告使用、應用程式內含及實際載入的 Runtime 分別標示。應用程式宣告版本不等於 roll-forward 後實際版本；未運作、無權讀取或不在上述程序與目錄範圍的應用程式不能宣稱已完整盤點。未解析 npm／前端資產、任意第三方安裝程式及 SQL Server。
- Platform 經既有 Agent 驗證保存主機盤點。相同內容只更新成功回報時間；改版新增歷程；失敗保留最後成功版本並記錄失敗。DB Server 尚未部署 Agent，因此列為本階段未納入，而非低風險或安全。
- Hangfire 固定工作 `SecurityAdvisoryDaily`，UTC 18:00（台灣次日 02:00）執行；後台「立即檢查資安公告」使用同一套工作流程，不會強制刷新每台主機的盤點或安裝更新。
- MSRC 索引列出的各期 CVRF 公告首次讀取後保存，之後依公告修訂時間重抓；每次仍以目前盤點重新比對。首次建立公告快取可能較久，工作最多執行 40 分鐘，已提交的來源與發現會保留，下次可重用；未完成須顯示失敗／部分完成，不能宣稱全歷史檢查完成。來源與套件查詢均處理分頁，目的地固定，拒絕任意轉址。
- Microsoft Windows 依產品發行版、.NET 依已盤點的產品系列進行範圍比對；沒有核驗 KB、累積更新取代關係或所有漏洞成立條件，所以一律標示待確認修補狀態。NuGet 依部署 deps 清單中的套件名稱與版本向 OSV 查詢；只外送套件名稱及版本，不外送主機名稱、路徑或設定。
- 中／高／重大風險的相關項目建立「僅系統管理者」系統公告；低風險及未知等級只留紀錄，未知不等於低風險。相同主機／漏洞／產品／公告修訂不重複通知；風險或修補內容修訂時新增公告，舊來源不覆蓋較新判定。此階段通知沿用系統公告，未新增 Email 寄送。
- 未回報、超過 24 小時的版本、盤點失敗及離線主機不參與當次有效比對，檢查紀錄明示缺口。歷史漏洞不因這次未命中就自動標成已修補。
- 分散式要求鎖、SQL 唯一 ActiveKey 工作槽與 Hangfire 執行鎖防止多 AP 同時派送／執行；發現修訂使用樂觀併發控制，公告與去重標記同次提交。工作異常中止留下的槽超過一小時後，下次要求會標記失敗再派送。Hangfire 主機未執行時，畫面仍只會顯示排隊中。
- MVC 公告列表、總數、鈴鐺摘要、詳細內容及 Platform 公告讀取／修改均在後端篩選資安公告，一般功能公告保持原行為。公告回應禁止快取。既有公告已讀狀態仍沿用瀏覽器機制，沒有新增送達／已讀稽核保證。

## 原始碼變更對照

| 檔案（相對 src） | 修改原因與內容 |
|---|---|
| Application.Shared/Common/SecurityInventory.cs | 不帶執行環境相依的盤點契約；同一檔案連結到獨立 Worker，避免雙端格式漂移。 |
| Core/Models/SecurityMonitoring.cs | 新增盤點歷程、工作紀錄、漏洞發現及公告來源快取 Entity。 |
| Core/Models/SystemAnnouncement.cs | 新增預設 false 的 SystemAdministratorsOnly，既有一般公告保持公開給原授權對象。 |
| EntityFrameworkCore/EntityFrameworkCore/CokerDbContext.cs | DbSet、主機盤點唯一索引、工作槽／漏洞唯一索引及併發控制。 |
| EntityFrameworkCore/EntityFrameworkCore/SecurityInventoryRecorder.cs | 盤點驗證、指紋比對、失敗保留與歷程。 |
| Provisioning.Worker/Monitoring/SecurityInventoryCollector.cs | 唯讀本機版本盤點，每小時快取；不擷取設定密碼或任意執行網頁指令。 |
| Provisioning.Worker/Monitoring/MonitoringModels.cs、SystemMonitoringWorker.cs | 在既有監聽心跳附帶盤點。 |
| Provisioning.Worker/PlatformProvisioningClient.cs、Program.cs、EtheriT.Coker.Provisioning.Worker.csproj | 傳送盤點、註冊 collector、連結契約來源。 |
| Web.Platform/Models/Provisioning/ProvisioningDtos.cs、Controllers/Api/ProvisioningTasksController.cs | 經既有 Agent 驗證接收及保存盤點；舊 Agent 沒傳新欄位仍相容，但列為未盤點。 |
| Web.MVC/Services/Security/SecurityAdvisories.cs | MSRC／OSV 格式轉換、產品範圍與風險門檻。 |
| Web.MVC/Services/Security/SecurityMonitoringJob.cs | 集中來源查詢、工作派送、防重複、失敗紀錄及限制對象的系統公告。 |
| Web.MVC/Services/Security/SecurityMonitoringPage.cs、Controllers/SecurityMonitoringController.cs、Views/SecurityMonitoring/*.cshtml | 管理者限定的紀錄、立即檢查、分頁及主機變更歷程；全部以 Razor 編碼顯示。 |
| Application/Announcement/SystemAnnouncementAppService.cs、Web.MVC/Controllers/AnnouncementController.cs、Controllers/api/AnnouncementController.cs | 後台公告查詢統一篩選接收資格，禁止快取。 |
| Web.Platform/Controllers/Api/AnnouncementsController.cs | 同步限制 Platform 公告列表、直接內容及編輯，不能繞過客戶後台限制。 |
| Web.MVC/Startup/NavigationProvider.cs、Middleware/AuthenticationMiddleware.cs | 系統維護者的資安選單及立即檢查／歷程子路由權限映射。 |
| Web.MVC/Startup/RecurringJobInitializationService.cs、Program.cs | 固定每日工作 ID、服務與 HTTP client 註冊。 |
| Web.MVC/Diagnostics/BackofficeSandboxSecurityChecks.cs、BackofficeSandboxChecks.cs、backoffice-cases.json、EtheriT.Coker.Web.MVC.csproj | 隔離執行器、白名單、內部人工規格與來源證據打包；不代表已執行通過。 |

Repository 根目錄 `.gitignore` 另加入本說明文件的精確例外，避免被既有 `docs/*.*` 規則忽略；`docs/BACKOFFICE_FUNCTION_TESTS.md` 同步登錄本次案例與尚未執行的範圍。

表格中的專案名稱省略 `EtheriT.Coker.` 前綴。沒有更動 generated assets、套件版本、appsettings 或 Migration／Designer／ModelSnapshot。

## Schema 與使用者操作

先以目前來源產生、檢查並套用 Migration，再重新部署 Platform／MVC 與各 AP 的 Worker。以下命令在 Repository 根目錄執行；本次均未執行。

建議名稱：`AddSecurityMonitoringPhaseOne`。

```powershell
dotnet ef migrations add AddSecurityMonitoringPhaseOne --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
dotnet ef database update AddSecurityMonitoringPhaseOne --project "src/EtheriT.Coker.EntityFrameworkCore/EtheriT.Coker.EntityFrameworkCore.csproj" --startup-project "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj" --context CokerDbContext
```

建立命令可能編譯、還原套件並產生 Migration／Designer／Snapshot；套用命令會修改 DB schema，並可能套用前置尚未套用的 Migration。預期新增四張資安資料表、索引與公告限制欄位，既有公告為 false。請檢查產物是否夾帶其他尚未套用的來源變更及連線目標，再決定套用。初次來源快取與盤點會增加 DB 空間，目前沒有自動清除歷史資料。耗時依編譯、套件、既有資料及資料庫環境，無法事先確定。

編譯驗證亦由使用者操作，可於 Visual Studio 編譯三個專案，或執行：

```powershell
dotnet build src/EtheriT.Coker.Provisioning.Worker/EtheriT.Coker.Provisioning.Worker.csproj
dotnet build src/EtheriT.Coker.Web.Platform/EtheriT.Coker.Web.Platform.csproj
dotnet build src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj
```

這些命令可能還原相依並寫入 bin／obj，可能超過 30 秒；時間依環境而定。本次沒有 JavaScript 來源變更，不需要 create-bundles。

## 驗證與限制

已做：來源／直接引用／Git diff 靜態檢查，以及 JSON 與 XML 結構檢查。未執行 build、test、隔離執行器、Migration、外部漏洞查詢實測、瀏覽器、SQL 寫入、部署或 IIS 操作。

新增 `SecurityMonitoring.Index.contracts` 綁定 `sandbox/security-monitoring`：獨立 InMemory + 無網路 HttpMessageHandler，斷言盤點首次／重複／變更／失敗保留、雙主機、MSRC 巢狀產品與已知不受影響排除、OSV 精確版本、中風險門檻、公告去重及重大修訂、舊資料不覆蓋新版、HTML 編碼、公告數量與直接內容隔離、一般管理者的各端點拒絕、選單與工作索引，以及正式掃描流程的來源成功／失敗與工作結束狀態。未執行，不代表 SQL 分散式鎖或真實 Worker 已通過。

人工規格 `SecurityMonitoring.Index.browser` 不列入自動通過數。需在隔離環境驗收兩 AP 同時派送、工作中止／服務重啟、每日台灣 02:00、真實來源格式／分頁／限流、Worker 版本讀取權限、改版歷程、一般及平台帳號無資安資訊、撤權與缺防偽拒絕，以及一般公告保持可用。DB Server 與 Windows 修補安裝留至第二階段。

來源契約：[Microsoft MSRC CVRF API](https://github.com/microsoft/MSRC-Microsoft-Security-Updates-API/blob/main/docs/swagger.json)、[OSV 版本查詢](https://google.github.io/osv.dev/post-v1-query/)。來源公布的受影響範圍仍需配合環境條件核對。
# 2026-12-15 分頁及既有誤報整理修訂

本輪修改 MVC 的 SecurityMonitoringController／SecurityMonitoringPage／Index.cshtml，新增 SecurityFindingQuery：使用 pageNumber 保留舊 page 查詢相容，每頁 50 筆、校正超界、顯示連續項次與總頁數。明細是主機 × 公告產品 × 漏洞，與不同 CVE 數分開顯示；以固定 Id 排序，不因重新判定時間移動既有項目，掃描中新建／關閉仍會改變目前篩選結果。

SecurityMonitoringJob 在遠端來源查詢前，先依有效且未過期主機盤點關閉可確認不適用的既有 Microsoft 明細，不再等待所有歷史公告查詢成功。缺必要資料、主機離線或不完整元件盤點仍保留待確認；已修補仍需官方修補版本證據，不靠舊 KB 不存在推斷。預載有效主機既有明細字典，避免每筆查 DB。完成／部分完成結果列新增、關閉、重開、追蹤及未重新判定筆數；歷史保留，預設隱藏已關閉，總歷史筆數不會因關閉減少。不要以清空資料取代重判。

功能檢測清單與 BackofficeSandboxSecurityChecks 已補分頁及來源失敗仍排除平台誤報的執行器斷言，尚未執行。本輪僅需更新 MVC，不新增 schema、Migration 或前端 bundle；前輪尚未部署的 Worker／Platform 修正仍須更新。請使用者於 Visual Studio 編譯 MVC，再核對兩頁連續項次、包含已關閉與重掃結果計數。編譯可能還原套件及寫入 bin／obj，耗時依環境；本次未自行編譯、執行案例、SQL 或部署。
