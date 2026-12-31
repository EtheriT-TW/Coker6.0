using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Member;
using EtheriT.Coker.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.EntityFrameworkCore.Migrations.Seed
{
    public static class StoreSetSeed
    {
        public static void Seed(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<StoreSetGroup>().HasData(
                new StoreSetGroup
                {
                    Id = 12, Title = "官方社群", Image = "", Description = "填寫本站在其他平台的官方帳號，讓搜尋引擎確認是同一個品牌",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSetGroup
                {
                    Id = 11, Title = "Cookie 提醒", Image = "", Description = "設定前台是否顯示 Cookie 同意提醒",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSetGroup
                {
                    Id = 10, Title = "搜尋引擎收錄", Image = "", Description = "管理本站頁面的搜尋引擎收錄設定",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSetGroup
                {
                    Id = 9, Title = "AI 設定", Image = "", Description = "設定本站 AI 輔助功能與服務供應商",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSetGroup
                {
                    Id = 1,
                    Title = "Google設定",
                    Image = "/images/icon_google.png",
                    Description = "",
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 2, 1, 18, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSetGroup
                {
                    Id = 2,
                    Title = "商店設定",
                    Image = "",
                    Description = "",
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 23, 14, 26, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSetGroup
                {
                    Id = 3,
                    Title = "信件伺服器設定",
                    Image = "",
                    Description = "",
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 12, 5, 18, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSetGroup
                {
                    Id = 4,
                    Title = "版型設定",
                    Image = "",
                    Description = "",
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 12, 5, 18, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSetGroup
                {
                    Id = 5,
                    Title = "其他設定",
                    Image = "",
                    Description = "",
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2025, 03, 28, 18, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSetGroup
                {
                    Id = 6,
                    Title = "紅利設定",
                    Image = "",
                    Description = "",
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2025, 05, 07, 17, 07, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSetGroup
                {
                    Id = 7,
                    Title = "會員設定",
                    Image = "",
                    Description = "",
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2025, 12, 16, 17, 07, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSetGroup
                {
                    Id = 8,
                    Title = "CDN 設定",
                    Image = "",
                    Description = "設定網站目前使用的 CDN 服務商",
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 9, 2, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }
            );
            modelBuilder.Entity<StoreSet>().HasData(
                new StoreSet
                {
                    Id = 48, key = "SocialFacebook", name = "Facebook", FK_StoreSetGroupId = 12,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 255, pattern = "", jobID = "P001",
                    memo = "例如 https://www.facebook.com/粉專名稱",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 49, key = "SocialInstagram", name = "Instagram", FK_StoreSetGroupId = 12,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 255, pattern = "", jobID = "P002",
                    memo = "例如 https://www.instagram.com/帳號",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 50, key = "SocialYouTube", name = "YouTube", FK_StoreSetGroupId = 12,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 255, pattern = "", jobID = "P003",
                    memo = "例如 https://www.youtube.com/@頻道",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 51, key = "SocialLine", name = "LINE 官方帳號", FK_StoreSetGroupId = 12,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 255, pattern = "", jobID = "P004",
                    memo = "例如 https://lin.ee/邀請碼",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 52, key = "SocialX", name = "X（Twitter）", FK_StoreSetGroupId = 12,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 255, pattern = "", jobID = "P005",
                    memo = "例如 https://x.com/帳號",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 53, key = "SocialTikTok", name = "TikTok", FK_StoreSetGroupId = 12,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 255, pattern = "", jobID = "P006",
                    memo = "例如 https://www.tiktok.com/@帳號",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 54, key = "SocialThreads", name = "Threads", FK_StoreSetGroupId = 12,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 255, pattern = "", jobID = "P007",
                    memo = "例如 https://www.threads.net/@帳號",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 56, key = "SocialOthers", name = "其他平台", FK_StoreSetGroupId = 12,
                    type = SeoSetDataTypeEnum.textarea, DefaultValue = "", maxlength = 4000, pattern = "", jobID = "P009",
                    memo = "多筆平台名稱與網址（JSON）",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 55, key = "SocialLinkedIn", name = "LinkedIn", FK_StoreSetGroupId = 12,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 255, pattern = "", jobID = "P008",
                    memo = "例如 https://www.linkedin.com/company/公司",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 47, key = "NoReturnNotice", name = "不可退貨提示文字", FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 100, pattern = "", jobID = "R004",
                    memo = "掛了不可退貨標籤的商品，商品頁會顯示這段提示。未填時顯示「此商品非瑕疵恕不接受退換貨。」",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 46, key = "NoReturnTag", name = "不可退貨標籤", FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 200, pattern = "", jobID = "R003",
                    memo = "選擇標籤（例如：非瑕疵不退換），掛了這些標籤的商品會標示為不接受退貨，並在商品頁顯示提示。依法拆封後不適用鑑賞期的商品（如個人衛生用品）須在購買前告知。",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 45, key = "ReturnDays", name = "退貨期限（天）", FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.number, DefaultValue = "", maxlength = 3, pattern = "", jobID = "R002",
                    memo = "收到商品後幾天內可退貨，台灣網路購物法定至少 7 天。填寫後，搜尋引擎可在商品結果顯示退貨資訊；未填則不提供。",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 44, key = "ReturnPolicyUrl", name = "退貨說明頁連結", FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 255, pattern = "", jobID = "R001",
                    memo = "退換貨說明頁的網址或站內路徑（例如 /網站代號/shopping_note），提供給搜尋引擎與不可退貨提示連結使用。",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 43, key = "CookieNotice", name = "顯示方式", FK_StoreSetGroupId = 11,
                    type = SeoSetDataTypeEnum.radio, DefaultValue = "Auto", maxlength = 10, pattern = "", jobID = "S004",
                    memo = "自動：網站有會員、購物或 Google 追蹤碼時顯示。可購物的網站一律顯示，因為訪客需同意後才能加入購物車。",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 42, key = "OrderAutoComplete", name = "出貨後自動完成訂單", FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.checkBox, DefaultValue = "false", maxlength = 5, pattern = "", jobID = "M001",
                    memo = "啟用後，訂單改為已出貨滿 14 天仍未改狀態時，系統會在半夜自動改為已完成並發放回饋紅利，不寄送通知信。",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 41, key = "SiteNoIndex", name = "禁止全站搜尋收錄", FK_StoreSetGroupId = 10,
                    type = SeoSetDataTypeEnum.checkBox, DefaultValue = "false", maxlength = 5, pattern = "", jobID = "S000",
                    memo = "啟用後，本站公開頁面將禁止搜尋引擎收錄；網站地圖仍依內容本身的顯示與單頁收錄設定產生。訪客仍可透過網址瀏覽，既有搜尋結果不會立即消失。各語系子站需分別設定。",
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 36, key = "AiEnabled", name = "啟用 AI 輔助", FK_StoreSetGroupId = 9,
                    type = SeoSetDataTypeEnum.checkBox, DefaultValue = "false", maxlength = 5, pattern = "", jobID = "A001",
                    memo = "預設關閉，由管理者開放後才能使用", CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 37, key = "AiProvider", name = "AI 供應商", FK_StoreSetGroupId = 9,
                    type = SeoSetDataTypeEnum.select, DefaultValue = "self", maxlength = 20, pattern = "", jobID = "A002",
                    memo = "未設定外部金鑰時使用系統預設 AI", CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 38, key = "AiModel", name = "模型名稱", FK_StoreSetGroupId = 9,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 150, pattern = "^[a-zA-Z0-9][a-zA-Z0-9._:-]*$", jobID = "A003",
                    memo = "外部 AI 使用的模型 ID", CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 39, key = "AiApiKey", name = "API Key", FK_StoreSetGroupId = 9,
                    type = SeoSetDataTypeEnum.password, DefaultValue = "", maxlength = 4096, pattern = "", jobID = "A004",
                    memo = "由 AI 專用設定頁加密保存；一般查詢不回填金鑰", CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 40, key = "AiClaudeWorkspaceId", name = "Claude 工作區 ID", FK_StoreSetGroupId = 9,
                    type = SeoSetDataTypeEnum.text, DefaultValue = "", maxlength = 100, pattern = "^wrkspc_[a-zA-Z0-9]+$", jobID = "A005",
                    memo = "選填；未綁定工作區的 Claude API Key 必須指定工作區 ID", CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 11, 18, 0, 0, 0, DateTimeKind.Local)
                },
                new StoreSet
                {
                    Id = 1,
                    key = "GA4",
                    name = "Google Analytics(4)",
                    memo = "請輸入GOOGLE提供之驗證碼：G-xxxxxxxxxx",
                    FK_StoreSetGroupId = 1,
                    type = SeoSetDataTypeEnum.text,
                    maxlength = 12,
                    pattern = "^G-\\w+",
                    IsDeleted = false,
                    jobID = "S001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 2, 1, 18, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 2,
                    key = "google.translate",
                    name = "Google自動翻譯",
                    memo = "請選擇需要翻譯的語系（請洽詢客服加購功能）",
                    FK_StoreSetGroupId = 1,
                    type = SeoSetDataTypeEnum.checkBox,
                    maxlength = 50,
                    pattern = "(?=[a-z]{2}-?[A-Z]{0,2},?)+",
                    IsDeleted = false,
                    jobID = "S002",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 3,
                    key = "storeBuyState",
                    name = "商品販售設定",
                    memo = "請選擇購物形式",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.select,
                    maxlength = 50,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "E001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 23, 14, 38, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 4,
                    key = "storeMemo",
                    name = "結帳備註",
                    memo = "可以輸入一段話，在結帳的時候對客戶做一些小提醒。",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.textarea,
                    Level = WebsiteLevelEnum.購物,
                    maxlength = 300,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "E001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 23, 14, 38, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 5,
                    key = "GTM",
                    name = "Google Tag Manager",
                    memo = "請輸入GOOGLE提供之驗證碼：GTM-xxxxxxx",
                    FK_StoreSetGroupId = 1,
                    type = SeoSetDataTypeEnum.text,
                    maxlength = 12,
                    pattern = "^GTM-\\w+",
                    IsDeleted = false,
                    jobID = "S001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 6,
                    key = "linkMore",
                    name = "了解更多",
                    memo = "輸入一段連結，在商品頁中可以顯示了解更多按鈕。",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.text,
                    maxlength = 255,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "E001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 23, 14, 38, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 7,
                    key = "prodCatalog",
                    name = "商品目錄",
                    memo = "輸入商品目錄連結，可設定前台購物車(我要再選購)之按鈕。",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.text,
                    Level = WebsiteLevelEnum.購物,
                    maxlength = 255,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "E001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 11, 12, 11, 59, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 8,
                    key = "membershipTerms",
                    name = "會員條款",
                    memo = "請輸入會員條款內文",
                    FK_StoreSetGroupId = 7,
                    type = SeoSetDataTypeEnum.textarea,
                    Level = WebsiteLevelEnum.會員,
                    maxlength = 5000,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "E001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 11, 12, 11, 59, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 9,
                    key = "SMTPPath",
                    name = "SMTP Server",
                    memo = "請輸入SMTP Server",
                    FK_StoreSetGroupId = 3,
                    type = SeoSetDataTypeEnum.text,
                    maxlength = 255,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "S001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 12, 05, 06, 00, 00, 00, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 10,
                    key = "SMTPPort",
                    name = "Port",
                    memo = "請輸入Port",
                    FK_StoreSetGroupId = 3,
                    type = SeoSetDataTypeEnum.number,
                    maxlength = 5,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "S001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 12, 05, 06, 00, 00, 00, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 11,
                    key = "SMTPAccount",
                    name = "帳號",
                    memo = "請輸入 SMTP 帳號；若不是 Email，系統將使用客服信箱作為寄件人",
                    FK_StoreSetGroupId = 3,
                    type = SeoSetDataTypeEnum.text,
                    maxlength = 100,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "S001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 12, 05, 06, 00, 00, 00, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 12,
                    key = "SMTPPassword",
                    name = "密碼",
                    memo = "請輸入 密碼",
                    FK_StoreSetGroupId = 3,
                    type = SeoSetDataTypeEnum.password,
                    maxlength = 50,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "S001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 12, 05, 06, 00, 00, 00, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 13,
                    key = "GoogleAds",
                    name = "Google Ads",
                    memo = "需先埋入GA，再輸入GOOGLE提供之轉換 ID：AW-xxxxxxxxxxx",
                    FK_StoreSetGroupId = 1,
                    type = SeoSetDataTypeEnum.text,
                    maxlength = 14,
                    pattern = "^AW-\\w+",
                    IsDeleted = false,
                    jobID = "S001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 14,
                    key = "NoCopy",
                    name = "鎖右鍵",
                    memo = "右鍵鎖定，文字圖片禁止圈選",
                    FK_StoreSetGroupId = 5,
                    type = SeoSetDataTypeEnum.checkBox,
                    maxlength = 14,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "Y001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 15,
                    key = "SignupBonusPoints",
                    name = "迎新禮",
                    memo = "加入會員贈送紅利點數",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.number,
                    maxlength = 8,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 16,
                    key = "MinOrderForRedemption",
                    name = "紅利扣抵條件",
                    memo = "單筆訂單消費滿足多少可使用紅利扣抵金額",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.number,
                    maxlength = 6,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 17,
                    key = "MaxRedemptionPercent",
                    name = "最高抵扣%",
                    memo = "單筆訂單抵扣%數上限",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.number,
                    maxlength = 2,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 18,
                    key = "MinOrderForEarnPoints",
                    name = "消費條件",
                    memo = "消費滿額多少金額贈送紅利回饋金",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.number,
                    maxlength = 8,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 19,
                    key = "RewardRatePercent",
                    name = "獲得%數紅利",
                    memo = "消費滿足條件贈送幾%紅利回饋金",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.number,
                    maxlength = 2,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 20,
                    key = "RewardPointsExpireDays",
                    name = "有效天數",
                    memo = "每一筆紅利的有效天數，如無須限制可不輸入",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.number,
                    maxlength = 3,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 21,
                    key = "priceOrder",
                    name = "價格顯示順序",
                    memo = "商品預設顯示的金額",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.select,
                    maxlength = 3,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2023, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 22,
                    key = "EmailNotificationType",
                    name = "信件寄送方式",
                    memo = "請選擇信件寄送方式",
                    FK_StoreSetGroupId = 3,
                    type = SeoSetDataTypeEnum.radio,
                    maxlength = 50,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "S001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 12, 05, 06, 00, 00, 00, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 23,
                    key = "MemberRegister",
                    name = "開放註冊",
                    memo = "是否開放註冊，若關閉註冊僅可在會員清單新增。",
                    FK_StoreSetGroupId = 7,
                    type = SeoSetDataTypeEnum.select,
                    maxlength = null,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "M001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2025, 12, 16, 06, 00, 00, 00, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 24,
                    key = "HasInvoice",
                    name = "發票開立方式",
                    memo = "設定前台結帳時提供的發票資料填寫方式。",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.select,
                    maxlength = null,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "M001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2025, 12, 16, 06, 00, 00, 00, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 25,
                    key = "ExtraInviiceCarrier",
                    name = "發票載具",
                    memo = "允許用戶使用發票載具類型。",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.checkBox,
                    maxlength = null,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "M001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2025, 12, 16, 06, 00, 00, 00, DateTimeKind.Local)
                }, new StoreSet
                {
                    Id = 26,
                    key = "PrivacyPolicy",
                    name = "隱私聲明",
                    memo = "請輸入隱私聲明內文(本區塊支援 Markdown 標記語法，### 表示標題，**文字** 表示字粗體)",
                    FK_StoreSetGroupId = 7,
                    type = SeoSetDataTypeEnum.textarea,
                    maxlength = 5000,
                    pattern = "",
                    IsDeleted = false,
                    DefaultValue = """
### 關於電子郵件資料的使用說明

尊敬的用戶，感謝您使用我們的服務。在使用第三方登入（如 Line 登入）時，我們會從您的帳號中取得您所提供的電子郵件地址。以下為我們使用電子郵件資料的說明：

**1. 身分驗證**
我們會使用您的電子郵件來確認您的身分，確保您在本平台上的登入狀態及安全性。當您使用電子郵件進行登入或註冊時，這些資料將會用於身分確認。

**2. 忘記密碼通知信**
當您忘記密碼並請求重設時，我們會將重設密碼的通知與相關說明寄送至您註冊時所提供的電子郵件地址，以協助您找回帳號的使用權限。

**3. 購物通知信**
在您進行購物時，若有訂單處理進度、商品出貨等相關狀況，我們會使用您的電子郵件地址向您發送通知，以便您隨時掌握購物狀態。

**4. 付款成功通知信**
當您完成付款後，系統將寄送付款成功通知信至您的電子郵件，以利您確認交易是否成功並保存交易紀錄。

**5. 客服聯繫**
當您與客服團隊聯繫時，我們會透過電子郵件回覆您的問題、提供協助，並處理相關客戶服務事宜。

**隱私與資料保護說明**
我們將妥善保護您的電子郵件資料，不會將其提供給第三方，除非基於法律要求或經您同意。您的電子郵件資料僅會用於上述用途，並依據隱私政策進行保護。

如您對上述內容有任何疑問，歡迎隨時與我們聯繫。
""",
                    jobID = "E001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2025, 12, 22, 14, 09, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 27,
                    key = "BonusEnabled",
                    name = "紅利功能啟用",
                    memo = "是否啟用紅利功能",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.checkBox,
                    maxlength = 0,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 7, 25, 19, 08, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 28,
                    key = "MaximumDiscount",
                    name = "最高折抵上限",
                    memo = "單筆訂單紅利抵扣上限，如無須限制可不輸入",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.number,
                    maxlength = 8,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 7, 08, 10, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                },new StoreSet 
                {
                    Id = 29,
                    key = "ProductPageLayout",
                    name = "商品頁版型",
                    memo = "設定商品頁面的顯示版型",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.radio,
                    maxlength = null,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "E001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 7, 17, 11, 00, 00, 00, DateTimeKind.Local).AddTicks(1459),
                }, new StoreSet
                {
                    Id = 30,
                    key = "RewardCalculationType",
                    name = "紅利回饋方式",
                    memo = "設定消費滿額後依百分比或固定點數贈送紅利",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.select,
                    maxlength = 20,
                    pattern = "",
                    IsDeleted = false,
                    DefaultValue = "Percent",
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 8, 21, 10, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 31,
                    key = "RewardFixedPoints",
                    name = "固定回饋點數",
                    memo = "消費滿足條件後贈送的固定紅利點數",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.number,
                    maxlength = 8,
                    pattern = "",
                    IsDeleted = false,
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 8, 21, 10, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 32,
                    key = "RewardFixedPointsCumulative",
                    name = "固定點數累計贈送",
                    memo = "固定點數是否按消費門檻倍數累計贈送",
                    FK_StoreSetGroupId = 6,
                    type = SeoSetDataTypeEnum.checkBox,
                    maxlength = 5,
                    pattern = "",
                    IsDeleted = false,
                    DefaultValue = "True",
                    jobID = "B001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 8, 21, 10, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 33,
                    key = "priceCurrency",
                    name = "商品幣別",
                    memo = "商品價格與搜尋引擎結構化資料使用的 ISO 4217 幣別",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.select,
                    maxlength = 3,
                    pattern = "^[A-Z]{3}$",
                    IsDeleted = false,
                    DefaultValue = "TWD",
                    jobID = "E001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 8, 26, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 34,
                    key = "cdnProvider",
                    name = "CDN 服務商",
                    memo = "此設定只供系統辨識 CDN 來源，不會自動變更 DNS、啟用外部服務或調整伺服器防火牆。請在 CDN 設定完成後選擇對應服務商。",
                    FK_StoreSetGroupId = 8,
                    type = SeoSetDataTypeEnum.radio,
                    maxlength = 30,
                    pattern = "",
                    IsDeleted = false,
                    DefaultValue = "None",
                    jobID = "S003",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 9, 2, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new StoreSet
                {
                    Id = 35,
                    key = "ProductRecommendations",
                    name = "推薦商品模組",
                    memo = "於商品頁「上一則／下一則」上方顯示依標籤推薦的商品",
                    FK_StoreSetGroupId = 2,
                    type = SeoSetDataTypeEnum.radio,
                    maxlength = 20,
                    pattern = "",
                    IsDeleted = false,
                    DefaultValue = "Disabled",
                    jobID = "E001",
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 10, 30, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }
            );
            modelBuilder.Entity<storeSetItem>().HasData(
                new storeSetItem
                {
                    Id = 39, Key = "Auto", Value = "自動", FK_StoreSetId = 43, IsDefault = true,
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local)
                },
                new storeSetItem
                {
                    Id = 40, Key = "Always", Value = "一律顯示", FK_StoreSetId = 43,
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local)
                },
                new storeSetItem
                {
                    Id = 41, Key = "Never", Value = "不顯示", FK_StoreSetId = 43,
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Local)
                },
                new storeSetItem
                {
                    Id = 38, Key = "true", Value = "已出貨滿 14 天自動完成", FK_StoreSetId = 42,
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Local)
                },
                new storeSetItem
                {
                    Id = 37, Key = "true", Value = "禁止全站搜尋收錄", FK_StoreSetId = 41,
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Local)
                },
                new storeSetItem
                {
                    Id = 33, Key = "self", Value = "系統預設 AI", FK_StoreSetId = 37, IsDefault = true,
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Local)
                }, new storeSetItem
                {
                    Id = 34, Key = "openai", Value = "OpenAI（ChatGPT）", FK_StoreSetId = 37,
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Local)
                }, new storeSetItem
                {
                    Id = 35, Key = "gemini", Value = "Google Gemini", FK_StoreSetId = 37,
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Local)
                }, new storeSetItem
                {
                    Id = 36, Key = "claude", Value = "Anthropic Claude", FK_StoreSetId = 37,
                    CreatorUserId = 1, CreationTime = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Local)
                },
                new storeSetItem
                {
                    Id = 1,
                    Key = "zh-TW",
                    Value = "中文(繁體)",
                    FK_StoreSetId = 2,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 2,
                    Key = "zh-CN",
                    Value = "中文(簡體)",
                    FK_StoreSetId = 2,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 3,
                    Key = "en",
                    Value = "英文",
                    FK_StoreSetId = 2,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 4,
                    Key = "ja",
                    Value = "日文",
                    FK_StoreSetId = 2,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 5,
                    Key = "noPayNoShow",
                    Value = "不開放購物且不顯示商品售價",
                    FK_StoreSetId = 3,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 6,
                    Key = "noPay",
                    Value = "不開放購物但顯示商品售價",
                    FK_StoreSetId = 3,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 23, 14, 38, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 7,
                    Key = "menberPay",
                    Value = "限制僅會員購物",
                    Level = WebsiteLevelEnum.購物,
                    FK_StoreSetId = 3,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 23, 14, 38, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 8,
                    Key = "Pay",
                    Value = "開放購物",
                    Level = WebsiteLevelEnum.購物,
                    FK_StoreSetId = 3,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 23, 14, 38, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 9,
                    Key = "HtoL",
                    Value = "由高至低",
                    Level = WebsiteLevelEnum.形象,
                    FK_StoreSetId = 21,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 23, 14, 38, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 10,
                    Key = "LtoH",
                    Value = "由低至高",
                    Level = WebsiteLevelEnum.形象,
                    FK_StoreSetId = 21,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 23, 14, 38, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 11,
                    Key = ((int)EmailNotificationTypeEnum.寄送完整表單).ToString(),
                    Value = EmailNotificationTypeEnum.寄送完整表單.ToString(),
                    FK_StoreSetId = 22,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 12,
                    Key = ((int)EmailNotificationTypeEnum.簡易通知).ToString(),
                    Value = EmailNotificationTypeEnum.簡易通知.ToString(),
                    FK_StoreSetId = 22,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 13,
                    Key = ((int)MemberRegisterTypeEnum.開放註冊).ToString(),
                    Value = MemberRegisterTypeEnum.開放註冊.ToString(),
                    FK_StoreSetId = 23,
                    IsDefault = true,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 14,
                    Key = ((int)MemberRegisterTypeEnum.關閉註冊).ToString(),
                    Value = MemberRegisterTypeEnum.關閉註冊.ToString(),
                    FK_StoreSetId = 23,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 15,
                    Key = "EnabledInvoice",
                    Value = "填寫完整發票資料",
                    FK_StoreSetId = 24,
                    IsDefault = true,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 28,
                    Key = "UniformIdOnly",
                    Value = "僅填寫統一編號",
                    FK_StoreSetId = 24,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 9, 8, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 16,
                    Key = "DisabledInvoice",
                    Value = "不開立發票",
                    FK_StoreSetId = 24,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 17,
                    Key = "MobileCarrier",
                    Value = "手機載具",
                    FK_StoreSetId = 25,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2024, 7, 17, 18, 04, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                { 
                    Id = 18,
                    Key = "Layout_1",
                    Value = "版型一",
                    FK_StoreSetId = 29,
                    IsDeleted = false,
                    IsDefault = true,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 7, 17, 11, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 19,
                    Key = "Layout_2",
                    Value = "版型二",
                    FK_StoreSetId = 29,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 7, 17, 11, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 20,
                    Key = "TWD",
                    Value = "新臺幣（TWD）",
                    FK_StoreSetId = 33,
                    IsDefault = true,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 8, 26, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 21,
                    Key = "USD",
                    Value = "美元（USD）",
                    FK_StoreSetId = 33,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 8, 26, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 22,
                    Key = "None",
                    Value = "未使用 CDN",
                    FK_StoreSetId = 34,
                    IsDefault = true,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 9, 2, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 23,
                    Key = "Cloudflare",
                    Value = "Cloudflare",
                    FK_StoreSetId = 34,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 9, 2, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 24,
                    Key = "CloudFront",
                    Value = "AWS CloudFront",
                    FK_StoreSetId = 34,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 9, 2, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 25,
                    Key = "AzureFrontDoor",
                    Value = "Azure Front Door",
                    FK_StoreSetId = 34,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 9, 2, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 26,
                    Key = "GoogleCloudCdn",
                    Value = "Google Cloud CDN",
                    FK_StoreSetId = 34,
                    IsDeleted = true,
                    DeleterUserId = 1,
                    DeletionTime = new DateTime(2026, 9, 2, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459),
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 9, 2, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 27,
                    Key = "Fastly",
                    Value = "Fastly",
                    FK_StoreSetId = 34,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 9, 2, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 29,
                    Key = "Disabled",
                    Value = "關閉",
                    FK_StoreSetId = 35,
                    IsDefault = true,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 10, 30, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }, new storeSetItem
                {
                    Id = 30,
                    Key = "Enabled",
                    Value = "開啟",
                    FK_StoreSetId = 35,
                    IsDeleted = false,
                    CreatorUserId = 1,
                    CreationTime = new DateTime(2026, 10, 30, 12, 00, 00, 00, DateTimeKind.Local).AddTicks(1459)
                }
            );
        }
    }
}
