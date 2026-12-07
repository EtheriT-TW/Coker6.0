# AI 共用呼叫與功能入口

## 聊天附件與顯示（2026-12-04）

新版聊天室提供左右泡泡、立即送出、IME安全Enter與Shift+Enter，OpenCC顯示繁體。圖片與文件由AssistantAttachments驗證並正規化，圖片走視覺輸入，DOCX／UTF-8文字走不可信參考文字；不存媒體庫或DB，圖片不存sessionStorage。PDF／DOC／掃描文件未支援。Parallel必須同步更新圖片契約，且DefaultModel要具vision能力；一般上下文16384／輸出2048為伺服器預設，畫布額度不變。舊Gateway缺圖片契約標頭時明確拒絕，不靜默丟棄。附件只用來聊天分析，沒有新增商品或發布工具。需使用者手動bundle、編譯兩端、重啟及實際驗收，尚未執行。


目前平台觀測頁名稱為「系統認知」，保留原Knowledge路由及AiSystemKnowledge權限鍵。頁面只呈現功能知識與能力限制，不再重複顯示跨站語氣表單；本站語氣由AI設定管理，個人覆蓋由我的AI偏好管理。此呈現調整保留既有偏好資料、解析及API相容性。


## 共用助理新起點：系統用途與三層記憶（2026-12-04）

SystemAiKnowledge是人工維護的系統用途與功能資料關係，與舊畫布class快取分開，不需模型訓練；新聊天室將授權選單與目前頁面背景、本站公開基本資料、三層表達偏好組成固定規則及參考JSON，同時支援本機與外部供應商。沒有詳細規則或執行工具時明示限制，不因測試清單存在就宣稱可執行。來源維護路徑不傳給模型。

平台專用Knowledge頁及SystemPreference讀寫檢查IsPlatformAdministrator；跨站共用偏好保存於Kind=0 assistant/system-style。本站設定保留Kind=1 conversation-style，個人偏好以Kind=2 assistant/personal-style限定本站本人；個人、本站（可inherit）、系統優先序不改變開關與權限。資料沿用既有記憶表，無新Migration；站台頁改名本站AI記憶，不維護店家基本資料；舊canvas資料不納入新頁／新聊天室。個人API依AiPersonal檢視／編輯權、防偽與並行Token檢查。

Session知識版本隔離舊對話，執行紀錄新增KnowledgeVersion／CurrentFeature，缺版本的歷史不冒用新知識。功能知識尚為概述，商品／文章指定資料讀取、導頁、新增修改與發布工具均待接入。JS來源需使用者手動bundle及編譯驗收，尚未執行。


## 跨頁面後台助理（2026-12-04）

AI 設定已歸到獨立「AI 管理」選單，保留原 SystemManagement/AiSettings 網址及 AiSettings／AiAssistant 權限鍵。新 AiMemory、AiActivity 頁面預設未開放，需由既有權限控制明確授權；AiAssistant 留在同一群組，只有 Execute 權限、不顯示頁面。AI 父層停用會阻擋子頁與執行權；僅使用助理不會看到空的管理選單。

店家資料頁直接讀取目前網站名稱、店家名稱、語系與介紹，並顯示本站共用／本人偏好，以及僅限系統 canvas/source 元件知識的安全摘要；不回傳原始 Payload、程式本文、他站或其他操作者個人資料，不編造權重。每頁25筆，未知格式標示待確認，來源分析不代表實際執行驗證通過。第一版觀測頁唯讀，聊天偏好仍由 AI 設定修改，沒有提供任意記憶 JSON 編輯或刪除。

新聊天的執行觀測以本人 assistant/execution-log 範圍保存供應商、模型、結果、耗時、採用偏好版本與語氣，State=observation。僅限此新聊天室，沒有回補畫布／匯入歷史；不保存對話原文與金鑰，不送入模型作為記憶。保存限時2秒、失敗不丟棄有效回覆；目前未新增自動到期清理。使用既有記憶表，沒有新 schema 或 Migration。

