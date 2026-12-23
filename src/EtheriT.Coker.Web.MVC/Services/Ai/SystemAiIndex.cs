namespace EtheriT.Coker.Web.MVC.Services.Ai;

/// <summary>主題：依使用者「想做什麼」分類，不依後台選單位置。Related 可寫成「Key|說明」，表示只有該功能的部分設定屬於此主題。</summary>
public sealed record SystemAiTopic(string Name, string Summary, IReadOnlyList<string> Primary, IReadOnlyList<string> Related);

/// <summary>常見任務：跨多個功能的複合問題，寫明涉及功能、處理順序與要先確認的事。</summary>
public sealed record SystemAiTask(string Key, string Name, IReadOnlyList<string> Features, string Steps, string Confirm);

public sealed record SystemAiSearchHit(string Kind, string Key, string Name, int Score, string Snippet);

// 分層查詢：每次對話只送最上層（主題、常見任務名稱）；knowledge.browse 展開主題，feature.explain／task.explain 取得細節，features.search 是捷徑。
public static class SystemAiIndex
{
    public const string Version = "feature-index-v3";

    public static IReadOnlyList<SystemAiTopic> Topics { get; } = Array.AsReadOnly(new SystemAiTopic[] {
        new("商品", "商品資料、規格、庫存、品牌、商品頁呈現", ["ProductList", "SpecSetting", "SaleQuantityStaging", "TechnicalCertificate"],
            ["Tag|品牌標籤、商品標籤", "StoreSet|商品頁版型、了解更多按鈕、推薦商品、價格顯示順序、幣別", "Directory|商品要出現在哪個分類列表", "ProdAddition|加價購、滿額贈"]),
        new("文章與內容", "文章、最新消息、跑馬燈", ["Article", "Marquee"], ["Directory|文章列表與文章匯入", "Tag|文章標籤"]),
        new("分類與目錄", "用標籤篩選內容的目錄、分類與再分類", ["Directory", "Tag", "DirectoryFacet"], []),
        new("網站頁面與外觀", "選單與頁面、版頭、頁尾、全站顯示、元件與樣式", ["CustomPage", "HeaderSettings", "FooterSettings", "GlobalSettings", "ComponerManager", "SettingCSS", "TypographyTheme"],
            ["WebData|網站 Logo、網站圖示、分享預設圖"]),
        new("圖片與檔案", "上傳的圖片、附件與回收桶", ["FileManagement"], ["ProductList|商品圖片與下載檔案", "Article|文章封面與附件"]),
        new("搜尋與 SEO", "搜尋引擎收錄、追蹤代碼、站內搜尋", ["SEO", "CustSearch"], ["WebData|網站名稱、META 描述、分享預設圖", "CustomPage|單頁禁止收錄", "SpecSetting|Google 商品變體屬性"]),
        new("廣告與行銷", "廣告區塊、進站廣告、浮動廣告、行銷活動（滿額折抵、滿千送百、打折、加價購、贈品）", ["CustomAd", "EnterAd", "RightSideAd", "MarketingSettings", "ProdAddition"], []),
        new("購物與結帳", "是否開放購物、結帳、發票、運費、金流、物流", ["StoreSet", "FreightSettings", "PaymentSettings", "LogisticsSettings", "LogisticsBox"], []),
        new("訂單與出貨", "訂單處理、營收、檢貨單", ["OrderList", "RevenueReport", "Report"], []),
        new("會員與紅利", "會員資料、角色、分群、紅利點數", ["MemberSet", "MemberList", "MemberType", "UserType", "BonusSettings", "BonusTransaction", "BonusRecord"], ["CustomPage|會員才能瀏覽的頁面"]),
        new("聯絡與通知", "聯絡表單、電子報、寄信設定", ["ContactUs", "ContactUsExported", "Newsletter", "Recipient", "SMTP"], ["WebData|系統寄件名稱與收發信箱"]),
        new("統計與報表", "儀表板、流量與瀏覽統計", ["Dashboard", "FlowSizesList", "RemotePage", "RemoteAll"], ["RevenueReport|營收"]),
        new("網站與帳號管理", "網站與公司基本資料、管理者、權限、操作紀錄", ["WebData", "ManagerList", "PowerCtrl", "AuditLogs", "UserData", "Theme"], []),
        new("AI 與系統", "AI 設定與紀錄、系統檢測、資安監控", ["AiSettings", "AiSystemKnowledge", "AiMemory", "AiPersonal", "AiActivity", "AiUsage", "AiImportLog",
            "BackofficeFunctionTests", "PublicResourceTests", "PublicFunctionTests", "SecurityMonitoring"], [])
    });

