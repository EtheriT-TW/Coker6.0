using DevExpress.DataProcessing.ExtractStorage;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Permissions;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Web.MVC.Views.Shared.Components.Sidebar;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.Extensions.Caching.Memory;
using EtheriT.Coker.Web.MVC.Common;
using EtheriT.Coker.Web.MVC.Security.Permissions;

namespace EtheriT.Coker.Web.MVC.Startup
{
    public class NavigationProvider
    {
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly LoginUserData loginUserData;
        private readonly PermissionStateStore permissionStateStore;
        private readonly IPermissionsAppService permissionsAppService;
        private readonly IWebsiteApplication websiteApplication;
        private readonly IMemoryCache memoryCache;
        public NavigationProvider(LoginUserData loginUserData,
            IPermissionsAppService permissionsAppService,
            IHttpContextAccessor httpContextAccessor,
            IWebsiteApplication websiteApplication,
            PermissionStateStore permissionStateStore,
            IMemoryCache memoryCache
        )
        {
            this.loginUserData = loginUserData;
            this.permissionsAppService = permissionsAppService;
            _httpContextAccessor = httpContextAccessor;
            this.websiteApplication = websiteApplication;
            this.memoryCache = memoryCache;
            this.permissionStateStore = permissionStateStore;
        }
        // Fresh definitions shared by navigation and assistant inventory; contains no user grants.
        public static List<JobMenu> CreateFeatureDefinitions() => new List<JobMenu> {
                    new JobMenu{
                        PageName="OrderManagement",
                        Title="訂單管理",
                        Icon="receipt_long",
                        CollapseId="#OrderManagement",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="OrderList",
                                Title="訂單列表",
                                Controller="OrderManagement",
                                Action="Index",
                                Icon="",
                            },new JobMenu{
                                PageName="RevenueReport",
                                Title="營收報表",
                                Controller="OrderManagement",
                                Action="RevenueReport",
                                Icon="",
                            },new JobMenu{
                                PageName="Report",
                                Title="列印檢貨單",
                                Controller="Report",
                                Action="R001",
                                Icon="",
                                IsView=false
                            }
                        }
                    },
                    new JobMenu{
                        PageName="ProductManagement",
                        Title="商品管理",
                        Icon="local_mall",
                        CollapseId="#ProductManagement",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="ProductList",
                                Title="商品列表",
                                Controller="ProductManagement",
                                Action="ProductList",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="TechnicalCertificate",
                                Title="技術證照",
                                Controller="ProductManagement",
                                Action="TechnicalCertificate",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="SpecSetting",
                                Title="規格設定",
                                Controller="ProductManagement",
                                Action="SpecSetting",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="SaleQuantityStaging",
                                Title="可銷售量警示",
                                Controller="ProductManagement",
                                Action="SaleQuantityStaging",
                                Icon="",
                            }
                        }
                    },
                    new JobMenu{
                        PageName="PageManagement",
                        Title="頁面管理",
                        Icon="web",
                        CollapseId="#PageManagement",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="CustomPage",
                                Title="自訂頁面",
                                Controller="Page",
                                Action="Index",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="ComponerManager",
                                Title="元件管理",
                                Controller="Page",
                                Action="ComponerManager",
                                Icon="",
                            }
                        }
                    },
                    new JobMenu{
                        PageName="AiManagement",
                        Title="AI 管理",
                        Icon="auto_awesome",
                        CollapseId="#AiManagement",
                        jobItemModels=new List<JobMenu> {
                            // Keep existing feature keys and the settings URL so grants and bookmarks remain valid.
                            new JobMenu { PageName="AiSettings", Enable=false, Title="AI 設定",
                                Controller="SystemManagement", Action="AiSettings", Icon="tune" },
                            new JobMenu { PageName="AiMemory", Enable=false, Title="本站 AI 記憶",
                                Controller="AiManagement", Action="Memory", Icon="psychology" },
                            new JobMenu { PageName="AiPersonal", Enable=false, Title="我的 AI 偏好",
                                Controller="AiManagement", Action="Personal", Icon="person" },
                            new JobMenu { PageName="AiActivity", Enable=false, Title="AI 執行紀錄",
                                Controller="AiManagement", Action="Activity", Icon="history" },
                            new JobMenu { PageName="AiUsage", Enable=true, Title="AI 用量",
                                Controller="AiManagement", Action="Usage", Icon="data_usage" },
                            new JobMenu { PageName="AiImportLog", Enable=true, Title="匯入紀錄",
                                Controller="AiManagement", Action="ImportLogs", Icon="receipt_long" },
                            new JobMenu { PageName="AiAssistant", Enable=false, Title="AI 輔助",
                                IsView=false, PermissionMode=PermissionMode.Execute }
                        }
                    },
                    new JobMenu{
                        PageName="ContentManagement",
                        Title="內容管理",
                        Icon="sticky_note_2",
                        CollapseId="#ContentManagement",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="Tag",
                                Title="標籤設定",
                                Controller="ContentManagement",
                                Action="Tag",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="Directory",
                                Title="目錄管理",
                                Controller="ContentManagement",
                                Action="Directory",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="Article",
                                Title="文章管理",
                                Controller="ContentManagement",
                                Action="Article",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="Marquee",
                                Title="跑馬燈訊息",
                                Controller="ContentManagement",
                                Action="Marquee",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="ContactUs",
                                Title="聯絡我們",
                                Controller="ContentManagement",
                                Action="ContactUs",
                                Icon=""
                            },
                            new JobMenu{
                                PageName="SettingCSS",
                                Title="自訂CSS",
                                Controller="ContentManagement",
                                Action="SettingCSS",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="FileManagement",
                                Title="檔案管理",
                                Controller="FileManagement",
                                Action="Index",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="ContactUsExported",
                                Title = "表單匯出",
                                IsView = false,
                                Enable = false,
                                PermissionMode = PermissionMode.Execute
                            },
                            new JobMenu{
                                PageName="DirectoryFacet",
                                Title = "目錄再分類設定",
                                IsView = false,
                                Enable = false,
                                PermissionMode = PermissionMode.Execute
                            }
                        }
                    },
                    new JobMenu{
                        PageName="AdvertisementManagement",
                        Title="廣告管理",
                        Icon="campaign",
                        CollapseId="#AdvertisementManagement",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="CustomAd",
                                Title="自訂廣告",
                                Controller="AdvertisementManagement",
                                Action="CustomAd",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="EnterAd",
                                Title="進入廣告",
                                Controller="AdvertisementManagement",
                                Action="EnterAd",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="RightSideAd",
                                Title="右側浮動廣告",
                                Controller="AdvertisementManagement",
                                Action="RightSideAd",
                                Icon="",
                            },
                        }
                    },
                    new JobMenu{
                        PageName="MemberData",
                        Title="會員管理",
                        Icon="diversity_1",
                        CollapseId="#MemberManagement",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu
                            {
                                PageName="MemberSet",
                                Title="會員設定",
                                Controller="MemberManagement",
                                Action="Index",
                                Icon="",
                            },
                            new JobMenu {
                                PageName="MemberList",
                                Title="會員清單",
                                Controller="MemberManagement",
                                Action="MemberList",
                                Icon=""
                            },
                            new JobMenu {
                                PageName="MemberType",
                                Title="會員角色管理",
                                Controller="MemberManagement",
                                Action="MemberType",
                                Icon=""
                            },
                            new JobMenu {
                                PageName="UserType",
                                Title="使用者分群",
                                Controller="MemberManagement",
                                Action="UserType",
                                Icon=""
                            }
                        }
                    },
                    new JobMenu{
                        PageName="Bonus",
                        Title="紅利管理",
                        Icon="redeem",
                        CollapseId="#BonusManagement",
                        Enable=false,
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="BonusSettings",
                                Title="紅利設定",
                                Controller="BonusManagement",
                                Action="Settings",
                                Icon="savings",
                                Enable=false
                            },
                            new JobMenu{
                                PageName="BonusTransaction",
                                Title="紅利異動",
                                Controller="BonusManagement",
                                Action="Transaction",
                                Icon="savings",
                                Enable=false
                            },new JobMenu{
                                PageName="BonusRecord",
                                Title="歷史紅利查詢",
                                Controller="BonusManagement",
                                Action="Record",
                                Icon="savings",
                                Enable=false
                            }
                        }
                    },
                    new JobMenu{
                        PageName="StoreSettings",
                        Title="商店管理",
                        Icon="store",
                        CollapseId="#StoreSettings",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="StoreSet",
                                Title="商店設定",
                                Controller="StoreSettings",
                                Action="Index",
                                Icon="shopping_cart",
                            },
                            new JobMenu{
                                PageName="FreightSettings",
                                Title="運費設定",
                                Controller="StoreSettings",
                                Action="FreightSettings",
                                Icon="local_shipping",
                            },
                            new JobMenu{
                                PageName="PaymentSettings",
                                Title="金流設定",
                                Controller="StoreSettings",
                                Action="PaymentSettings",
                                Icon="credit_card",
                            },
                            new JobMenu{
                                PageName="MarketingSettings",
                                Title="行銷活動",
                                Controller="StoreSettings",
                                Action="MarketingSettings",
                                Icon="confirmation_number",
                                Enable=false,
                                jobItemModels= new List<JobMenu> {
                                    new JobMenu{
                                        PageName="ProdAddition",
                                        Title = "商品加價購/滿額贈",
                                        IsView = false,
                                        Enable = false,
                                        PermissionMode = PermissionMode.Execute
                                    }
                                }
                            },
                            new JobMenu{
                                PageName="LogisticsSettings",
                                Title="物流設定",
                                Controller="StoreSettings",
                                Action="LogisticsSettings",
                                Icon="hand_package",
                            },
                            new JobMenu{
                                PageName="LogisticsBox",
                                Title="箱型設定",
                                Controller="StoreSettings",
                                Action="LogisticsBox",
                                Icon="box_edit"
                            }
                        }
                    },
                    new JobMenu{
                        PageName="CustSearch",
                        Title="搜尋設定",
                        Controller="SearchManagement",
                        Action="CustSearch",
                        Icon="search"
                    },
                    new JobMenu{
                        PageName="Layout",
                        Title="版型設定",
                        Controller="Template",
                        Icon="palette",
                        CollapseId="#Layout",
                        jobItemModels = new List<JobMenu>{
                            new JobMenu{
                                PageName="GlobalSettings",
                                Title="全站設定",
                                Controller="Template",
                                Action="GlobalSettings",
                                Icon="tune"
                            },
                            new JobMenu{
                                PageName="HeaderSettings",
                                Title="版頭設定",
                                Controller="Template",
                                Action="HeaderSettings",
                                Icon="toolbar"
                            },new JobMenu{
                                PageName="FooterSettings",
                                Title="頁尾設定",
                                Controller="Template",
                                Action="FooterSettings",
                                Icon="bottom_navigation"
                            }
                        }
                    },
                    new JobMenu{
                        PageName="MemberManagement",
                        Title="管理者管理",
                        Icon="people_alt",
                        CollapseId="#MemberManagement",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="ManagerList",
                                Title="管理者名單",
                                Controller="MemberManagement",
                                Action="ManagerList",
                                Icon=""
                            },new JobMenu{
                                PageName="UserData",
                                Title="個人資料修改",
                                Controller="MemberManagement",
                                Action="SelfData",
                                Icon="",
                            },
                            new JobMenu{
                                PageName="PowerCtrl",
                                Title="權限控制",
                                Controller="PowerManagement",
                                Action="Index",
                                Icon=""
                            }
                        }
                    },
                    new JobMenu{
                        PageName="SystemManagement",
                        Title="系統管理",
                        Icon="settings",
                        CollapseId="#SystemManagement",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="WebData",
                                Title="網站資料",
                                Controller="SystemManagement",
                                Action="Index",
                                Icon="wysiwyg",
                            },
                            new JobMenu{
                                PageName="SEO",
                                Title="SEO設定",
                                Controller="SystemManagement",
                                Action="SEO",
                                Icon="manage_search",
                            },
                            new JobMenu{
                                PageName="Theme",
                                Title="後台配色設定",
                                Controller="Theme",
                                Action="Index",
                                Icon="web"
                            },
                            new JobMenu{
                                PageName="AuditLogs",
                                Title="操作紀錄",
                                Controller="AuditLogs",
                                Action="Index",
                                Icon="psychology"
                            },
                            new JobMenu{
                                PageName="SMTP",
                                Title="SMTPServer",
                                Controller="StoreSettings",
                                Action="SMTPSettings",
                                Icon="forward_to_inbox"
                            },
                            new JobMenu{
                                PageName="GuideMode",
                                Title = "引導模式",
                                IsView = false,
                                Enable = false,
                                PermissionMode = PermissionMode.Execute
                            }
                        }
                    },
                    new JobMenu{
                        PageName="RemoteManagement",
                        Title="網站瀏覽報告",
                        Icon="manage_search",
                        CollapseId="#RemoteManagement",
                        jobItemModels= new List<JobMenu> {
                            new JobMenu{
                                PageName="RemoteAll",
                                Title="全站瀏覽數量",
                                Controller="Remote",
                                Action="Page",
                                Icon=""
                            },
                            new JobMenu{
                                PageName="RemotePage",
                                Title="頁面瀏覽數量",
                                Controller="Remote",
                                Action="Index",
                                Icon=""
                            },
                            new JobMenu
                            {
                                PageName="FlowSizesList",
                                Title="使用流量統計",
                                Controller="FlowSize",
                                Action="Index",
                                Icon=""
                            }
                        }
                    },
                    new JobMenu{
                        PageName="Dashboard",
                        Title="儀表板",
                        Controller="Dashboard",
                        Action="Index",
                        Icon="public",
                        CollapseId=""
                    },
                    new JobMenu{
                        PageName="NewsletterManagement",
                        Title="電子報管理",
                        Icon="mail",
                        CollapseId="#NewsletterManagement",
                        Enable = false,
                        jobItemModels= new List<JobMenu>{
                            new JobMenu{
                                PageName="Recipient",
                                Title="收件人設定",
                                Controller="Newsletter",
                                Action="Recipient",
                                Icon="",
                                Enable=false
                            },new JobMenu{
                                PageName="Newsletter",
                                Title="電子報內容設定",
                                Controller="Newsletter",
                                Action="Index",
                                Icon="",
                                Enable=false
                            }
                        }
                    },
                    new JobMenu{
                        PageName="TypographyTheme",
                        Title="版型主題",
                        Controller="Dashboard",
                        Action="Index",
                        Icon="palette",
                        CollapseId="",
                    }
                };

        public static JobMenu CreateKnowledgeDefinition() => new JobMenu {
                    PageName="AiSystemKnowledge", Title="系統認知", Controller="AiManagement", Action="Knowledge",
                    Icon="hub", CanVisble=true, CanUpdate=true
                };

        public static JobMenu CreateDiagnosticsDefinition() => new JobMenu
                {
                    PageName = "SystemDiagnostics",
                    Title = "系統檢測",
                    Icon = "fact_check",
                    CollapseId = "#SystemDiagnostics",
                    CanVisble = true,
                    jobItemModels = new List<JobMenu>
                    {
                        new JobMenu
                        {
                            PageName = "BackofficeFunctionTests",
                            Title = "後台功能測試",
                            Controller = "SystemDiagnostics",
                            Action = "Backoffice",
                            Icon = "admin_panel_settings",
                            CanVisble = true
                        },
                        new JobMenu
                        {
                            PageName = "PublicResourceTests",
                            Title = "前台圖片、連結檢測",
                            Controller = "SystemDiagnostics",
                            Action = "Public",
                            Icon = "public",
                            CanVisble = true
                        },
                        new JobMenu
                        {
                            PageName = "PublicFunctionTests",
                            Title = "前台功能檢測",
                            Controller = "SystemDiagnostics",
                            Action = "Functions",
                            Icon = "touch_app",
                            CanVisble = true
                        }
                    }
                };

        public async Task<Site> getMenus(bool includePlatformDiagnostics = false)
        {
            Site site = new Site
            {
                Title = await loginUserData.GetWebsiteName(),
                WebRootLink = await loginUserData.GetWebsiteUrl(),
                OrgName = await loginUserData.GetWebsiteOrgName(),
                Jobs = CreateFeatureDefinitions()
            };
            if (await loginUserData.IsPlatformAdministrator())
                site.Jobs.Single(j => j.PageName == "AiManagement").jobItemModels!.Insert(0, CreateKnowledgeDefinition());
            // Platform diagnostics are not customer-assignable website permissions.
            if (includePlatformDiagnostics && await loginUserData.IsPlatformAdministrator())
            {
                site.Jobs.Add(CreateDiagnosticsDefinition());
            }
            if (await loginUserData.isSystemUser())
            {
                var diagnostics = site.Jobs.FirstOrDefault(x => x.PageName == "SystemDiagnostics");
                if (diagnostics == null)
                {
                    diagnostics = CreateDiagnosticsDefinition();
                    diagnostics.jobItemModels!.Clear();
                    site.Jobs.Add(diagnostics);
                }
                diagnostics.jobItemModels!.Add(new JobMenu { PageName = "SecurityMonitoring", Title = "資安監控紀錄",
                    Controller = "SecurityMonitoring", Action = "Index", Icon = "security", CanVisble = true });
            }
            if (!await loginUserData.isSystemUser())
                site.Jobs.Single(j => j.PageName == "AiManagement").jobItemModels!.RemoveAll(j => j.PageName == "AiUsage");
            site.PageTitleMap = BuildPageTitleMap(site.Jobs);
            return site;
        }
        public async Task<Site> BuildAuthorizedSiteAsync(
            bool writeHttpContextItems = true,
            string? controllerName = null,
            string? actionName = null)
        {
            var site = await getMenus(includePlatformDiagnostics: true);

            await SetPower(site);
            await SetWebsite(site);
            await setUserJob(site, writeHttpContextItems, controllerName, actionName);

            return site;
        }
        public async Task<Site> BuildDiagnosticsScopeAsync(bool includePlatformDiagnostics = false)
        {
            var site = await getMenus(includePlatformDiagnostics);
            await SetWebsite(site);
            // Website feature grants must not override the edition ceiling.
            await SetPower(site);
            return site;
        }

        public async Task SetPower(Site site)
        {
            WebsiteLevelEnum level = await loginUserData.GetWebsiteLevel();

            var disabledPageNames = GetDisabledPageNamesByWebsiteLevel(level);

            if (disabledPageNames.Count == 0)
                return;

            var settings = disabledPageNames
                .Distinct()
                .Select(pageName => new JobMenu
                {
                    PageName = pageName,
                    Enable = false,
                    CanVisble = false,
                    CanUpdate = false,
                    CanRemove = false,
                    CanCreate = false
                })
                .ToList();

            SetJobs(site.Jobs, settings, allowOverwriteEnable: true);
        }
        internal static List<string> GetDisabledPageNamesByWebsiteLevel(WebsiteLevelEnum level)
        {
            var disabled = new HashSet<string>();

            AddGlobalDisabled(disabled);

            AddLowerLevelDisabled(disabled, level);

            AddHigherLevelDisabled(disabled, level);

            return disabled.ToList();
        }
        private static void AddGlobalDisabled(HashSet<string> disabled)
        {
            disabled.Add("TypographyTheme");
        }
        private static void AddLowerLevelDisabled(HashSet<string> disabled, WebsiteLevelEnum level)
        {
            DisableBelow(disabled, level, WebsiteLevelEnum.購物, new[]
            {
                "OrderManagement",
                "OrderList",
                "RevenueReport",
                "ManagerList",
                "StoreSettings",
                "CustSearch",
                "Report",
                "Bonus",
                "SaleQuantityStaging",
                "LogisticsSettings",
                "LogisticsBox"
            });

            DisableBelow(disabled, level, WebsiteLevelEnum.會員, new[]
            {
                "FreightSettings",
                "PaymentSettings",
                "BonusSettings",
                "MarketingSettings",
                "MemberSet"
            });

            DisableBelow(disabled, level, WebsiteLevelEnum.形象, new[]
            {
                "NewsletterManagement",
                "ProductManagement",
                "MemberData"
            });
        }
        private static void DisableBelow(
            HashSet<string> disabled,
            WebsiteLevelEnum currentLevel,
            WebsiteLevelEnum requiredLevel,
            IEnumerable<string> pageNames)
        {
            if (currentLevel >= requiredLevel)
                return;

            foreach (var pageName in pageNames)
                disabled.Add(pageName);
        }
        // 特例，低階版本有此功能，高階的沒有
        private static void AddHigherLevelDisabled(HashSet<string> disabled, WebsiteLevelEnum level)
        {
            // 高於「形象」等級就關閉的功能。
            // 例如：只允許簡約、形象使用，會員、購物不開放。
            DisableAbove(disabled, level, WebsiteLevelEnum.形象, Array.Empty<string>());
            // 高於「會員」等級就關閉的功能。
            // 例如：只允許簡約、形象、會員使用，購物不開放。
            DisableAbove(disabled, level, WebsiteLevelEnum.會員, Array.Empty<string>());
        }
        private static void DisableAbove(
            HashSet<string> disabled,
            WebsiteLevelEnum currentLevel,
            WebsiteLevelEnum maxAllowedLevel,
            IEnumerable<string> pageNames)
        {
            if (currentLevel <= maxAllowedLevel)
                return;

            foreach (var pageName in pageNames)
            {
                if (!string.IsNullOrWhiteSpace(pageName)) disabled.Add(pageName);
            }
        }
        public async Task SetWebsite(Site site)
        {
            var data = await permissionsAppService.GetWebsitePermissions();
            if (data != null)
            {
                List<JobMenu> jobs = new List<JobMenu>();
                data.ForEach(x =>
                {
                    string name = x.Name;
                    JobMenu? job = jobs.Find(e => e.PageName == name);
                    if (job == null)
                    {
                        job = new JobMenu
                        {
                            PageName = name,
                            Enable = x.IsGranted,
                        };
                        jobs.Add(job);
                    }
                });
                SetJobs(site.Jobs, jobs, allowOverwriteEnable: true);
            }
        }
        public async Task setUserJob(
            Site site,
            bool writeHttpContextItems = true,
            string? controllerName = null,
            string? actionName = null)
        {
            var userId = await loginUserData.GetUserId();
            var websiteId = await loginUserData.GetWebsiteId();
            ThePermission ThePermission = new ThePermission();
            BonusPermission bonusPermission = new BonusPermission();
            ThePermission.Initable = false;
            ThePermission.superManager = await permissionsAppService.IsPowerUserPermissions();
            ThePermission.systemManager = await loginUserData.isSystemUser();
            if (ThePermission.superManager)
            {
                GrantEnabledJobs(site.Jobs);
            }
            else
            {
                var data = await permissionsAppService.GetLoginUserPermissions();
                if (data != null)
                {
                    List<JobMenu> jobs = new List<JobMenu>();
                    data.ForEach(x =>
                    {
                        var jobSplit = x.Name.Split(".");
                        if (jobSplit.Length <= 1) return;
                        string name = jobSplit[0];
                        string type = jobSplit[1];
                        JobMenu? job = jobs.Find(e => e.PageName == name);
                        if (job == null)
                        {
                            job = new JobMenu
                            {
                                PageName = name
                            };
                            jobs.Add(job);
                        }
                        switch (type)
                        {
                            case "Execute":
                                job.CanExecute = x.IsGranted;
                                break;
                            case "View":
                                job.CanVisble = x.IsGranted;
                                break;
                            case "Edit":
                                job.CanUpdate = x.IsGranted;
                                break;
                            case "Create":
                                job.CanCreate = x.IsGranted;
                                break;
                            case "Delete":
                                job.CanRemove = x.IsGranted;
                                break;
                            default:
                                job.Enable = false;
                                break;
                        }
                    });
                    SetJobs(site.Jobs, jobs);
                }
            }
            if (ThePermission.systemManager)
            {
                var diagnostics = site.Jobs.FirstOrDefault(x => x.PageName == "SystemDiagnostics");
                var security = diagnostics?.jobItemModels?.FirstOrDefault(x => x.PageName == "SecurityMonitoring");
                if (diagnostics != null && security != null)
                {
                    diagnostics.Enable = diagnostics.CanVisble = true;
                    security.Enable = security.CanVisble = true;
                }
            }
            ApplyAiManagementBoundaries(site.Jobs);
            if (_httpContextAccessor.HttpContext != null)
            {
                string ControllerName = controllerName
                    ?? (_httpContextAccessor.HttpContext.Request.RouteValues["controller"] ?? "").ToString();

                string ActionName = actionName
                    ?? (_httpContextAccessor.HttpContext.Request.RouteValues["action"] ?? "").ToString();

                JobMenu? item = FindJob(site.Jobs, ControllerName, ActionName);
                JobMenu? Bonus = FindJob(site.Jobs, "BonusManagement", "Settings");
                if (Bonus != null)
                {
                    bonusPermission.CanExe = Bonus.Enable;
                    bonusPermission.CanEdit = Bonus.CanUpdate;
                }
                else
                {
                    bonusPermission.CanExe = false;
                    bonusPermission.CanEdit = false;
                }

                if (item != null)
                {
                    ThePermission.CanVisble = item.CanVisble;
                    ThePermission.CanUpdate = item.CanUpdate;
                    ThePermission.CanRemove = item.CanRemove;
                    ThePermission.CanCreate = item.CanCreate;
                }
                else
                {
                    ThePermission.CanVisble = false;
                    ThePermission.CanUpdate = false;
                    ThePermission.CanRemove = false;
                    ThePermission.CanCreate = false;
                }
            }
            ThePermission.Initable = true;

            if (writeHttpContextItems)
            {
                permissionStateStore.Set(websiteId, userId, ThePermission);
                permissionStateStore.Set(websiteId, userId, bonusPermission);

                var ctx = _httpContextAccessor.HttpContext ?? throw new InvalidOperationException("PermissionStateStore requires an active HttpContext.");
                SetExecutePermissions(ctx, site.Jobs);
                ctx.Items[CokerContextKeys.HasManySystem] = await websiteApplication.hasManySystem();
            }
        }
        public JobMenu? FindJob(List<JobMenu> jobs, string Controller, string Action)
        {
            foreach (var job in jobs)
            {
                if (job.Controller == Controller && job.Action == Action)
                    return job;

                if (job.jobItemModels == null || job.jobItemModels.Count == 0)
                    continue;

                var child = FindJob(job.jobItemModels, Controller, Action);
                if (child != null)
                    return child;
            }

            return null;
        }

        private static void GrantEnabledJobs(IEnumerable<JobMenu> jobs, bool ancestorsEnabled = true)
        {
            foreach (var job in jobs)
            {
                var effectiveEnabled = ancestorsEnabled && job.Enable;
                if (effectiveEnabled)
                {
                    if (job.PermissionMode == PermissionMode.Execute)
                    {
                        job.CanExecute = true;
                    }
                    else
                    {
                        job.CanRemove = true;
                        job.CanUpdate = true;
                        job.CanVisble = true;
                        job.CanCreate = true;
                    }
                }

                if (job.jobItemModels != null && job.jobItemModels.Count > 0)
                    GrantEnabledJobs(job.jobItemModels, effectiveEnabled);
            }
        }
        internal static void ApplyAiManagementBoundaries(IEnumerable<JobMenu> jobs)
        {
            var group = jobs.FirstOrDefault(j => j.PageName == "AiManagement");
            if (group?.jobItemModels == null) return;
            if (!group.Enable)
                foreach (var child in group.jobItemModels)
                {
                    child.CanVisble = child.CanUpdate = child.CanCreate = child.CanRemove = child.CanExecute = false;
                }
            // Existing child grants remain sufficient; an execute-only assistant must not create an empty menu.
            group.CanVisble = group.Enable && group.jobItemModels.Any(j => j.Enable && j.IsView && j.CanVisble);
        }

        private void SetJobs(List<JobMenu> jobs, List<JobMenu> settings, bool allowOverwriteEnable = false)
        {
            if (settings.Count == 0) return;

            jobs.ForEach(job =>
            {
                JobMenu? menu = settings.Find(e => e.PageName == job.PageName);

                if (menu != null)
                {
                    if (job.Enable || allowOverwriteEnable)
                    {
                        job.Enable = menu.Enable;

                        if (job.Enable)
                        {
                            job.CanExecute = menu.CanExecute;
                            job.CanVisble = menu.CanVisble;
                            job.CanUpdate = menu.CanUpdate;
                            job.CanRemove = menu.CanRemove;
                            job.CanCreate = menu.CanCreate;
                        }
                        else
                        {
                            job.CanExecute = false;
                            job.CanVisble = false;
                            job.CanUpdate = false;
                            job.CanRemove = false;
                            job.CanCreate = false;
                        }
                    }

                    settings.Remove(menu);
                }

                if (job.jobItemModels != null && job.jobItemModels.Count > 0)
                    SetJobs(job.jobItemModels, settings, allowOverwriteEnable);
            });
        }
        private static Dictionary<string, string> BuildPageTitleMap(List<JobMenu> jobs)
        {
            var map = new Dictionary<string, string>();

            AddPageTitleMap(map, jobs);

            return map;
        }

        private static void AddPageTitleMap(Dictionary<string, string> map, List<JobMenu> jobs)
        {
            foreach (var job in jobs)
            {
                if (!string.IsNullOrWhiteSpace(job.PageName) &&
                    !string.IsNullOrWhiteSpace(job.Title) &&
                    !map.ContainsKey(job.PageName))
                {
                    map.Add(job.PageName, job.Title);
                }

                if (job.jobItemModels != null && job.jobItemModels.Count > 0)
                    AddPageTitleMap(map, job.jobItemModels);
            }
        }

        private static void SetExecutePermissions(
            HttpContext httpContext,
            IEnumerable<JobMenu> jobs,
            bool ancestorsEnabled = true)
        {
            foreach (var job in jobs)
            {
                var effectiveEnabled = ancestorsEnabled && job.Enable;
                if (job.PermissionMode == PermissionMode.Execute)
                {
                    httpContext.Items[job.PageName] =
                        effectiveEnabled &&
                        job.CanExecute;
                }

                if (job.jobItemModels != null && job.jobItemModels.Count > 0)
                    SetExecutePermissions(httpContext, job.jobItemModels, effectiveEnabled);
            }
        }
    }
}