`/api/AssistantChat` 為獨立的純文字助理入口：Style 依 AiSettings 檢視／編輯權限；Session／Chat 依目前站台 AiAssistant 執行權限及獨立的助理 Enabled 偏好。新開關不讀取原匯入／畫布 AiEnabled 的值，原流程不變。明確偏好以 IAiMemoryStore 的站台 assistant/conversation-style 保存，具版本衝突保護，沒有清空資料或新 Migration。本站供應商與金鑰仍沿用 AI 設定；本機僅在此入口使用 Parallel 已有的一般文字契約，使用其 DefaultModel，不自動切換模型，不變更下述 IWebsiteAiService 的 self=501 限制。外部沿用 IAiClient；助理對話歷史使用 OpenAI output_text 類型。

第一版沒有業務資料查詢、商品／文章／畫布寫入或導頁工具；不傳送目前頁面正文。對話僅依站台與操作者保存在當前分頁 sessionStorage，換頁保留、可清除，不自動形成長期記憶。聊天樣式不等於品牌文案樣式。新增 Razor 引用既有 bundle 流程產生的 min 檔；需由使用者自行執行 create-bundles、編譯及實際驗收，目前未執行。

功能 API 各自處理登入、功能權限、防偽、站台／資料隔離、費用或副作用確認；功能服務取得授權資料並建立提示詞，最後呼叫 `IWebsiteAiService`。不要將商品、客服或購物診斷需求送到 `/api/CanvasAi/Chat`。

```text
功能 API → 功能服務 → IWebsiteAiService → IAiClient → Claude／OpenAI／Gemini
畫布 API → CanvasAiService → CanvasAiClient → IAiClient（外部供應商）
                                         → 畫布 Gateway 契約 v2（系統預設）
```

## 後端呼叫

畫布 Gateway 原始碼在 `D:/Ai整合/Parallel`，須與 MVC 同步編譯及重啟。v2 在原 `canvas-edit` workflow 增加 `phase=plan/ui-review`、獨立 `replyLocale` 及有型別限制的來源分析／class 變更／設定交接欄位；`locale` 保持網站 HTML 語系。ui-review 只校正訊息並移除操作，不執行原修改。MVC 以 `X-Canvas-Contract-Version: 2` 拒絕舊服務的成功／422回應，避免不相容計畫被誤當一般失敗。此更新沒有開放通用 self workflow、任意命令或放寬 MVC 的授權及內容安全驗證。Parallel 的契約文件與獨立 fake-provider 執行器分別為 `CANVAS_CONTRACT.md`、`scripts/CanvasContractChecks`；尚未執行，不代表實頁通過。

在已授權的功能服務注入 `IWebsiteAiService`（namespace `EtheriT.Coker.Application.Shared.Ai`）。介面與訊息型別位於 Application.Shared，Application Service 不必引用 MVC；MVC 啟動時註冊供應商與設定實作，其他 host 若要使用亦需註冊實作：

```csharp
var result = await ai.ChatAsync(new AiChatInput(
    "你是商品資料整理助手。只根據提供的資料回答，不推測售價與庫存。",
    [new AiMessage("user", "請整理以下商品描述：...")]), cancellationToken);
if (result.Status != 200)
{
    // 交由功能 API 回傳適合該功能的錯誤，不直接保存不完整結果。
}
var text = result.Content;
```

服務依目前登入／背景作業站台讀取已保存設定與解密金鑰；呼叫端不傳站台 ID、API Key、供應商網址、HTML 或畫布範圍。背景作業必須先以既有 BackgroundOperationContext 設定經授權的站台與使用者，不能讓 AI 自行選站台。這是程式內部服務，不是公開的通用提示詞 API，也不替功能 API 授予商品、訂單或客戶資料權限。

`AiChatInput.Messages` 可包含 user／assistant 的文字歷史，最後一則須為 user。預設 `ResponseFormat.Text`，不套用 JSON、畫布 schema、語系、HTML/CSS 規則；提示詞與網站語系由功能服務自行決定。需要 JSON 時明確指定：

```csharp
var request = new AiChatInput("依提供內容產生商品草稿，不新增未知資訊。",
    [new AiMessage("user", "請從照片辨識品名、特徵，無法確認的欄位回傳 null。",
        [new AiImage("image/jpeg", validatedImageBase64)])])
{
    ResponseFormat = AiResponseFormat.JsonObject,
    MaxOutputTokens = 2000
};
var result = await ai.ChatAsync(request, cancellationToken);
```