    public static IReadOnlyList<SystemAiTask> Tasks { get; } = Array.AsReadOnly(new SystemAiTask[] {
        new("page.insertDirectory", "在某個前台頁面放入商品或文章列表（目錄）", ["CustomPage", "Directory", "Tag"],
            "1. 依使用者說的頁面名稱或截圖，找出是哪個選單頁面。2. 列出本站現有目錄（商品、文章一起列），請使用者選一個或改為新建；新建目錄時要決定用哪些標籤篩選內容。3. 開啟該頁畫布，放入目錄元件並綁定目錄，呈現方式由版型決定。",
            "要放哪個目錄（或新建）、放在頁面哪裡。位置是猜的就先在畫布標示請使用者確認。"),
        new("menu.toArticles", "把很多個選單頁面整併成一個文章列表（目錄）", ["CustomPage", "Article", "Directory", "Tag"],
            "1. 用 menus.list 找出要整併的頁面。2. 和使用者確認列表要放在哪裡：既有頁面，或在哪個選單底下新增頁面。3. 用 menus.toArticles 產生一張確認卡：每頁複製成文章並貼上目錄標籤（可依內容加其他標籤）、建立文章目錄、放到頁面。4. 使用者看過新頁面後自己開啟。5. 另外確認要不要下架舊頁面（menus.propose），下架後舊網址會自動轉到新文章。",
            "列表放在哪裡（既有頁面或新頁面、在哪個選單底下）；舊頁面要不要下架。"),
        new("product.toDirectory", "讓商品（或文章）出現在某個分類列表", ["Directory", "Tag", "ProductList", "Article"],
            "商品與文章沒有選目錄的欄位。先看該目錄用哪些標籤篩選，再把對應標籤貼到商品或文章上；若內容有目錄的排除標籤則不會出現。",
            "要放進哪個目錄；若目錄還沒有合適標籤，要新增標籤還是沿用既有標籤。"),
        new("page.create", "新增一個頁面並放到主選單", ["CustomPage", "HeaderSettings"],
            "在自訂頁面的選單樹新增選單（主選單或某選單的子選單），填標題與路徑名稱，設定上架與是否顯示於主選單，再進入畫布編輯內容。",
            "頁面名稱、放在哪個選單底下。"),
        new("product.create", "新增商品（含規格、圖片、品牌）", ["ProductList", "SpecSetting", "Tag", "StoreSet"],
            "規格類型與規格值要先在規格設定存在；品牌是勾選「品牌」的標籤；分類靠標籤。商品頁版型、了解更多按鈕等是商店設定的全站規則。",
            "價格、庫存等事實資料必須由使用者提供，不可猜測。"),
        new("brand.set", "設定商品品牌", ["Tag", "WebData", "ProductList"],
            "代理多品牌：在標籤設定勾選品牌標籤並貼到商品。只賣自有品牌：在網站資料填預設品牌。一個商品只能有一個品牌標籤。",
            "網站是自有品牌還是代理多品牌。"),
        new("footer.edit", "修改頁尾的公司資訊或聯絡方式", ["FooterSettings", "WebData"],
            "公司名稱、地址、信箱等事實先以網站資料為準；頁尾內容在頁尾設定的畫布中修改後發布。",
            "新的公司資訊內容。"),
        new("banner.change", "更換首頁 Banner 或調整版頭", ["HeaderSettings", "WebData"],
            "Banner 在版頭設定，桌機與手機圖要分別提供；Logo 圖片在網站資料上傳。",
            "要換哪一張、桌機與手機圖片。"),
        new("article.publish", "發布最新消息或文章並顯示在某頁", ["Article", "Directory", "Tag", "CustomPage"],
            "在文章管理（或從該頁使用的文章目錄）新增文章並貼上目錄篩選用的標籤；若頁面還沒有文章列表，參考「在某個前台頁面放入目錄」。",
            "要出現在哪個頁面或目錄。"),
        new("ad.place", "在網站放廣告或活動宣傳", ["CustomAd", "EnterAd", "RightSideAd", "Marquee"],
            "頁面中的廣告區塊或輪播：自訂廣告（廣告目錄，可統計曝光與點擊）。一進站跳出：進入廣告。畫面右側固定：右側浮動廣告。一行捲動文字：跑馬燈。",
            "要用哪種形式呈現。"),
        new("seo.index", "讓網站或某一頁不要被搜尋引擎收錄", ["SEO", "CustomPage", "ProductList", "Article"],
            "全站：SEO 設定的禁止全站搜尋收錄（各語系子站分開）。單頁：自訂頁面的禁止此頁收錄。商品或文章設為不顯示也會加上不收錄。既有搜尋結果不會立即消失。",
            "是全站還是特定頁面。"),
        new("cart.toggle", "開放或關閉線上購物、購物車", ["StoreSet", "CustomPage", "PaymentSettings", "FreightSettings"],
            "購物形式在商店設定；購物車圖示還需要本站有有效的購物車選單頁；結帳另需金流與運費設定。",
            "要開放還是只展示商品。"),
        new("tracking.setup", "設定 Google Analytics、GTM 或廣告轉換追蹤", ["SEO"],
            "在 SEO 設定填 GA4（G-）、GTM（GTM-）或 Google Ads 轉換 ID（AW-，需先有 GA）。",
            "使用者提供的追蹤代碼。"),
        new("style.adjust", "調整前台某處的顏色、字體或樣式", ["SettingCSS", "CustomPage", "HeaderSettings", "FooterSettings", "GlobalSettings"],
            "先判斷是單一頁面內容（畫布）、版頭頁尾、全域顯示開關，還是全站樣式。全站 CSS 一般由工程師修改，小助手只說明或建議，不直接修改。",
            "要改的是哪一頁、哪個區塊。"),
        new("site.import", "從舊網站搬資料到新站", ["CustomPage", "Directory", "Article", "ProductList", "HeaderSettings", "FooterSettings"],
            "自訂頁面的網站爬蟲匯入：偵測舊站選單與列表，勾選後匯入成選單、文章或商品，並更新預設版頭輪播與頁尾；匯入紀錄可還原。",
            "舊站網址、要匯入哪些頁面。"),
        new("menu.productCategory", "在主選單的商品分類下新增一個子分類", ["CustomPage", "Directory", "Tag", "ProductList"],
            "常見做法：新增標籤並貼到該分類的商品，新增以此標籤篩選的商品目錄，再在自訂頁面的選單樹建立子選單頁面，於頁面放入該目錄。也可參考既有同層分類的做法照樣建立。",
            "分類名稱、放在哪個上層選單、哪些商品屬於這個分類。"),
        new("catalog.publish", "把產品型錄（PDF）放上網站供瀏覽或下載", ["FileManagement", "CustomPage", "Article", "ProductList"],
            "可以在頁面放電子書元件線上翻閱，或作為文章、商品的下載檔案。PDF 先上傳到檔案管理。",
            "要線上翻閱還是提供下載、放在哪個頁面。"),
        new("store.locations", "新增或修改門市據點、地址與地圖", ["CustomPage", "Article", "Directory", "WebData"],
            "據點較多時通常做成文章（可填經緯度）並以目錄列出；單一地址可在頁面放地圖元件。公司登記地址在網站資料。",
            "據點資料（名稱、地址、電話、營業時間）由使用者提供。"),
        new("faq.manage", "建立或修改常見問題（Q&A）", ["Article", "Directory", "Tag", "CustomPage"],
            "常見做法是每個問題一篇文章，貼上 Q&A 用的標籤，以目錄列在常見問題頁。",
            "問題與答案內容由使用者提供。"),
        new("contact.form", "聯絡表單的收件、匯出與通知信", ["ContactUs", "ContactUsExported", "WebData", "SMTP", "CustomPage"],
            "前台表單送出的資料在聯絡我們查看與回覆、可匯出；系統通知寄到網站資料的系統收發信箱，寄信需要 SMTP 設定。表單放在選單頁面的畫布裡（特殊版型、帶指令的 class），要新增或修改欄位，先找出是哪個選單頁面的畫布放了這個表單再修改。",
            "是看不到表單資料、收不到通知，還是要新增表單。"),
        new("site.language", "網站多語系或自動翻譯", ["SEO", "CustomPage", "WebData"],
            "Google 自動翻譯在 SEO 設定選擇語系（需加購）。完整的外語版本是獨立的語系子站，各自設定內容與收錄；頁面可設定是否顯示語言列。",
            "要機器翻譯還是另外經營外語網站。"),
        new("floating.contact", "在畫面側邊放 LINE、電話等快速聯絡按鈕", ["RightSideAd"],
            "使用右側浮動廣告，互動方式選連結型並填 LINE 或電話連結；最多同時顯示 4 則。",
            "要放哪些聯絡方式與連結。"),
        new("product.discontinue", "商品停產、下架或移到停產專區", ["ProductList", "Tag", "Directory"],
            "商品可設為不顯示（仍可用網址看到）或下架（前台不再提供內容）。若要保留在停產專區展示，改貼停產專區目錄使用的標籤，並從原分類目錄移除對應標籤。",
            "要完全下架，還是保留在停產專區展示。"),
        new("screen.locate", "使用者用截圖或描述指出前台某個位置要修改", ["CustomPage", "HeaderSettings", "FooterSettings", "Directory", "CustomAd"],
            "從截圖讀出選單名稱、頁面標題、麵包屑或網址找到頁面，再用該處附近文字比對畫布內容。該處若是版頭、頁尾或目錄自動產生的內容，要改到對應功能處理。",
            "猜到的頁面與位置一律先標示或列出，請使用者確認後才動作。"),
        new("order.ship", "處理訂單出貨（物流單、託運單、出貨通知）", ["OrderList", "LogisticsSettings", "Report"],
            "在訂單列表開啟訂單：綠界物流用「產生物流訂單」再列印託運單；自行寄送則手動填物流編號送出，訂單會改為已出貨並寄出貨通知信。檢貨可列印出貨明細。",
            "用綠界物流還是自行寄送；是哪一筆訂單。"),
        new("order.refund", "取消訂單或退款", ["OrderList", "PaymentSettings", "BonusRecord"],
            "在訂單列表開啟訂單，依付款方式退款或取消授權；部分付款方式需到金流平台人工退款。改成已取消後不能再改狀態，並會退回折抵紅利、收回回饋紅利。",
            "全額還是部分退款；是哪一筆訂單。"),
        new("freight.free", "設定免運或滿額免運", ["FreightSettings", "MarketingSettings"],
            "行銷活動是加價開通服務，未開通時用運費設定處理。整組免運：運費設定的計費方式選免運。滿額免運：在運費方案設定折抵低消，並把折抵後運費設為 0。",
            "要全面免運還是滿額免運、門檻多少、適用哪些運送方式。"),
        new("promo.create", "建立滿額折扣、滿千送百、打折、買幾送幾或加價購活動", ["MarketingSettings", "ProductList", "Tag"],
            "在行銷活動新增活動，選優惠類型、門檻、折抵或折數、期間與優先權；加價購／贈品要選指定商品與優惠商品並設定活動價。",
            "優惠內容與門檻、活動期間、是否可與其他優惠併用。"),
        new("bonus.gift", "發送紅利給會員（例如生日禮、補償）", ["BonusTransaction", "BonusSettings", "BonusRecord"],
            "在紅利異動選會員（可篩選當月生日），選增加、輸入點數與原因後確定；結果可在歷史紅利查詢查看。新會員迎新禮則在紅利設定。",
            "發給哪些會員、每人幾點、異動原因。"),
        new("member.close", "關閉前台註冊或只讓特定會員登入", ["MemberSet", "MemberList"],
            "會員設定關閉開放註冊後，前台不能自行註冊，只能在會員清單新增；個別會員可在會員清單改成停權或未開通。",
            "是全面關閉註冊，還是只限制個別會員。"),
        new("member.level", "依會員等級設定不同價格或身分", ["MemberType", "MemberList", "ProductList"],
            "先在會員角色管理建立等級，在會員清單替會員指定等級，再到商品設定該等級的價格。",
            "要建立哪些等級、哪些會員要升級。"),
        new("contact.reply", "查看與回覆聯絡表單", ["ContactUs", "WebData", "SMTP"],
            "在聯絡我們開啟表單、寫回覆並送出（送出後不能修改），處理完把狀態改成已完成；收不到表單通知或回覆寄不出時，檢查網站資料的收發信箱與 SMTP 設定。",
            "是哪一筆表單。"),
        new("mail.troubleshoot", "通知信或回覆信寄不出去", ["SMTP", "WebData", "OrderList"],
            "先確認寄信伺服器設定（SMTP）與網站資料的寄件信箱；訂單通知信可在訂單列表重送。",
            "是哪一種信寄不出去、從什麼時候開始。"),
        new("admin.add", "新增後台管理者並限制只能用部分功能", ["PowerCtrl", "ManagerList"],
            "在權限控制新增（或選擇）一個角色，逐一勾選要開放的功能與檢視／修改／刪除權限並儲存，再把新使用者加入這個角色；帳號狀態與基本資料在管理者名單調整。",
            "要開放哪些功能、能不能看到客戶個資（查看客戶隱私資訊）。"),
        new("audit.who", "查誰在什麼時候改了某個設定", ["AuditLogs"],
            "到操作紀錄依服務名稱、使用者或時間搜尋，查看參數與回應；小助手套用的修改服務名稱是 AiAssistant。",
            "大概的時間與是哪個功能。"),
        new("traffic.check", "看網站有多少人瀏覽、哪些頁面最熱門", ["Dashboard", "RemoteAll", "RemotePage", "FlowSizesList"],
            "儀表板有瀏覽趨勢、熱門頁面與訪客活躍時段；全站瀏覽數量看每日人數與人次，頁面瀏覽數量看各頁人數與停留時間，使用流量統計看流量。",
            "要看的期間。")
    });

    internal static (string Key, string? Note) Split(string value)
    {
        var index = value.IndexOf('|');
        return index < 0 ? (value, null) : (value[..index], value[(index + 1)..]);
    }

    internal static string FirstSentence(string text)
    {
        var index = text.IndexOf('。');
        return index < 0 ? text : text[..(index + 1)];
    }

    internal static string Clip(string text, int max) => text.Length <= max ? text : text[..max] + "…";

    /// <summary>每次對話附上的最上層索引：主題名稱、一句說明、功能數，以及常見任務名稱。固定長度，不隨功能說明增加而變大。</summary>
    public static object Build(IReadOnlyList<AssistantFeatureAccess> available)
    {
        var names = available.Select(x => x.Key).ToHashSet();
        var topics = Topics.Select(t => new { t, count = t.Primary.Count(names.Contains) + t.Related.Count(r => names.Contains(Split(r).Key)) })
            .Where(x => x.count > 0).Select(x => x.t.Name + "｜" + x.t.Summary + "｜" + x.count + " 個功能").ToList();
        var listed = Topics.SelectMany(t => t.Primary.Concat(t.Related.Select(r => Split(r).Key))).ToHashSet();
        var others = names.Count(k => !listed.Contains(k));
        if (others > 0) topics.Add("其他｜未歸類的功能｜" + others + " 個功能");
        var tasks = Tasks.Where(t => t.Features.Any(names.Contains)).Select(t => t.Key + "｜" + t.Name).ToArray();
        return new { 主題 = topics, 常見任務 = tasks };
    }