功能服務要自行解析、驗證 JSON 與業務欄位，格式提示不是 schema／商品規則驗證。AI 回覆只作為草稿；不得以模型輸出直接執行 SQL、修改訂單、金流或其他未授權副作用。

## 輸入與能力

- 圖片只接受 inline Base64 的 PNG／JPEG／WebP；檢查 MIME、檔頭與大小，不抓取任意 URL、不接受 SVG 或檔案路徑。功能入口仍需進行上傳與圖片完整性驗證，不可把檔頭檢查當成完整解碼驗證。
- 最多 32 則訊息、系統提示 32000 字元、每則 64000 字元、總文字 128000 字元；最多 4 張圖片、每張 4 MiB、總計 8 MiB；輸出上限 1～16000 tokens。純文字序列化請求仍受 250000 bytes 限制，含圖片為 12 MiB；回應上限 256 KiB。超限明確拒絕，不截斷對話或丟棄圖片。
- 輸入格式支援不代表所選模型具備視覺或 JSON 能力，需選用相容模型並完成實際驗收。回覆只接受完整文字結果；工具呼叫、串流、檢索／知識庫、音訊與影片尚未實作。
- 通用文字／圖片目前支援三家外部供應商。系統預設 Gateway 的 Repository 外服務只有已知 `canvas-edit` 契約，透過 CanvasAiClient 保留；其他通用任務使用系統預設回傳 501、零模型呼叫，不自動套畫布提示詞或偷偷改用其他供應商。待 Gateway 提供並驗證通用契約後再接入。
- `IAiClient` 是較低層的供應商轉換介面，需明確傳入後端設定；一般功能優先使用 `IWebsiteAiService` 以避免遺漏站台最新設定、開關與逾時處理。不記錄提示詞、圖片、金鑰或原始供應商錯誤本文。

## 既有畫布相容與驗證

`/api/CanvasAi/Chat`、前端請求、CanvasAiService 的提示詞、語系、選取範圍、HTML/CSS 安全與結果驗證維持；外部供應商由 CanvasAiClient 指定 JSON，系統預設保留 workflow／locale／originalHtml、已知錯誤映射及 X-Canvas-Model-Calls。設定頁 Test 使用共用 JSON 請求但仍是固定測試，不依賴任何畫布輸入。

此次不新增資料庫或前端資產變更，不需 Migration 或 bundle。尚未執行編譯、隔離案例或真實供應商驗證。建議使用者手動：

```powershell
dotnet build "src/EtheriT.Coker.Web.MVC/EtheriT.Coker.Web.MVC.csproj"
```

編譯可能還原套件並更新 bin/obj，時間依環境。接著在測試環境驗收原畫布三種範圍、連線測試、各供應商純文字／圖片、JSON、關閉 AI、權限與跨站拒絕。圖片產品草稿、購物診斷與客服目前只有可共用的底層能力，尚未建立其功能 API 或 UI。
## 畫布本機模型上下文容量（2026-11-24）

Parallel的Ollama設定新增`CanvasContextLength`（32768）及`CanvasMaxOutputTokens`（8192）。畫布plan／ui-review由伺服器設定明確傳入`options.num_ctx`／`num_predict`，一般聊天保留既有預設；外部HTTP不能指定這兩個內部額度。上下文允許8192–131072，輸出至少1024且不超過上下文一半，仍須符合實際模型支援範圍及硬體能力。增加容量可能提高記憶體需求與推論時間。

本輪實際`GET /api/ps`顯示Qwen上下文僅4096，原程式未送上下文選項；這是觀察到的配置缺口。新紀錄只含設定容量、輸入／輸出token數與是否碰輸出上限，不能將修改程式碼視為實際模型或瀏覽器驗證通過。重新編譯／重啟Parallel後，再送畫布指令並以`api/ps`及伺服器metadata確認實際容量。隔離斷言位於Parallel的`scripts/CanvasContractChecks`，尚未執行。沒有資料庫或前端資產變更。