    /// <summary>展開主題：列出主題底下目前帳號可用的功能，每個功能一行「Key｜名稱｜設定項目或用途」。</summary>
    public static IReadOnlyDictionary<string, string[]> Browse(IReadOnlyList<string> topicNames, IReadOnlyList<AssistantFeatureAccess> available)
    {
        var names = available.GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.First().Name);
        string Line(string key)
        {
            var maintained = SystemAiKnowledge.Features.FirstOrDefault(f => f.Key == key);
            var detail = maintained == null ? "尚無詳細說明" : maintained.Settings.Count > 0
                ? "設定：" + string.Join("、", maintained.Settings) : FirstSentence(maintained.Purpose);
            return key + "｜" + names[key] + "｜" + detail;
        }
        var result = new Dictionary<string, string[]>();
        foreach (var name in topicNames.Distinct())
        {
            if (name == "其他")
            {
                var listed = Topics.SelectMany(t => t.Primary.Concat(t.Related.Select(r => Split(r).Key))).ToHashSet();
                result[name] = names.Keys.Where(k => !listed.Contains(k)).Select(Line).ToArray();
                continue;
            }
            var topic = Topics.FirstOrDefault(t => t.Name == name);
            if (topic == null) continue;
            result[name] = topic.Primary.Where(names.ContainsKey).Select(Line)
                .Concat(topic.Related.Select(Split).Where(x => names.ContainsKey(x.Key)).Select(x => x.Key + "｜" + names[x.Key] + "｜部分相關：" + x.Note)).ToArray();
        }
        return result;
    }

    public static IReadOnlyList<SystemAiTopic> TopicsOf(string key) =>
        Topics.Where(t => t.Primary.Contains(key) || t.Related.Any(r => Split(r).Key == key)).ToArray();

    public static IReadOnlyList<SystemAiTask> TasksOf(string key) => Tasks.Where(t => t.Features.Contains(key)).ToArray();

    /// <summary>在功能描述與常見任務的內文中搜尋。只搜尋描述內容，不用來判斷使用者意圖。</summary>
    public static IReadOnlyList<SystemAiSearchHit> Search(IReadOnlyList<string> terms, IReadOnlyList<AssistantFeatureAccess> available, int take = 6)
    {
        var names = available.GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.First().Name);
        var hits = new List<SystemAiSearchHit>();
        foreach (var feature in available.GroupBy(x => x.Key).Select(g => g.First()))
        {
            var maintained = SystemAiKnowledge.Features.FirstOrDefault(f => f.Key == feature.Key);
            var notes = Topics.SelectMany(t => t.Related.Select(Split).Where(x => x.Key == feature.Key && x.Note != null).Select(x => x.Note!));
            var fields = new (string Text, int Weight)[] {
                (feature.Name, 5), (string.Join("、", maintained?.Settings ?? Array.Empty<string>()), 4), (string.Join("、", notes), 3),
                (maintained?.Purpose ?? "", 2), (maintained?.Relationship ?? "", 1),
                (string.Join("\n", maintained?.Operations ?? Array.Empty<string>()), 1), (maintained?.PublicEffect ?? "", 1) };
            var (score, snippet) = Score(terms, fields);
            if (score > 0) hits.Add(new("feature", feature.Key, feature.Name, score, snippet));
        }
        foreach (var task in Tasks.Where(t => t.Features.Any(names.ContainsKey)))
        {
            var (score, snippet) = Score(terms, [(task.Name, 4), (task.Steps, 1), (task.Confirm, 1)]);
            if (score > 0) hits.Add(new("task", task.Key, task.Name, score, snippet));
        }
        return hits.OrderByDescending(h => h.Score).ThenBy(h => h.Kind).Take(take).ToArray();
    }

    private static (int Score, string Snippet) Score(IReadOnlyList<string> terms, IReadOnlyList<(string Text, int Weight)> fields)
    {
        var score = 0; string? snippet = null;
        foreach (var raw in terms)
        {
            var term = raw.Trim();
            if (term.Length == 0) continue;
            foreach (var (text, weight) in fields)
            {
                var index = text.IndexOf(term, StringComparison.OrdinalIgnoreCase);
                if (index >= 0) { score += weight * 2; snippet ??= Around(text, index, term.Length); continue; }
                // 使用者用語和描述不完全相同時（例如「了解更多的按鈕」），以兩字片段重疊度給較低分數。
                if (term.Length >= 3)
                {
                    var pairs = Enumerable.Range(0, term.Length - 1).Select(i => term.Substring(i, 2)).Distinct().ToArray();
                    var matched = pairs.Where(p => text.Contains(p, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (matched.Length * 2 >= pairs.Length) { score += weight; snippet ??= Around(text, text.IndexOf(matched[0], StringComparison.OrdinalIgnoreCase), 2); }
                }
            }
        }
        return (score, snippet ?? "");
    }

    private static string Around(string text, int index, int length)
    {
        var start = Math.Max(0, index - 40); var end = Math.Min(text.Length, index + length + 60);
        return (start > 0 ? "…" : "") + text[start..end].Replace('\n', ' ') + (end < text.Length ? "…" : "");
    }
}
