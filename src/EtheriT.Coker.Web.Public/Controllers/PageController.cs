using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Advertise;
using EtheriT.Coker.Application.Authorization;
using EtheriT.Coker.Application.BonusManagement;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Permissions;
using EtheriT.Coker.Application.Search;
using EtheriT.Coker.Application.Shared.Advertise;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.Shared.BonusManagement;
using EtheriT.Coker.Application.Shared.Currency;
using EtheriT.Coker.Application.Shared.Directory;
using EtheriT.Coker.Application.Shared.Dto.Advertise;
using EtheriT.Coker.Application.Shared.Dto.Article;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Product;
using EtheriT.Coker.Application.Shared.Dto.enumType.Processor;
using EtheriT.Coker.Application.Shared.Dto.enumType.Template;
using EtheriT.Coker.Application.Shared.Dto.Files;
using EtheriT.Coker.Application.Shared.Dto.Freight;
using EtheriT.Coker.Application.Shared.Dto.HtmlContent;
using EtheriT.Coker.Application.Shared.Dto.Permissions;
using EtheriT.Coker.Application.Shared.Dto.Product;
using EtheriT.Coker.Application.Shared.Dto.Remote;
using EtheriT.Coker.Application.Shared.Dto.Search;
using EtheriT.Coker.Application.Shared.Dto.StoreSet;
using EtheriT.Coker.Application.Shared.Dto.TechnicalCertificate;
using EtheriT.Coker.Application.Shared.Dto.Templates;
using EtheriT.Coker.Application.Shared.Dto.ThirdParty;
using EtheriT.Coker.Application.Shared.Dto.WebMenu;
using EtheriT.Coker.Application.Shared.Freight;
using EtheriT.Coker.Application.Shared.HtmlContent;
using EtheriT.Coker.Application.Shared.i18n;
using EtheriT.Coker.Application.Shared.Product;
using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.Application.Shared.Remote;
using EtheriT.Coker.Application.Shared.TechnicalCertificate;
using EtheriT.Coker.Application.Shared.Templates;
using EtheriT.Coker.Application.Shared.ThirdParty;
using EtheriT.Coker.Application.StoreSet;
using EtheriT.Coker.Application.Templates;
using EtheriT.Coker.Application.Token;
using EtheriT.Coker.Web.Public.Models;
using EtheriT.Coker.Web.Public.Helpers;
using EtheriT.Coker.Web.Public.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.Extensions.Hosting;
using Newtonsoft.Json;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web;

namespace EtheriT.Coker.Web.Public.Controllers
{
    [AutoValidateAntiforgeryToken]
    [ServiceFilter(typeof(PageTimingFilter))]
    public class PageController : Controller
    {
        private readonly ILogger<PageController> _logger;
        private readonly IFreightAppService freightAppService;
        private readonly IThirdPartyAppService thirdPartyAppService;
        private readonly IWebMenuApplication webMenuApplication;
        private readonly IConfiguration Configuration;
        private readonly IWebsiteApplication websiteApplication;
        private readonly IArticleAppService articleAppService;
        private readonly IDirectoryAppService directoryAppService;
        private readonly IHtmlContentAppService htmlContentAppService;
        private readonly IProductAppService productAppService;
        private readonly ICustSearchAppService custSearchAppService;
        private readonly IStoreSetAppService storeSetAppService;
        private readonly IHttpContextAccessor httpContextAccessor;
        private readonly ITechnicalCertificateAppService technicalCertificateAppService;
        private readonly ITokenAppService tokenAppService;
        private readonly IAdvertiseAppService advertiseAppService;
        private readonly IFileUploadAppService fileUploadAppService;
        private readonly ITemplatesApplicationService templatesApplicationService;
        private readonly IFrontAccountAppService accountAppService;
        private readonly IPermissionsAppService permissionsAppService;
        private readonly IBonusManagementAppService bonusManagementAppService;
        private readonly StringHandler stringHandler;
        private readonly LoginUserData loginUserData;
        private readonly RemoteTrackingTokenService remoteTrackingTokenService;
        private readonly IHtmlProcessor htmlProcessor;
        private readonly IWebHostEnvironment _env;
        private readonly PageArtifactStore pageArtifacts;
        private readonly PreparedHtmlContent preparedHtml;

        private bool TryGetMenuRedirectUrl(string? linkUrl, out string redirectUrl)
        {
            redirectUrl = string.Empty;
            var target = linkUrl?.Trim();
            if (string.IsNullOrEmpty(target) || target.Any(char.IsControl) || target.Contains('\\'))
                return false;
            var current = new Uri($"{Request.Scheme}://{Request.Host}{Request.PathBase}{Request.Path}{Request.QueryString}");
            if (!Uri.TryCreate(current, target, out var destination) ||
                (destination.Scheme != Uri.UriSchemeHttp && destination.Scheme != Uri.UriSchemeHttps))
                return false;
            // A fragment-only link or an alias pointing to itself must not create a redirect loop.
            if (Uri.Compare(current, destination, UriComponents.SchemeAndServer | UriComponents.PathAndQuery,
                    UriFormat.UriEscaped, StringComparison.Ordinal) == 0)
                return false;
            redirectUrl = destination.GetLeftPart(UriPartial.Authority) == current.GetLeftPart(UriPartial.Authority)
                ? destination.PathAndQuery + destination.Fragment
                : destination.AbsoluteUri;
            return true;
        }

        public PageController(
            ILogger<PageController> logger,
            IFreightAppService freightAppService,
            IThirdPartyAppService thirdpartyAppService,
            IWebMenuApplication webMenuApplication,
            IConfiguration configuration,
            IWebsiteApplication websiteApplication,
            IArticleAppService articleAppService,
            IDirectoryAppService directoryAppService,
            IHtmlContentAppService htmlContentAppService,
            IProductAppService productAppService,
            IStoreSetAppService storeSetAppService,
            ICustSearchAppService custSearchAppService,
            IHttpContextAccessor httpContextAccessor,
            ITechnicalCertificateAppService technicalCertificateAppService,
            IAdvertiseAppService advertiseAppService,
            ITokenAppService tokenAppService,
            IBonusManagementAppService bonusManagementAppService,
            IFileUploadAppService fileUploadAppService,
            ITemplatesApplicationService templatesApplicationService,
            IFrontAccountAppService accountAppService,
            IPermissionsAppService permissionsAppService,
            StringHandler stringHandler,
            LoginUserData loginUserData,
            RemoteTrackingTokenService remoteTrackingTokenService,
            IHtmlProcessor htmlProcessor,
            IWebHostEnvironment env,
            PageArtifactStore pageArtifacts,
            PreparedHtmlContent preparedHtml
        )
        {
            this._logger = logger;
            this.freightAppService = freightAppService;
            this.thirdPartyAppService = thirdpartyAppService;
            this.webMenuApplication = webMenuApplication;
            this.Configuration = configuration;
            this.websiteApplication = websiteApplication;
            this.articleAppService = articleAppService;
            this.directoryAppService = directoryAppService;
            this.htmlContentAppService = htmlContentAppService;
            this.productAppService = productAppService;
            this.stringHandler = stringHandler;
            this.storeSetAppService = storeSetAppService;
            this.custSearchAppService = custSearchAppService;
            this.httpContextAccessor = httpContextAccessor;
            this.technicalCertificateAppService = technicalCertificateAppService;
            this.tokenAppService = tokenAppService;
            this.advertiseAppService = advertiseAppService;
            this.fileUploadAppService = fileUploadAppService;
            this.templatesApplicationService = templatesApplicationService;
            this.accountAppService = accountAppService;
            this.permissionsAppService = permissionsAppService;
            this.bonusManagementAppService = bonusManagementAppService;
            this.loginUserData = loginUserData;
            this.remoteTrackingTokenService = remoteTrackingTokenService;
            this.htmlProcessor = htmlProcessor;
            this._env = env;
            this.pageArtifacts = pageArtifacts;
            this.preparedHtml = preparedHtml;
        }
        private bool UseLegacyPathHandling(string website, string key, string option)
        {
            bool check = true;
            if (
                (!string.IsNullOrEmpty(website) && (website.IndexOf("..") >= 0 || website.IndexOf("//") >= 0)) ||
                (!string.IsNullOrEmpty(key) && (key.IndexOf("..") >= 0 || key.IndexOf("//") >= 0)) ||
                (!string.IsNullOrEmpty(option) && (option.IndexOf("..") >= 0 || option.IndexOf("//") >= 0))
            )
            {
                check = false;
            }
            return check;
        }
        public async Task<IActionResult> EmbedAsync(long id) {
            var orgName = await loginUserData.GetWebsiteOrgName();
            var o = await articleAppService.FindArticleOrgName(id);
            if (o.Success && !string.IsNullOrEmpty(o.Message)) orgName = o.Message;
            var resule = await IndexAsync(orgName, "search", "article", id);
            ViewData["VisibleHeader"] = false;
            ViewData["VisibleFooter"] = false;
            ViewData["Robots"] = "noindex, follow";
            ViewBag.ShowSwitchPage = false;
            return resule;
        }

        public async Task<IActionResult> IndexAsync(string? website, string? key, string? option, long? detailId, string? search = null)
        {
            async Task<IActionResult> MissingAsync()
            {
                if (!Middlewares.OldUrlHandler.HasQuery(Request) && await Middlewares.OldUrlHandler.HandleAsync(HttpContext))
                    return new EmptyResult();
                return NotFound();
            }
            if (!ModelState.IsValid)
                return await MissingAsync();
            if (string.IsNullOrEmpty(key)) key = "home";
            else if (string.IsNullOrEmpty(website) && !string.IsNullOrEmpty(key) && string.IsNullOrEmpty(option))
            {
                website = key;
                key = "home";
            }
            // MVC already URL-decodes route/query values; only decode our explicitly marked format once.
            if (string.Equals(key, "search", StringComparison.OrdinalIgnoreCase))
                search = EtheriT.Coker.Application.Shared.Search.SearchKeywordCodec.Decode(search);
            long id = detailId ?? 0;
            var rootSiteId = Configuration.GetValue<long>("WebConfig:SiteId");
            EtheriT.Coker.Application.Shared.Dto.Webs.DefaultDataDto defaultData;
            using (PageRequestTiming.Begin(HttpContext, "site-data"))
                defaultData = await websiteApplication.GetDefaultData(rootSiteId, website);
            if ((HttpMethods.IsGet(Request.Method) || HttpMethods.IsHead(Request.Method)) &&
                defaultData.Id == rootSiteId && !string.IsNullOrEmpty(website) &&
                !string.Equals(website, defaultData.OrgName, StringComparison.OrdinalIgnoreCase))
            {
                var target = await websiteApplication.ResolveMainWebsitePathAsync(
                    rootSiteId, Request.Path.ToUriComponent());
                if (target != null)
                    return LocalRedirectPermanent(
                        Request.PathBase.ToUriComponent() + target + Request.QueryString.ToUriComponent());
                if (Middlewares.OldUrlHandler.Eligible(Request)) return await MissingAsync();
            }
            // 網址明確寫了本站代號（/{org} 或 /{org}/home），才 301 到唯一的首頁網址；不認得的代號維持原本處理。
            var requestedHomeAlias = string.IsNullOrEmpty(option) &&
                string.Equals(website, defaultData.OrgName, StringComparison.OrdinalIgnoreCase);
            if (website != defaultData.OrgName) website = defaultData.OrgName;
            var siteId = defaultData.Id;
            if (requestedHomeAlias && string.Equals(key, "home", StringComparison.OrdinalIgnoreCase) &&
                (HttpMethods.IsGet(Request.Method) || HttpMethods.IsHead(Request.Method)))
            {
                // 首頁只保留一個網址：根站台為 /，其他站台為 /{org}。
                var homePath = siteId == rootSiteId ? "/" : "/" + Uri.EscapeDataString(website ?? string.Empty);
                var currentPath = Request.Path.ToUriComponent();
                if (!string.Equals(currentPath.TrimEnd('/'), homePath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                    return LocalRedirectPermanent(
                        Request.PathBase.ToUriComponent() + homePath + Request.QueryString.ToUriComponent());
            }
            using var setupTiming = PageRequestTiming.Begin(HttpContext, "page-setup");
            // 服務已回傳當次查詢建立的 DTO 清單，直接重用，避免 JSON 字串與第二份物件配置。
            var freight = (List<FreightDisplayDto>)(await freightAppService.GetDisplay()).Value!;
            var payment = (List<PaymentTypeItemOutputDto>)(await thirdPartyAppService.GetDisplayPayment()).Value!;
            var enterAds = (List<AdvertiseDisplayDto>)(await advertiseAppService.GetDisplay(defaultData.Id, 1, 1)).Value!;
            // 原本 JSON 轉換會略過 EditorHtml；前台顯示不需要保留編輯器來源內容。
            foreach (var ad in enterAds) ad.EditorHtml = null;
            var settings = await storeSetAppService.GetValuesByGroupsAsync(siteId,
                new long[] { 1, 2, 5, 7, SearchIndexRules.SiteSettingGroupId, CookieNoticeRules.SettingGroupId, SocialProfileRules.SettingGroupId }, new long[] { 7 });
            var SEO = settings[1];
            var siteNoIndex = SearchIndexRules.SiteNoIndex(settings[SearchIndexRules.SiteSettingGroupId].storeSetDetails?
                .Find(e => e.key == SearchIndexRules.SiteSettingKey)?.value);
            var SystemSet = settings[5];
            var MemberSet = settings[7];
            var GA4 = SEO.storeSetDetails?.Find(e => e.key == "GA4");
            var GoogleTranslate = SEO.storeSetDetails?.Find(e => e.key == "google.translate");
            var GTM = SEO.storeSetDetails?.Find(e => e.key == "GTM");
            var GoogleAds = SEO.storeSetDetails?.Find(e => e.key == "GoogleAds");
            var NoCopyItem = SystemSet.storeSetDetails?.Find(e => e.key == "NoCopy");
            var MemberRegister = string.Join(",", MemberSet.storeSetDetails?.Find(e => e.key == "MemberRegister")?.value ?? Enumerable.Empty<string>()) == "3";
            var membershipTerms = MemberSet.storeSetDetails?.Find(e => e.key == "membershipTerms");
            var privacyPolicy = MemberSet.storeSetDetails?.Find(e => e.key == "PrivacyPolicy");

            var StoreSet = settings[2];
            var storeBuyState = StoreSet.storeSetDetails?.Find(e => e.key == "storeBuyState");
            var storeMemo = StoreSet.storeSetDetails?.Find(e => e.key == "storeMemo");
            var linkMore = StoreSet.storeSetDetails?.Find(e => e.key == "linkMore");
            var prodCatalog = StoreSet.storeSetDetails?.Find(e => e.key == "prodCatalog");
            var productPageLayout = StoreSet.storeSetDetails?.Find(e => e.key == "ProductPageLayout");
            var priceOrder = StoreSet.storeSetDetails?.Find(e => e.key == "priceOrder");
            string? StoreSetText(string settingKey)
            {
                var values = StoreSet.storeSetDetails?.Find(e => e.key == settingKey)?.value;
                var text = values == null ? null : string.Join(",", values).Trim();
                return string.IsNullOrEmpty(text) ? null : text;
            }
            var priceCurrencySetting = StoreSet.storeSetDetails?.Find(e => e.key == "priceCurrency");
            var priceCurrency = CurrencyCatalog.Resolve(priceCurrencySetting?.value?.FirstOrDefault());
            var invoiceMode = StoreSet.storeSetDetails?
                .Find(e => e.key == "HasInvoice")?
                .value?
                .FirstOrDefault();
            if (invoiceMode != "EnabledInvoice" &&
                invoiceMode != "UniformIdOnly" &&
                invoiceMode != "DisabledInvoice")
            {
                invoiceMode = "EnabledInvoice";
            }
            var bonusSetting = await bonusManagementAppService.GetBonusSettingForEdit();
            List<string> Carrier = StoreSet.storeSetDetails?.Find(e => e.key == "ExtraInviiceCarrier")?.value ?? new List<string>();

            var shareImage = await fileUploadAppService.getImgFiles(new FileGetImgInputDto { Sid = siteId, Type = 13 });
            var template = await templatesApplicationService.GetDefaultTemplatesAsync(defaultData.Id);
            var globalSettings = await templatesApplicationService.GetGlobalSettingsForDisplayAsync(defaultData.Id);
            ViewBag.BackstageUrl = Configuration["BACKSTAGE_URL"] ?? Configuration.GetValue<string>("WebConfig:BackstageUrl");
            ViewBag.OAuthError = TempData["OAuthError"];
            ViewBag.OAuthSuccess = TempData["OAuthSuccess"];
            var orderPriceLowToHigh = priceOrder != null &&
                priceOrder.value != null &&
                priceOrder.value.Any() &&
                priceOrder.value.Contains("LtoH");
            ViewBag.priceOrder = orderPriceLowToHigh;
            ViewBag.PriceCurrencyCode = priceCurrency.Code;
            ViewBag.PriceCurrencySymbol = priceCurrency.Symbol;
            ViewBag.PriceCurrencyDecimalDigits = priceCurrency.DecimalDigits;
            ViewBag.MemberRegister = !MemberRegister;
            ViewBag.PrivacyPolicy = privacyPolicy != null && privacyPolicy.value != null && privacyPolicy.value.Any() ? string.Join(",", privacyPolicy.value) : "";
            ViewBag.InvoiceMode = invoiceMode;
            ViewBag.Carrier = Carrier;
            ViewBag.BonusEnabled = bonusSetting.BonusEnabled;
            ViewBag.ShowProductRecommendations = StoreSet.storeSetDetails?
                .Find(e => e.key == "ProductRecommendations")?
                .value?
                .Contains("Enabled") == true;
            var headerStyleView = defaultData.View;
            var configuredHeader = template?.templateSections.FirstOrDefault(e => e.sectionType == SectionTypeEnum.表頭);
            if (template != null && configuredHeader != null && !string.IsNullOrWhiteSpace(configuredHeader.ContentConfig))
            {
                headerStyleView = template.HeadType switch
                {
                    HeadTypeEnum.logo在左選單在右 => "Layout_8",
                    HeadTypeEnum.logo與Banner重疊 => "Layout_8",
                    _ => "Layout_7"
                };
            }
            ViewBag.HeaderLayoutClass = headerStyleView == "Layout_1" ? "layout-1-header" : "";
            if (string.IsNullOrEmpty(defaultData.Root) || !defaultData.Root.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                var request = HttpContext.Request;
                var baseUri = new Uri($"{request.Scheme}://{request.Host}/");
                var combinedUri = new Uri(baseUri, defaultData.Root);
                defaultData.Root = combinedUri.ToString();
            }
            RemoteInputDto remoteInputDto = new RemoteInputDto { FK_WebsiteId = siteId };
            if (defaultData.Id != siteId) foreach (var enterAd in enterAds) for (var i = 0; i < enterAd.FileLink.Count; i++) if (enterAd.FileLink[i].Link != null) enterAd.FileLink[i].Link = enterAd.FileLink[i].Link.Replace("upload", $"upload/{defaultData.OrgName}");
            PageViewModel model = new PageViewModel
            {
                id = id,
                orgName = defaultData.OrgName,
                search = search ?? "".Trim(),
                freightModels = freight,
                paymentModels = payment,
                enterAd = enterAds,
                layout = $"layout{defaultData.Layout_Type}",
                root = defaultData.Root,
                Level = defaultData.Level,
                locale = NormalizeApplicationLocale(defaultData.locale),
                token = httpContextAccessor.HttpContext.Request.Cookies["XSRF-TOKEN"],
                storeSet = new StoreSetFrontDto
                {
                    GA4 = (GA4 != null && GA4.value != null) ? String.Join(",", GA4.value!) : "",
                    GoogleAds = (GoogleAds != null && GoogleAds.value != null) ? String.Join(",", GoogleAds.value!) : "",
                    GoogleTranslate = (GoogleTranslate != null && GoogleTranslate.value != null) ? String.Join(",", GoogleTranslate.value!) : "",
                    GTM = (GTM != null && GTM.value != null) ? String.Join(",", GTM.value!) : "",
                    storeBuyState = (storeBuyState != null && storeBuyState.value != null) ? String.Join(",", storeBuyState.value!) : "",
                    storeMemo = (storeMemo != null && storeMemo.value != null) ? String.Join(",", storeMemo.value!) : "",
                    linkMore = (linkMore != null && linkMore.value != null) ? String.Join(",", linkMore.value!) : "",
                    prodCatalog = (prodCatalog != null && prodCatalog.value != null) ? String.Join(",", prodCatalog.value!) : "",
                    membershipTerms = (membershipTerms != null && membershipTerms.value != null) ? String.Join(",", membershipTerms.value!) : "",
                },
                GlobalSettings = globalSettings,
                IsProduction = _env.IsProduction()
            };
            string view;
            var htmlSanitizeSourceType = HtmlSanitizeSourceType.選單;
            if (new List<string> { "article" }.Contains(key.ToLower()) && long.TryParse(option, out id))
            {
                option = key;
            }
            model.option = key;
            ViewBag.option = model.option.ToLower();
            ViewBag.RouterName = ViewBag.option;
            ViewBag.membershipTerms = model.storeSet.membershipTerms;
            Console.WriteLine($"hasMembershipTerms：{(membershipTerms != null && membershipTerms.value != null)}");
            setupTiming.Dispose();
            GetFrontContenOutputDto? PageData =  null;
            ProductSeoDataDto? productSeoData = null;
            if (string.IsNullOrEmpty(option)) option = "";
            if (!UseLegacyPathHandling(website, key, option))
            {
                model.PageData = new GetFrontContenOutputDto { SiteName = L.get("PathError") };
                Response.StatusCode = 404;
                view = "../Error/NotFound";
            }
            else if (!string.IsNullOrEmpty(key))
            {
                PageData = await webMenuApplication.GetFrontConten(new GetFrontContenInputDto { key = key, siteId = defaultData.Id });
                // 找不到選單時，看是不是改過名的舊網址：301 到選單目前的網址（含 /product/{id} 等後段）。
                if (PageData.Id == 0 && (HttpMethods.IsGet(Request.Method) || HttpMethods.IsHead(Request.Method)))
                {
                    var renamedRoute = await webMenuApplication.ResolveRenamedRouteAsync(defaultData.Id, key);
                    var renamedPath = MenuRouteHistoryRules.ReplaceRoute(
                        Request.Path.ToUriComponent(), defaultData.OrgName, key, renamedRoute);
                    if (renamedPath != null)
                    {
                        // 301 預設會被瀏覽器記住；改回原名後若仍記著舊的 A→B，會與 B→A 互相跳轉。
                        // 跟舊網址對照一樣要求每次重新詢問，改名後立即生效。
                        Response.Headers.CacheControl = "no-cache";
                        return LocalRedirectPermanent(
                            Request.PathBase.ToUriComponent() + renamedPath + Request.QueryString.ToUriComponent());
                    }
                }
                switch (option.ToLower())
                {
                    case "article":
                        htmlSanitizeSourceType = HtmlSanitizeSourceType.文章;
                        remoteInputDto.FK_WebmenuId = PageData.Id;
                        model.MenuBread = await webMenuApplication.GetMenuBread(PageData.Id);
                        model.PageData = await articleAppService.GetFrontConten(new ArticleGetFrontContenInputDto
                        {
                            siteId = defaultData.Id,
                            articleId = id
                        });

                        // 只有外部連結的文章沒有內文，要先判斷轉址，不能直接當成 404。
                        var hasArticleRedirect = TryGetMenuRedirectUrl(model.PageData.LinkUrl, out var articleRedirectUrl);
                        if (model.PageData.Id == 0 || string.IsNullOrEmpty(model.PageData.Html) && !hasArticleRedirect)
                        {
                            Response.StatusCode = 404;
                            view = "../Error/NotFound";
                            break;
                        }

                        if (await IsFrontRoleDeniedAsync(model.PageData.Id, PermissionDetailsTypeEnum.文章會員))
                        {
                            Response.StatusCode = 401;
                            view = "../Error/Denied";
                            break;
                        }

                        if (hasArticleRedirect) return Redirect(articleRedirectUrl);

                        remoteInputDto.FK_ArticleId = model.PageData.Id;
                        model.ParentData = PageData;
                        model.PageData.PageView = "Article";
                        model.PageData.LayoutType = defaultData.Layout_Type;
                        model.PageData.holdPage = HoldPageNameEnum.Article;
                        ViewBag.option = option.ToLower();
                        if (key == "article")
                        {
                            model.PageData.VisibleHeader = true;
                            model.PageData.VisibleFooter = true;
                            model.PageData.VisibleTitle = true;
                        }
                        else
                        {
                            model.PageData.VisibleHeader = PageData.VisibleHeader;
                            model.PageData.VisibleFooter = PageData.VisibleFooter;
                            model.PageData.VisibleTitle = PageData.VisibleTitle;
                        }

                        if (string.IsNullOrEmpty(model.PageData.Html))
                        {
                            Response.StatusCode = 404;
                            view = "../Error/NotFound";
                        }
                        else view = "Index";
                        break;
                    case "product":
                        htmlSanitizeSourceType = HtmlSanitizeSourceType.商品;
                        ViewBag.IsProductDetail = true;
                        ViewBag.linkMore = model.storeSet.linkMore;
                        if (id != 0)
                        {
                            remoteInputDto.FK_WebmenuId = PageData.Id;
                            model.MenuBread = await webMenuApplication.GetMenuBread(PageData.Id);
                            model.PageData = await productAppService.GetFrontConten(new ProdGetFrontContenInputDto { siteId = defaultData.Id, prodId = id });
                            if (model.PageData.Id == 0)
                            {
                                Response.StatusCode = 404;
                                view = "../Error/NotFound";
                            }
                            else
                            {
                                remoteInputDto.FK_ProdId = model.PageData.Id;
                                model.ParentData = PageData;
                                model.PageData.PageView = "Product";
                                ViewBag.RouterName = "Product";
                                model.PageData.LayoutType = defaultData.Layout_Type;
                                model.PageData.holdPage = HoldPageNameEnum.Article;
                                ViewBag.option = option.ToLower();
                                if (key == "product")
                                {
                                    model.PageData.VisibleHeader = true;
                                    model.PageData.VisibleFooter = true;
                                    model.PageData.VisibleTitle = true;
                                }
                                else
                                {
                                    model.PageData.VisibleHeader = PageData.VisibleHeader;
                                    model.PageData.VisibleFooter = PageData.VisibleFooter;
                                    model.PageData.VisibleTitle = PageData.VisibleTitle;
                                }

                                // 商品網址統一為 /{org}/search/product/{id}，不帶分類；補上主分類頁，
                                // 讓頁面麵包屑與 BreadcrumbList 都是「首頁 → 分類 → 商品」。
                                if (ProductCategoryRules.NeedsCategory(key, model.MenuBread?.Count ?? 0))
                                {
                                    var categoryBread = await webMenuApplication.GetProductCategoryBread(defaultData.Id, model.PageData.Id);
                                    if (categoryBread != null)
                                    {
                                        model.MenuBread = categoryBread;
                                    }
                                }
                                model.MenuBread ??= new List<GetMenuBreadDto>();
                                model.MenuBread.Add(new GetMenuBreadDto
                                {
                                    Title = model.PageData.Title,
                                    Link = "",
                                });

                                productSeoData = await productAppService.GetSeoData(
                                    new ProdGetFrontContenInputDto
                                    {
                                        siteId = defaultData.Id,
                                        prodId = id
                                    },
                                    orderPriceLowToHigh);
                                var layoutKey = productPageLayout?.value?.FirstOrDefault();
                                if(layoutKey != null)
                                {
                                    view = $"ProductContent/{layoutKey}";
                                }
                                else
                                {
                                    view = "ProductContent/Layout_1";
                                }
                            }
                        }
                        else
                        {
                            model.PageData = new GetFrontContenOutputDto { SiteName = L.get("PathError") };
                            Response.StatusCode = 404;
                            view = "../Error/NotFound";
                        }
                        break;
                    case "techcert":
                        htmlSanitizeSourceType = HtmlSanitizeSourceType.技術證照;
                        remoteInputDto.FK_WebmenuId = PageData.Id;
                        model.MenuBread = await webMenuApplication.GetMenuBread(PageData.Id);
                        model.PageData = await technicalCertificateAppService.GetFrontConten(new TechCertGetFrontContenInputDto { siteId = defaultData.Id, TechCertId = id });
                        remoteInputDto.FK_TechCertId = model.PageData.Id;
                        model.ParentData = PageData;
                        model.PageData.PageView = "Techcert";
                        model.PageData.LayoutType = defaultData.Layout_Type;
                        model.PageData.holdPage = HoldPageNameEnum.TechCert;
                        if (key.ToLower() == "techvert")
                        {
                            model.PageData.VisibleHeader = true;
                            model.PageData.VisibleFooter = true;
                            model.PageData.VisibleTitle = true;
                        }
                        else
                        {
                            model.PageData.VisibleHeader = PageData.VisibleHeader;
                            model.PageData.VisibleFooter = PageData.VisibleFooter;
                            model.PageData.VisibleTitle = PageData.VisibleTitle;
                        }

                        if (model.PageData.Id <= 0 ||
                            (string.IsNullOrEmpty(model.PageData.Html) && string.IsNullOrEmpty(model.PageData.GeneratedHtmlSuffix)))
                        {
                            Response.StatusCode = 404;
                            view = "../Error/NotFound";
                        }
                        else view = "Index";
                        break;
                    case "privacy":
                        htmlSanitizeSourceType = HtmlSanitizeSourceType.頁面;
                        model.PageData = await websiteApplication.GetPrivacyConten(new GetFrontContenInputDto { key = key, siteId = defaultData.Id });
                        remoteInputDto.FK_WebmenuId = model.PageData.Id;
                        view = "Index";
                        break;
                    default:
                        ViewBag.option = key.ToLower();
                        if (key.ToLower() == "search")
                        {
                            model.PageData = PageData;
                            model.PageData.PageView = "Search";
                            model.PageData.CurrentUrl = "/Search";
                            remoteInputDto.FK_WebmenuId = model.PageData.Id;
                            model.PageData.Title = L.get("SiteSearch");
                            model.SearchPalameter = new FrontSearchPalameterDro
                            {
                                SearchId = SearchTargetIds.Normalize(id),
                                SearchText = search ?? "",
                                Class = await custSearchAppService.GetSearchList(defaultData.Id)
                            };
                            if (model.SearchPalameter.SearchId == SearchTargetIds.Default)
                            {
                                model.SearchPalameter.SearchId = model.SearchPalameter.Class.Exists(e => e.Id == SearchTargetIds.Product)
                                    ? SearchTargetIds.Product
                                    : SearchTargetIds.Article;
                            }
                            view = "CustSearch";

                            ViewBag.RouterName = "Search";
                            int c;
                            int.TryParse(model.layout.Replace("layout", ""), out c);
                            if (c != 0) model.PageData.LayoutType = c;
                        }
                        else if (key.ToLower() == "shoppingcar")
                        {
                            ViewData["prodCatalog"] = model.storeSet.prodCatalog;
                            ViewData["storeMemo"] = model.storeSet.storeMemo;
                            model.PageData = PageData;
                            remoteInputDto.FK_WebmenuId = model.PageData.Id;
                            view = "ShoppingCar";
                        }
                        else if (key.ToLower() == "member")
                        {
                            model.PageData = PageData;
                            model.PageData.CurrentUrl = "/Member";
                            remoteInputDto.FK_WebmenuId = model.PageData.Id;
                            ViewBag.RouterName = "Member";
                            view = "Member";
                        }
                        else if (key.ToLower() == "demosearch")
                        {
                            model.PageData = PageData;
                            remoteInputDto.FK_WebmenuId = model.PageData.Id;
                            model.PageData.Title = L.get("SiteSearch");
                            model.SearchPalameter = new FrontSearchPalameterDro
                            {
                                SearchId = id,
                                SearchText = search ?? "",
                                Class = await custSearchAppService.GetSearchList(defaultData.Id)
                            };
                            view = "Search";
                            int c;
                            int.TryParse(model.layout.Replace("layout", ""), out c);
                            if (c != 0) model.PageData.LayoutType = c;
                        }
                        // ProductDemo、Favorites、Catalog、ExhibitionCenter、Terms、ColumnarSearch 舊展示版型已移到 docs/legacy-demo-pages（僅供參考）；
                        // 網站自建同名選單頁時照一般頁面顯示，沒建則 404。
                        else
                        {
                            model.PageData = PageData;
                            // A menu with both a route and a destination is an alias, even without canvas HTML.
                            // Only handle the menu itself; product/article child routes keep their own content.
                            if (PageData.Id > 0 && string.IsNullOrEmpty(option) &&
                                TryGetMenuRedirectUrl(PageData.LinkUrl, out var redirectUrl))
                            {
                                if (await IsFrontRoleDeniedAsync(PageData.Id, PermissionDetailsTypeEnum.選單會員))
                                {
                                    Response.StatusCode = 401;
                                    view = "../Error/Denied";
                                    break;
                                }
                                return Redirect(redirectUrl);
                            }
                            model.ParentData = await webMenuApplication.GetParentConten(new GetFrontContenInputDto { key = key, siteId = defaultData.Id });
                            model.MenuBread = await webMenuApplication.GetMenuBread(model.PageData.Id);
                            model.PageData.LayoutType = defaultData.Layout_Type;
                            remoteInputDto.FK_WebmenuId = model.PageData.Id;

                            if (string.IsNullOrEmpty(model.PageData.Html))
                            {
                                Response.StatusCode = 404;
                                view = "../Error/NotFound";
                            }
                            else view = "Index";
                        }
                        break;
                }
                if (Response.StatusCode == 404 && !Middlewares.OldUrlHandler.HasQuery(Request)
                    && await Middlewares.OldUrlHandler.HandleAsync(HttpContext)) return new EmptyResult();
                if (key.ToLower() == "search")
                {
                    model.PageData.VisibleHeader = true;
                    model.PageData.VisibleFooter = true;
                    model.PageData.VisibleTitle = true;
                }
                if (view.IndexOf("Error/") < 0)
                {
                    model.SafeHtml = stringHandler.HtmlDecode(model.PageData?.Html ?? "");
                    model.SafeCss = model.PageData?.Css ?? "";
                    model.GeneratedHtmlSuffix = model.PageData?.GeneratedHtmlSuffix ?? "";
                    model.ParentSafeHtml = stringHandler.HtmlDecode(model.ParentData?.Html ?? "");
                    model.ParentSafeCss = model.ParentData?.Css ?? "";
                    model.HtmlSanitizeWebsiteId = defaultData.Id;
                    model.HtmlSanitizeSourceType = htmlSanitizeSourceType;
                    model.HtmlSanitizeSourceId = model.PageData?.Id ?? 0;
                    model.ParentHtmlSanitizeSourceId = model.ParentData?.Id ?? 0;
                    model.RewriteUploadPaths = rootSiteId != defaultData.Id;
                    model.UploadOrgName = defaultData.OrgName ?? "";
                    model.UploadParentOrgNames = defaultData.ParntOrgNames ?? "";
                }
            }
            else
            {
                view = "index";
            }
            ViewBag.HasFullBanner = Regex.IsMatch(
                $"{model.ParentSafeHtml} {model.SafeHtml}",
                "class\\s*=\\s*[\"'][^\"']*\\bfull-banner\\b[^\"']*[\"']",
                RegexOptions.IgnoreCase);
            ViewBag.HasShoppingCar = await webMenuApplication.checkHasShoppingCar(siteId);
            ViewBag.LoginEnable = await webMenuApplication.checkHasMember(siteId);
            ViewBag.RootId = await webMenuApplication.GetRootId(key);
            ViewBag.isLogin = false;
            ViewBag.SiteId = siteId;
            try
            {
                var tokenItem = await tokenAppService.CreateToken();
                if (tokenItem != null)
                {
                    ViewBag.isLogin = tokenItem.IsLogin;
                    if (ViewBag.BonusEnabled && ViewBag.isLogin) {
                        var tokenUUID = await tokenAppService.GetUUID();
                        var UUID = tokenAppService.GetUUID(tokenUUID);
                        var bonus = (await bonusManagementAppService.GetQueryFrontUsersTotalAvaliableBonus(new List<Guid> { UUID })).FirstOrDefault();
                        ViewBag.UserBonus = bonus != null ? bonus.TotalAvaliableBonus : 0;

                        ViewBag.MinOrderForRedemption = bonusSetting.MinOrderForRedemption; // 消費滿額開始紅利折抵
                        ViewBag.MaxRedemptionPercent = bonusSetting.MaxRedemptionPercent; // 折抵比例(%)
                        ViewBag.MaximumDiscount = bonusSetting.MaximumDiscount; // 單筆訂單紅利折抵上限，空值表示無限制
                        ViewBag.MinOrderForEarnPoints = bonusSetting.MinOrderForEarnPoints; // 消費買額可獲得紅利
                        ViewBag.RewardRatePercent = bonusSetting.RewardRatePercent; // 回饋比例
                        ViewBag.RewardCalculationType = (int)bonusSetting.RewardCalculationType; // 回饋計算方式
                        ViewBag.RewardFixedPoints = bonusSetting.RewardFixedPoints; // 固定回饋點數
                        ViewBag.RewardFixedPointsCumulative = bonusSetting.RewardFixedPointsCumulative; // 固定點數是否累計
                    }
                    if (ViewBag.isLogin)
                    {
                        ViewBag.UserLevel = await accountAppService.GetFrontUserLevelName();
                    }
                    if (PageData != null && view.IndexOf("Error/") < 0)
                    {
                        if (await IsFrontRoleDeniedAsync(PageData.Id, PermissionDetailsTypeEnum.選單會員))
                        {
                            Response.StatusCode = 401;
                            view = "../Error/Denied";
                        }
                    }
                }
                else throw new Exception();
            }
            catch(Exception e)
            {
                ViewBag.isLogin = false;
                ViewBag.LoginEnable = false;
            }

            ViewBag.RemoteTrackingToken = remoteTrackingTokenService.Protect(remoteInputDto);

			var pageCss = model.PageData!.Css ?? "";
            var parentCss = model.ParentData?.Css ?? "";
            if (model.RewriteUploadPaths)
            {
                pageCss = pageCss.Replace("background-image:url('/upload/", $"background-image:url('/upload/{defaultData.OrgName}/");
                parentCss = parentCss.Replace("background-image:url('/upload/", $"background-image:url('/upload/{defaultData.OrgName}/");
            }
            var isProductContentView = view.StartsWith("ProductContent/", StringComparison.OrdinalIgnoreCase);
            ViewBag.ProductContentCss = isProductContentView
                ? HttpUtility.HtmlEncode(pageCss)
                : string.Empty;
			ViewBag.Css = isProductContentView
                ? string.Empty
                : HttpUtility.HtmlEncode(pageCss);
            if (model.ParentData != null)
				ViewBag.Css += HttpUtility.HtmlEncode(parentCss);

			if (!string.IsNullOrEmpty(defaultData.Css))
				ViewBag.Css += HttpUtility.HtmlEncode(defaultData.Css);


            ViewData["OrgName"] = model.orgName;
            ViewData["Layout"] = model.layout;
            var isProductPage = string.Equals(
                model.PageData.PageView,
                "Product",
                StringComparison.OrdinalIgnoreCase);
            var isArticlePage = string.Equals(
                model.PageData.PageView,
                "Article",
                StringComparison.OrdinalIgnoreCase);
            var isTechnicalCertificatePage = string.Equals(
                model.PageData.PageView,
                "Techcert",
                StringComparison.OrdinalIgnoreCase);
            var isHomePage = !isProductPage && string.Equals(
                key,
                "home",
                StringComparison.OrdinalIgnoreCase);
            var isRootWebsite = siteId == rootSiteId;
            var resolvedSiteName = NormalizeStructuredDataText(model.PageData.SiteName) ??
                NormalizeStructuredDataText(defaultData.OrgName) ??
                Request.Host.Host;
            var parentMenuTitle = NormalizeStructuredDataText(PageData?.Title);
            var breadcrumbTitle = NormalizeStructuredDataText(
                model.MenuBread?
                    .LastOrDefault(e => !string.IsNullOrWhiteSpace(e.Title))?
                    .Title);
            var resolvedPageTitle = isHomePage
                ? resolvedSiteName
                : NormalizeStructuredDataText(model.PageData.Title) ??
                  parentMenuTitle ??
                  breadcrumbTitle ??
                  resolvedSiteName;
            model.PageData.SiteName = resolvedSiteName;
            model.PageData.Title = resolvedPageTitle;
            ViewData["SideName"] = resolvedSiteName;
            ViewData["PageName"] = resolvedPageTitle;
            var rendersInheritedHtml = string.Equals(
                    view,
                    "Index",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(
                    view,
                    "ShoppingCar",
                    StringComparison.OrdinalIgnoreCase);
            // 權限／登入檢查已完成；命中時讀取合併與 H1 分析產物，不再解析 HTML。
            var contentMainHeadingCount = 0;
            if (rendersInheritedHtml && !view.Contains("Error/", StringComparison.OrdinalIgnoreCase))
            {
                var prepared = await preparedHtml.GetAsync(model.UploadOrgName, siteId,
                    $"heading/{(int)model.HtmlSanitizeSourceType}/{model.HtmlSanitizeSourceId}/{model.ParentHtmlSanitizeSourceId}",
                    model.SafeHtml, model.ParentSafeHtml);
                contentMainHeadingCount = prepared.MainHeadingCount;
            }
            var viewHasOwnMainHeading = isProductPage ||
                view.Contains("Error/", StringComparison.OrdinalIgnoreCase);

            if (contentMainHeadingCount > 1)
            {
                _logger.LogWarning(
                    "Page {PageId} ({PageView}) contains {HeadingCount} H1 elements after inherited content composition.",
                    model.PageData.Id,
                    model.PageData.PageView,
                    contentMainHeadingCount);
            }

            ViewData["UseSiteTitleAsMainHeading"] = !viewHasOwnMainHeading &&
                contentMainHeadingCount == 0;
            ViewData["MainHeading"] = resolvedPageTitle;
            var canonicalPageUrl = BuildCanonicalPageUrl(model, isHomePage, isRootWebsite);
            var companyData = await websiteApplication.GetCompanyData(siteId);
            var siteOwnerName = NormalizeStructuredDataText(companyData?.Name) ??
                NormalizeStructuredDataText(model.PageData.SiteName) ??
                NormalizeStructuredDataText(defaultData.OrgName);
            ViewData["Author"] = siteOwnerName;
            ViewData["CopyrightOwner"] = siteOwnerName;
            var pageTagTitle = isHomePage ||
                               string.Equals(
                                   resolvedPageTitle,
                                   resolvedSiteName,
                                   StringComparison.OrdinalIgnoreCase)
                ? resolvedPageTitle
                : $"{resolvedPageTitle} - 【{resolvedSiteName}】";
            ViewBag.PageTagNameName = HttpUtility.HtmlAttributeEncode(pageTagTitle);
            using var seoTiming = PageRequestTiming.Begin(HttpContext, "seo-description");
            var seoDescription = await SeoMetaDescription.BuildAsync(
                htmlProcessor,
                model.PageData.Description,
                model.SafeHtml,
                defaultData.Description,
                resolvedPageTitle,
                model.locale,
                directoryIds => directoryAppService.GetSeoData(
                    directoryIds,
                    siteId),
                analyze => view.Contains("Error/", StringComparison.OrdinalIgnoreCase)
                    ? Task.FromResult(analyze()) : pageArtifacts.GetAsync(model.UploadOrgName, siteId,
                    $"seo/{(int)model.HtmlSanitizeSourceType}/{model.HtmlSanitizeSourceId}/{model.locale}",
                    [model.SafeHtml, resolvedPageTitle, model.locale], () => Task.FromResult(analyze()),
                    cached => cached.TextParts != null && cached.DirectoryIds != null));
            seoTiming.Dispose();
            ViewData["Description"] = seoDescription;
            using (PageRequestTiming.Begin(HttpContext, "catalog-prefill"))
                ViewBag.CatalogPrefill = await BuildCatalogPrefillAsync(model, view, siteId, defaultData.OrgName);
            // 分類頁：用伺服器端已查好的第一頁清單輸出 ItemList，不另外查詢。
            if (!isProductPage && !isArticlePage &&
                ViewBag.CatalogPrefill is List<CatalogPrefillItem> prefillItems && prefillItems.Count > 0)
            {
                var itemListRoot = new Uri(model.root.EndsWith("/", StringComparison.Ordinal) ? model.root : $"{model.root}/");
                var itemList = ItemListRules.Build(canonicalPageUrl, resolvedPageTitle,
                    prefillItems.SelectMany(item => item.Cards).Select(card => (card.Href, card.Title)), itemListRoot);
                if (itemList != null)
                {
                    RemoveNullStructuredDataValues(itemList);
                    ViewBag.ItemListStructuredDataJson = JsonConvert.SerializeObject(itemList, Formatting.None,
                        new JsonSerializerSettings
                        {
                            NullValueHandling = NullValueHandling.Ignore,
                            StringEscapeHandling = StringEscapeHandling.EscapeHtml
                        });
                }
            }
            ViewBag.GA4 = model.storeSet.GA4;
            ViewBag.GTM = model.storeSet.GTM;
            ViewBag.GoogleAds = model.storeSet.GoogleAds;
            var socialRootUri = new Uri(
                model.root.EndsWith("/", StringComparison.Ordinal)
                    ? model.root
                    : $"{model.root}/");
            var configuredShareImageUrl = ResolveStructuredDataImage(
                socialRootUri,
                shareImage?.FirstOrDefault()?.Link);
            ViewData["DefaultSocialImageUrl"] = configuredShareImageUrl;
            var trustedPageImageUrl = isProductPage ||
                                      isArticlePage ||
                                      isTechnicalCertificatePage
                ? ResolveStructuredDataImage(socialRootUri, model.PageData.ImageUrl)
                : null;
            ViewBag.ImageUrl = trustedPageImageUrl ?? configuredShareImageUrl ?? string.Empty;
            if (isHomePage)
            {
                var rootUri = new Uri(model.root.EndsWith("/", StringComparison.Ordinal) ? model.root : $"{model.root}/");
                var websiteData = (await websiteApplication.GetAllData(siteId))
                    .FirstOrDefault(e => e.Id == siteId);
                var organizationLogoUrl = ResolveStructuredDataImage(rootUri, websiteData?.Logo);
                var websiteStructuredData = BuildWebsiteStructuredData(
                    model.PageData.SiteName,
                    canonicalPageUrl,
                    seoDescription,
                    model.locale,
                    organizationLogoUrl,
                    websiteData?.Contact,
                    websiteData?.ContactMail,
                    companyData,
                    SocialProfileRules.Parse(settings.GetValueOrDefault(SocialProfileRules.SettingGroupId)?.storeSetDetails?
                        .Find(e => e.key == SocialProfileRules.SettingKey)?.value?.FirstOrDefault()));
                RemoveNullStructuredDataValues(websiteStructuredData);

                ViewBag.WebsiteStructuredDataWebsiteId = siteId;
                ViewBag.WebsiteStructuredDataJson = JsonConvert.SerializeObject(
                    websiteStructuredData,
                    Formatting.None,
                    new JsonSerializerSettings
                    {
                        NullValueHandling = NullValueHandling.Ignore,
                        StringEscapeHandling = StringEscapeHandling.EscapeHtml
                    });
            }
            if (isProductPage && productSeoData != null)
            {
                var rootUri = new Uri(model.root.EndsWith("/", StringComparison.Ordinal) ? model.root : $"{model.root}/");
                var productImageUrl = ResolveStructuredDataImage(
                    rootUri,
                    model.PageData.ImageUrl);

                // 運費與退貨政策：運費從一般運費方案帶出；退貨天數、說明頁、不可退貨標籤來自商店設定。
                var shippingPlans = ProductOfferPolicyRules.PlansForProduct(freight, productSeoData.LogisticsSettingIds);
                var noReturn = ProductOfferPolicyRules.IsNoReturn(
                    productSeoData.TagIds,
                    ProductOfferPolicyRules.ParseTagIds(StoreSetText(ProductOfferPolicyRules.NoReturnTagKey)));
                var returnPolicyUrl = ResolveSiteAbsoluteUrl(rootUri, StoreSetText(ProductOfferPolicyRules.ReturnPolicyUrlKey));
                var returnPolicy = ProductOfferPolicyRules.BuildReturnPolicy(
                    noReturn,
                    ProductOfferPolicyRules.ParseReturnDays(StoreSetText(ProductOfferPolicyRules.ReturnDaysKey)),
                    returnPolicyUrl,
                    shippingPlans);
                if (noReturn)
                {
                    // 不可退貨須在購買前清楚告知，商品頁固定顯示提示文字（不依賴 JS）。
                    ViewBag.ProductNoReturnNotice = StoreSetText(ProductOfferPolicyRules.NoReturnNoticeKey) ??
                        ProductOfferPolicyRules.DefaultNoReturnNotice;
                    ViewBag.ProductReturnPolicyUrl = returnPolicyUrl;
                }

                var productStructuredData = BuildProductStructuredData(
                    productSeoData,
                    canonicalPageUrl,
                    rootUri,
                    productImageUrl,
                    seoDescription,
                    priceCurrency.Code,
                    shippingPlans,
                    returnPolicy);
                RemoveNullStructuredDataValues(productStructuredData);

                ViewBag.ProductStructuredDataProductId = productSeoData.Id;
                // 商品頁版型用同一份公開資料預先輸出簡介、料號、售價與庫存，JS 載入後再覆蓋為完整互動內容。
                ViewBag.ProductSeoData = productSeoData;
                // 只有品牌標籤（不含網站預設品牌）才在商品標題加品牌連結。
                // 連結用「品牌正式名稱」搜尋，而非標籤名稱：同一品牌常分成多個標籤（如「Bigboi 吹風設備」「Bigboi 洗車設備」），
                // 用標籤名稱只會找到其中一個標籤的商品；商品搜尋本身會比對標籤名稱，所以品牌名稱能涵蓋該品牌所有標籤。
                ViewBag.ProductBrandHref = productSeoData.Brand.Source == ProductBrandSourceEnum.Tag &&
                                           !string.IsNullOrWhiteSpace(productSeoData.Brand.Name)
                    ? "/" + ProductBrandRules.TagSearchPath(defaultData.OrgName, productSeoData.Brand.Name!.Trim())
                    : null;
                // 頁面上的主圖用站內相對路徑（與 JS 載入後相同），避免本機或子站使用正式網域的絕對網址而載入失敗。
                ViewBag.ProductImageUrl = model.PageData.ImageUrl;
                ViewBag.ProductStructuredDataJson = JsonConvert.SerializeObject(
                    productStructuredData,
                    Formatting.None,
                    new JsonSerializerSettings
                    {
                        NullValueHandling = NullValueHandling.Ignore,
                        StringEscapeHandling = StringEscapeHandling.EscapeHtml
                    });
            }
            if (isArticlePage)
            {
                var rootUri = new Uri(model.root.EndsWith("/", StringComparison.Ordinal) ? model.root : $"{model.root}/");
                var websiteData = (await websiteApplication.GetAllData(siteId))
                    .FirstOrDefault(e => e.Id == siteId);
                var articleImageUrl = ResolveStructuredDataImage(rootUri, model.PageData.ImageUrl);
                var organizationLogoUrl = ResolveStructuredDataImage(rootUri, websiteData?.Logo);
                var organizationUrl = BuildHomePageUrl(rootUri, model.orgName, isRootWebsite);
                var articleStructuredData = BuildArticleStructuredData(
                    model.PageData,
                    canonicalPageUrl,
                    siteOwnerName,
                    organizationUrl,
                    articleImageUrl,
                    organizationLogoUrl,
                    seoDescription,
                    model.locale);
                RemoveNullStructuredDataValues(articleStructuredData);

                ViewBag.ArticleStructuredDataArticleId = model.PageData.Id;
                ViewBag.ArticleStructuredDataJson = JsonConvert.SerializeObject(
                    articleStructuredData,
                    Formatting.None,
                    new JsonSerializerSettings
                    {
                        NullValueHandling = NullValueHandling.Ignore,
                        StringEscapeHandling = StringEscapeHandling.EscapeHtml
                    });
            }
            // 麵包屑的首頁連結直接指向首頁網址（主站 /、子站 /{org}），不再經過 /{org}/home 的 301。
            if (model.MenuBread != null)
            {
                var homePath = isRootWebsite || string.IsNullOrWhiteSpace(model.orgName)
                    ? "/"
                    : $"/{model.orgName.Trim().Trim('/')}";
                foreach (var crumb in model.MenuBread)
                {
                    if (IsHomeAliasPath(crumb.Link, model.orgName)) crumb.Link = homePath;
                }
            }

            if (!isHomePage)
            {
                var breadcrumbRootUri = new Uri(
                    model.root.EndsWith("/", StringComparison.Ordinal)
                        ? model.root
                        : $"{model.root}/");
                var breadcrumbStructuredData = BuildBreadcrumbStructuredData(
                    model.MenuBread,
                    model.PageData.Title,
                    canonicalPageUrl,
                    breadcrumbRootUri,
                    BuildHomePageUrl(breadcrumbRootUri, model.orgName, isRootWebsite),
                    model.orgName,
                    model.PageData.PageView is "Article" or "Techcert");
                if (breadcrumbStructuredData != null)
                {
                    RemoveNullStructuredDataValues(breadcrumbStructuredData);
                    ViewBag.BreadcrumbStructuredDataPageType = model.PageData.PageView;
                    ViewBag.BreadcrumbStructuredDataPageId = model.PageData.Id;
                    ViewBag.BreadcrumbStructuredDataJson = JsonConvert.SerializeObject(
                        breadcrumbStructuredData,
                        Formatting.None,
                        new JsonSerializerSettings
                        {
                            NullValueHandling = NullValueHandling.Ignore,
                            StringEscapeHandling = StringEscapeHandling.EscapeHtml
                        });
                }
            }
            var faqContentHtml = (rendersInheritedHtml || isProductContentView) &&
                                 !view.Contains("Error/", StringComparison.OrdinalIgnoreCase)
                // Only mark up the current page's FAQs. Inherited parent content can
                // appear on many child pages and would create duplicate FAQ markup.
                ? model.SafeHtml
                : string.Empty;
            var faqJson = string.IsNullOrWhiteSpace(faqContentHtml) ? string.Empty
                : await pageArtifacts.GetAsync(model.UploadOrgName, siteId,
                    $"faq/{(int)model.HtmlSanitizeSourceType}/{model.HtmlSanitizeSourceId}/{model.locale}",
                    [faqContentHtml, canonicalPageUrl], () =>
                    {
                        var faq = BuildFaqStructuredData(htmlProcessor, faqContentHtml, canonicalPageUrl);
                        return Task.FromResult(faq == null ? string.Empty : JsonConvert.SerializeObject(
                            faq, Formatting.None, new JsonSerializerSettings
                            {
                                NullValueHandling = NullValueHandling.Ignore,
                                StringEscapeHandling = StringEscapeHandling.EscapeHtml
                            }));
                    });
            if (!string.IsNullOrEmpty(faqJson))
            {
                ViewBag.FaqStructuredDataPageId = model.PageData.Id;
                ViewBag.FaqStructuredDataJson = faqJson;
            }
            ViewBag.NoCopy = _env.IsProduction() && NoCopyItem != null && NoCopyItem.value != null && NoCopyItem.value.Count > 0 && NoCopyItem.value[0] == "1" ? "no-right-click" : "";
            ViewData["google.translate"] = model.storeSet.GoogleTranslate;
            ViewData["CurrentUrl"] = model.PageData.CurrentUrl;
            ViewData["CanonicalUrl"] = canonicalPageUrl;
            ViewData["OpenGraphType"] = isArticlePage ? "article" : "website";
            ViewData["OpenGraphUrl"] = canonicalPageUrl;
            if (isArticlePage)
            {
                ViewData["ArticlePublishedTime"] = FormatStructuredDataDate(
                    model.PageData.CreationTime);
                ViewData["ArticleModifiedTime"] = FormatStructuredDataDate(
                    model.PageData.LastModificationTime ?? model.PageData.CreationTime);
            }
            ViewData["Root"] = model.root;
            ViewData["VisibleHeader"] = model.PageData.VisibleHeader;
            ViewData["VisibleFooter"] = model.PageData.VisibleFooter;
            ViewData["XSRF-TOKEN"] = model.token;
            ViewData["Locale"] = model.locale;
            ViewData["HtmlLocale"] = NormalizeStructuredDataLocale(model.locale);
            ViewData["PageView"] = model.PageData.PageView;
            ViewData["Robots"] = SearchIndexRules.PageDirective(
                siteNoIndex, model.PageData.NoIndex, model.PageData.PageView, view);
            if (ViewData["Robots"] is string robotsDirective)
                Response.Headers["X-Robots-Tag"] = robotsDirective;
            ViewData["Id"] = model.PageData.Id;
            ViewData["bodyClass"] = model.option?.ToLower() == "home" ? model.option.ToLower() : "page";
            var nonce = HttpContext.Items["CSPNonce"] as string;
            ViewBag.SearchWord = JsonConvert.SerializeObject(search);
            ViewBag.Nonce = nonce;
            ViewData["nonce"] = nonce;
            ViewBag.storeBuyState = model.storeSet.storeBuyState ?? "noPay";
            ViewBag.IsProduction = model.IsProduction;
            ViewBag.ShowSwitchPage = true;
            switch (model.Level)
            {
                case WebsiteLevelEnum.會員:
                    ViewBag.ShoppingEnable = false;
                    break;
                case WebsiteLevelEnum.購物:
                    ViewBag.ShoppingEnable = true;
                    break;
                default:
                    ViewBag.LoginEnable = false;
                    ViewBag.ShoppingEnable = false;
                    break;
            }
            // 需在網站等級調整完會員與購物狀態後判斷
            ViewBag.ShowCookieNotice = CookieNoticeRules.ShouldShow(
                settings[CookieNoticeRules.SettingGroupId].storeSetDetails?
                    .Find(e => e.key == CookieNoticeRules.SettingKey)?.value,
                hasMember: (bool)(ViewBag.LoginEnable == true),
                hasShopping: (bool)(ViewBag.ShoppingEnable == true) && (bool)(ViewBag.HasShoppingCar == true),
                hasTracking: !string.IsNullOrWhiteSpace(model.storeSet.GA4)
                    || !string.IsNullOrWhiteSpace(model.storeSet.GTM)
                    || !string.IsNullOrWhiteSpace(model.storeSet.GoogleAds));
            switch (Response.StatusCode)
            {
                case 401:
                    ViewData["VisibleHeader"] = true;
                    ViewData["VisibleFooter"] = true;
                    return View(view);
                case 404:
                    ViewData["VisibleHeader"] = true;
                    ViewData["VisibleFooter"] = true;
                    return View(view);
                default:
                    return View(view, model);
            }
        }

        private static Dictionary<string, object?> BuildProductStructuredData(
            ProductSeoDataDto product,
            string canonicalUrl,
            Uri rootUri,
            string? productImageUrl,
            string? description,
            string priceCurrency,
            IReadOnlyCollection<FreightDisplayDto> shippingPlans,
            Dictionary<string, object?>? returnPolicy)
        {
            var hasCompleteVariants = product.Variants.Count > 1 &&
                product.Variants.All(e => e.Options.Count > 0);
            // 品牌：品牌標籤 → 網站預設品牌；衝突或未設定時不輸出（brand 為建議欄位，非必填）。
            var brand = string.IsNullOrWhiteSpace(product.Brand?.Name)
                ? null
                : new Dictionary<string, object?>
                {
                    ["@type"] = "Brand",
                    ["name"] = product.Brand!.Name!.Trim()
                };
            if (!hasCompleteVariants)
            {
                return new Dictionary<string, object?>
                {
                    ["@context"] = "https://schema.org",
                    ["@type"] = "Product",
                    ["@id"] = $"{canonicalUrl}#product",
                    ["name"] = product.Title,
                    ["url"] = canonicalUrl,
                    ["description"] = description,
                    ["image"] = productImageUrl == null ? null : new[] { productImageUrl },
                    ["sku"] = NormalizeStructuredDataSku(product.ItemNo),
                    ["brand"] = brand,
                    ["offers"] = product.PublicPrice.HasValue
                        ? BuildProductOffer(
                            canonicalUrl,
                            product.PublicPrice.Value,
                            product.IsAvailable,
                            priceCurrency,
                            shippingPlans,
                            returnPolicy)
                        : null
                };
            }

            var variantSemanticValues = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var hasVariant = new List<Dictionary<string, object?>>();
            foreach (var variant in product.Variants)
            {
                var variantUrl = $"{canonicalUrl}?psid={variant.StockId.ToString(CultureInfo.InvariantCulture)}";
                var optionValues = variant.Options
                    .Select(e => e.Value?.Trim())
                    .Where(e => !string.IsNullOrWhiteSpace(e))
                    .Select(e => e!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var optionDescription = string.Join(
                    "、",
                    variant.Options
                        .Where(e => !string.IsNullOrWhiteSpace(e.Value))
                        .Select(e => string.IsNullOrWhiteSpace(e.TypeName)
                            ? e.Value.Trim()
                            : $"{e.TypeName.Trim()}：{e.Value.Trim()}"));
                var variantImageUrl = ResolveStructuredDataImage(rootUri, variant.ImageUrl) ?? productImageUrl;
                var variantData = new Dictionary<string, object?>
                {
                    ["@type"] = "Product",
                    ["@id"] = $"{variantUrl}#product",
                    ["name"] = optionValues.Count == 0
                        ? product.Title
                        : $"{product.Title}－{string.Join("／", optionValues)}",
                    ["url"] = variantUrl,
                    ["description"] = string.IsNullOrWhiteSpace(optionDescription)
                        ? description
                        : string.IsNullOrWhiteSpace(description)
                            ? optionDescription
                            : $"{description}；{optionDescription}",
                    ["image"] = variantImageUrl == null ? null : new[] { variantImageUrl },
                    ["sku"] = NormalizeStructuredDataSku(variant.SubItemNo),
                    ["brand"] = brand,
                    ["offers"] = BuildProductOffer(
                        variantUrl,
                        variant.PublicPrice,
                        variant.IsAvailable,
                        priceCurrency,
                        shippingPlans,
                        returnPolicy)
                };

                foreach (var option in variant.Options)
                {
                    var semanticProperty = ApplyVariantSemanticProperty(variantData, option);
                    if (semanticProperty.HasValue)
                    {
                        if (!variantSemanticValues.TryGetValue(
                            semanticProperty.Value.PropertyUrl,
                            out var values))
                        {
                            values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            variantSemanticValues[semanticProperty.Value.PropertyUrl] = values;
                        }
                        values.Add(semanticProperty.Value.Value);
                    }
                }

                hasVariant.Add(variantData);
            }

            var variesBy = variantSemanticValues
                .Where(e => e.Value.Count > 1)
                .Select(e => e.Key)
                .ToArray();

            return new Dictionary<string, object?>
            {
                ["@context"] = "https://schema.org",
                ["@type"] = "ProductGroup",
                ["@id"] = $"{canonicalUrl}#product-group",
                ["name"] = product.Title,
                ["url"] = canonicalUrl,
                ["description"] = description,
                ["image"] = productImageUrl == null ? null : new[] { productImageUrl },
                ["brand"] = brand,
                ["productGroupID"] = $"product-{product.Id.ToString(CultureInfo.InvariantCulture)}",
                ["variesBy"] = variesBy.Length == 0 ? null : variesBy,
                ["hasVariant"] = hasVariant
            };
        }

        private static Dictionary<string, object?> BuildArticleStructuredData(
            GetFrontContenOutputDto article,
            string canonicalUrl,
            string? organizationName,
            string organizationUrl,
            string? articleImageUrl,
            string? organizationLogoUrl,
            string? description,
            string? locale)
        {
            var resolvedOrganizationName = NormalizeStructuredDataText(organizationName) ??
                NormalizeStructuredDataText(article.SiteName);
            var organizationId = $"{organizationUrl.TrimEnd('/')}#organization";
            var organization = new Dictionary<string, object?>
            {
                ["@type"] = "Organization",
                ["@id"] = organizationId,
                ["name"] = resolvedOrganizationName,
                ["url"] = organizationUrl
            };
            var publisher = new Dictionary<string, object?>(organization)
            {
                ["logo"] = organizationLogoUrl == null
                    ? null
                    : new Dictionary<string, object?>
                    {
                        ["@type"] = "ImageObject",
                        ["url"] = organizationLogoUrl
                    }
            };

            var articleData = new Dictionary<string, object?>
            {
                ["@context"] = "https://schema.org",
                ["@type"] = "Article",
                ["@id"] = $"{canonicalUrl}#article",
                ["mainEntityOfPage"] = new Dictionary<string, object?>
                {
                    ["@type"] = "WebPage",
                    ["@id"] = canonicalUrl
                },
                ["url"] = canonicalUrl,
                ["headline"] = article.Title,
                ["description"] = description,
                ["image"] = articleImageUrl == null ? null : new[] { articleImageUrl },
                ["datePublished"] = FormatStructuredDataDate(article.CreationTime),
                ["dateModified"] = FormatStructuredDataDate(
                    article.LastModificationTime ?? article.CreationTime),
                ["author"] = organization,
                ["publisher"] = publisher,
                ["inLanguage"] = NormalizeStructuredDataLocale(locale)
            };

            // schema.org 的 Event 必須有 startDate，只有結束日期時不輸出活動資料
            if (!article.EventStartDate.HasValue)
            {
                return articleData;
            }

            var eventData = new Dictionary<string, object?>
            {
                ["@type"] = "Event",
                ["@id"] = $"{canonicalUrl}#event",
                ["name"] = article.Title,
                ["description"] = description,
                ["image"] = articleImageUrl == null ? null : new[] { articleImageUrl },
                ["url"] = canonicalUrl,
                ["startDate"] = article.EventStartDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["endDate"] = article.EventEndDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["eventStatus"] = "https://schema.org/EventScheduled",
                ["organizer"] = organization,
                ["inLanguage"] = NormalizeStructuredDataLocale(locale)
            };

            articleData.Remove("@context");
            return new Dictionary<string, object?>
            {
                ["@context"] = "https://schema.org",
                ["@graph"] = new object[] { articleData, eventData }
            };
        }

        private static string? FormatStructuredDataDate(DateTime? value)
        {
            if (!value.HasValue)
            {
                return null;
            }

            var dateTime = value.Value;
            var dateTimeOffset = dateTime.Kind switch
            {
                DateTimeKind.Utc => new DateTimeOffset(dateTime, TimeSpan.Zero),
                DateTimeKind.Local => new DateTimeOffset(dateTime),
                _ => new DateTimeOffset(dateTime, TimeZoneInfo.Local.GetUtcOffset(dateTime))
            };
            return dateTimeOffset.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        }

        private static string NormalizeApplicationLocale(string? locale)
        {
            var candidate = locale?.Trim().Replace('_', '-');
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return "zh-tw";
            }

            try
            {
                return CultureInfo.GetCultureInfo(candidate).Name.ToLowerInvariant();
            }
            catch (CultureNotFoundException)
            {
                return "zh-tw";
            }
        }

        private static string NormalizeStructuredDataLocale(string? locale)
            => CultureInfo.GetCultureInfo(NormalizeApplicationLocale(locale)).Name;

        private static Dictionary<string, object?> BuildWebsiteStructuredData(
            string? siteName,
            string canonicalUrl,
            string? description,
            string? locale,
            string? organizationLogoUrl,
            string? publicContactName,
            string? publicContactEmail,
            EtheriT.Coker.Application.Company.CompanyDto? company,
            IReadOnlyList<string>? sameAs = null)
        {
            var organizationId = $"{canonicalUrl}#organization";
            var websiteId = $"{canonicalUrl}#website";
            var normalizedLocale = NormalizeStructuredDataLocale(locale);
            var hasCompany = company != null && !string.IsNullOrWhiteSpace(company.Name);
            var graph = new List<object>();

            if (hasCompany)
            {
                var contactName = NormalizeStructuredDataText(publicContactName);
                var email = NormalizeStructuredDataText(publicContactEmail);
                graph.Add(new Dictionary<string, object?>
                {
                    ["@type"] = "Organization",
                    ["@id"] = organizationId,
                    ["name"] = company.Name.Trim(),
                    ["alternateName"] = string.Equals(
                        company.Name.Trim(),
                        siteName?.Trim(),
                        StringComparison.OrdinalIgnoreCase)
                            ? null
                            : NormalizeStructuredDataText(siteName),
                    ["url"] = canonicalUrl,
                    ["description"] = description,
                    ["logo"] = organizationLogoUrl,
                    ["taxID"] = NormalizeStructuredDataText(company.TaxID),
                    ["email"] = email,
                    ["address"] = BuildCompanyStructuredAddress(company),
                    ["sameAs"] = sameAs is { Count: > 0 } ? sameAs : null,
                    ["contactPoint"] = contactName == null && email == null
                        ? null
                        : new Dictionary<string, object?>
                        {
                            ["@type"] = "ContactPoint",
                            ["name"] = contactName,
                            ["email"] = email
                        }
                });
            }

            graph.Add(new Dictionary<string, object?>
            {
                ["@type"] = "WebSite",
                ["@id"] = websiteId,
                ["name"] = siteName,
                ["url"] = canonicalUrl,
                ["description"] = description,
                ["inLanguage"] = normalizedLocale,
                ["publisher"] = hasCompany
                    ? new Dictionary<string, object?>
                    {
                        ["@id"] = organizationId
                    }
                    : null
            });

            return new Dictionary<string, object?>
            {
                ["@context"] = "https://schema.org",
                ["@graph"] = graph
            };
        }

        private static Dictionary<string, object?>? BuildCompanyStructuredAddress(
            EtheriT.Coker.Application.Company.CompanyDto company)
        {
            var address = new EtheriT.Coker.Application.Company.CompanyAddressInput
            {
                Address = company.Address, AddressCountry = company.AddressCountry,
                AddressRegion = company.AddressRegion, AddressLocality = company.AddressLocality,
                PostalCode = company.PostalCode, StreetAddress = company.StreetAddress
            };
            EtheriT.Coker.Application.Company.CompanyAddress.PrepareDisplay(address);
            if (string.IsNullOrWhiteSpace(address.Address) && string.IsNullOrWhiteSpace(address.StreetAddress)) return null;
            var result = new Dictionary<string, object?>
            {
                ["@type"] = "PostalAddress",
                ["streetAddress"] = string.IsNullOrWhiteSpace(address.AddressCountry)
                    ? address.Address : NormalizeStructuredDataText(address.StreetAddress)
            };
            if (!string.IsNullOrWhiteSpace(address.AddressCountry))
            {
                result["addressCountry"] = address.AddressCountry;
                result["addressRegion"] = NormalizeStructuredDataText(address.AddressRegion);
                result["addressLocality"] = NormalizeStructuredDataText(address.AddressLocality);
                result["postalCode"] = NormalizeStructuredDataText(address.PostalCode);
            }
            return result;
        }

        private static string? NormalizeStructuredDataText(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static string? NormalizeStructuredDataSku(string? sku)
        {
            if (string.IsNullOrWhiteSpace(sku))
            {
                return null;
            }

            return Regex.Replace(sku.Trim(), @"\s+", "-");
        }


        /// <summary>
        /// 分類頁目錄第一頁由伺服器先查好，畫面輸出可讀清單並把同一份資料交給 JS，首次載入不再重抓。
        /// 使用者帶排序／篩選／分頁條件進站時不預先輸出，維持 JS 原流程。
        /// </summary>
        private async Task<List<CatalogPrefillItem>> BuildCatalogPrefillAsync(
            PageViewModel model,
            string view,
            long siteId,
            string? orgName)
        {
            var output = new List<CatalogPrefillItem>();
            if (!string.Equals(view, "Index", StringComparison.OrdinalIgnoreCase) ||
                !CatalogPrefill.CanPrefill(Request.Query))
            {
                return output;
            }

            var frames = CatalogPrefill.FindFrames(htmlProcessor, siteId, model.SafeHtml, model.ParentSafeHtml);
            foreach (var frame in frames)
            {
                try
                {
                    var result = await directoryAppService.GetReleInfo(frame.Option);
                    if (result?.ReleInfos == null || result.ReleInfos.Count == 0)
                    {
                        continue;
                    }

                    output.Add(new CatalogPrefillItem
                    {
                        FrameId = frame.FrameId,
                        Option = frame.Option,
                        Result = result,
                        Cards = CatalogPrefill.BuildCards(result, orgName)
                    });
                }
                catch
                {
                    // 預先輸出失敗時交回 JS 原本的 API 載入，不影響頁面。
                }
            }

            return output;
        }

        private string BuildCanonicalPageUrl(
            PageViewModel model,
            bool isHomePage,
            bool isRootWebsite)
        {
            var rootUri = new Uri(
                model.root.EndsWith("/", StringComparison.Ordinal)
                    ? model.root
                    : $"{model.root}/");
            if (isHomePage)
            {
                return BuildHomePageUrl(rootUri, model.orgName, isRootWebsite);
            }

            var pageView = model.PageData?.PageView ?? string.Empty;
            // 網址規則集中於 PublicUrlRules，與 Sitemap、後台診斷及 AI 助理的網址解析一致。
            var relativeUrl = pageView switch
            {
                "Article" => PublicUrlRules.ArticlePath(model.orgName, model.PageData!.Id),
                "Product" => PublicUrlRules.ProductPath(model.orgName, model.PageData!.Id),
                "Techcert" => PublicUrlRules.TechnicalCertificatePath(model.orgName, model.PageData!.Id),
                _ => string.IsNullOrWhiteSpace(model.PageData?.CurrentUrl?.Trim('/'))
                    ? $"{model.orgName}/"
                    : PublicUrlRules.MenuPath(model.orgName, model.PageData!.CurrentUrl!)
            };
            var canonicalUrl = new Uri(rootUri, relativeUrl).AbsoluteUri;

            if (!HasSingleDirectoryCatalog(model.SafeHtml) ||
                !int.TryParse(
                    Request.Query["Page"].ToString(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var pageNumber) ||
                pageNumber <= 1)
            {
                return canonicalUrl;
            }

            var canonicalUri = new UriBuilder(canonicalUrl)
            {
                Query = $"Page={pageNumber.ToString(CultureInfo.InvariantCulture)}"
            };
            return canonicalUri.Uri.AbsoluteUri;
        }

        private static string BuildHomePageUrl(
            Uri rootUri,
            string? orgName,
            bool isRootWebsite)
        {
            var normalizedOrgName = orgName?.Trim().Trim('/');
            return isRootWebsite || string.IsNullOrWhiteSpace(normalizedOrgName)
                ? rootUri.AbsoluteUri
                : new Uri(rootUri, normalizedOrgName).AbsoluteUri;
        }

        private static bool HasSingleDirectoryCatalog(string html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return false;
            }

            return Regex.Matches(
                html,
                @"\bcatalog_frame\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Count == 1;
        }

        /// <summary>/{org}、/{org}/home 都是首頁的別名（不分大小寫，可帶結尾斜線）。</summary>
        private static bool IsHomeAliasPath(string? link, string? orgName)
        {
            var org = orgName?.Trim().Trim('/');
            if (string.IsNullOrWhiteSpace(link) || string.IsNullOrWhiteSpace(org)) return false;
            var path = link.Trim().TrimEnd('/');
            return string.Equals(path, $"/{org}", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(path, $"/{org}/home", StringComparison.OrdinalIgnoreCase);
        }

        private static Dictionary<string, object?>? BuildBreadcrumbStructuredData(
            List<GetMenuBreadDto>? menuBread,
            string? currentTitle,
            string canonicalUrl,
            Uri rootUri,
            string homeUrl,
            string? orgName,
            bool appendCurrentItem)
        {
            if (string.IsNullOrWhiteSpace(currentTitle))
            {
                return null;
            }

            var sourceItems = (menuBread ?? new List<GetMenuBreadDto>())
                .Where(e => !string.IsNullOrWhiteSpace(e.Title))
                .ToList();
            var lastSourceItem = sourceItems.LastOrDefault();
            var lastIsCurrent = !appendCurrentItem && lastSourceItem != null &&
                string.Equals(
                    lastSourceItem.Title.Trim(),
                    currentTitle.Trim(),
                    StringComparison.OrdinalIgnoreCase);
            var listItems = new List<Dictionary<string, object?>>();
            // 選單裡的首頁連結可能是 /{org} 或 /{org}/home，都視為首頁，避免麵包屑出現兩個首頁。
            var orgSegment = orgName?.Trim().Trim('/');
            var homeAliases = new List<string> { homeUrl };
            if (!string.IsNullOrWhiteSpace(orgSegment))
            {
                homeAliases.Add(new Uri(rootUri, orgSegment).AbsoluteUri);
                homeAliases.Add(new Uri(rootUri, orgSegment + "/home").AbsoluteUri);
            }
            bool IsHomeUrl(string? url) => homeAliases.Any(alias => AreSameBreadcrumbUrls(url, alias));
            var homeSourceItem = sourceItems.FirstOrDefault(e =>
                IsHomeUrl(ResolveBreadcrumbUrl(rootUri, e.Link)));
            listItems.Add(new Dictionary<string, object?>
            {
                ["@type"] = "ListItem",
                ["position"] = 1,
                ["name"] = string.IsNullOrWhiteSpace(homeSourceItem?.Title)
                    ? L.get("BreadcrumbHome")
                    : homeSourceItem.Title.Trim(),
                ["item"] = homeUrl
            });

            foreach (var sourceItem in sourceItems)
            {
                var isCurrent = ReferenceEquals(sourceItem, lastSourceItem) && lastIsCurrent;
                var itemUrl = isCurrent
                    ? canonicalUrl
                    : ResolveBreadcrumbUrl(rootUri, sourceItem.Link);

                if (IsHomeUrl(itemUrl))
                {
                    continue;
                }

                // Google 要求非最後一階具有可導覽 URL；純分類標題沒有連結時保守略過。
                if (!isCurrent && itemUrl == null)
                {
                    continue;
                }

                listItems.Add(new Dictionary<string, object?>
                {
                    ["@type"] = "ListItem",
                    ["position"] = listItems.Count + 1,
                    ["name"] = sourceItem.Title.Trim(),
                    ["item"] = itemUrl
                });
            }

            if (!lastIsCurrent)
            {
                listItems.Add(new Dictionary<string, object?>
                {
                    ["@type"] = "ListItem",
                    ["position"] = listItems.Count + 1,
                    ["name"] = currentTitle.Trim(),
                    ["item"] = canonicalUrl
                });
            }

            if (listItems.Count < 2)
            {
                return null;
            }

            return new Dictionary<string, object?>
            {
                ["@context"] = "https://schema.org",
                ["@type"] = "BreadcrumbList",
                ["@id"] = $"{canonicalUrl}#breadcrumb",
                ["itemListElement"] = listItems
            };
        }

        private static string? ResolveBreadcrumbUrl(Uri rootUri, string? link)
        {
            if (string.IsNullOrWhiteSpace(link) ||
                link.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                link.StartsWith("#", StringComparison.Ordinal))
            {
                return null;
            }

            if (link.StartsWith("/", StringComparison.Ordinal))
            {
                return new Uri(rootUri, link.Trim()).AbsoluteUri;
            }

            if (Uri.TryCreate(link, UriKind.Absolute, out var absoluteUri))
            {
                return absoluteUri.Scheme is "http" or "https" &&
                       string.Equals(absoluteUri.Host, rootUri.Host, StringComparison.OrdinalIgnoreCase)
                    ? absoluteUri.AbsoluteUri
                    : null;
            }

            return new Uri(rootUri, link.Trim()).AbsoluteUri;
        }

        private static bool AreSameBreadcrumbUrls(string? left, string? right)
            => !string.IsNullOrWhiteSpace(left) &&
               !string.IsNullOrWhiteSpace(right) &&
               string.Equals(
                   left.TrimEnd('/'),
                   right.TrimEnd('/'),
                   StringComparison.OrdinalIgnoreCase);

        private static Dictionary<string, object?>? BuildFaqStructuredData(
            IHtmlProcessor htmlProcessor,
            string? html,
            string canonicalUrl)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return null;
            }

            var document = htmlProcessor.LoadHtml(html);
            var entities = new List<Dictionary<string, object?>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var faq in htmlProcessor.Find(document, ".qa"))
            {
                var questionNode = faq.SelectSingleNode(
                        ".//*[@data-coker-faq-question]") ??
                    faq.SelectSingleNode(
                        ".//a[contains(concat(' ', normalize-space(@class), ' '), ' qa-bg ')]");
                var answerNode = faq.SelectSingleNode(
                        ".//*[@data-coker-faq-answer]") ??
                    faq.SelectSingleNode(
                        ".//*[contains(concat(' ', normalize-space(@class), ' '), ' card-body ')]");
                var question = NormalizeFaqText(questionNode?.InnerText);
                var answerHtml = answerNode?.InnerHtml?.Trim();
                var answerText = NormalizeFaqText(answerNode?.InnerText);

                if (string.IsNullOrWhiteSpace(question) ||
                    string.IsNullOrWhiteSpace(answerText) ||
                    string.IsNullOrWhiteSpace(answerHtml))
                {
                    continue;
                }

                var duplicateKey = $"{question}\n{answerText}";
                if (!seen.Add(duplicateKey))
                {
                    continue;
                }

                entities.Add(new Dictionary<string, object?>
                {
                    ["@type"] = "Question",
                    ["name"] = question,
                    ["acceptedAnswer"] = new Dictionary<string, object?>
                    {
                        ["@type"] = "Answer",
                        ["text"] = answerHtml
                    }
                });
            }

            return entities.Count == 0
                ? null
                : new Dictionary<string, object?>
                {
                    ["@context"] = "https://schema.org",
                    ["@type"] = "FAQPage",
                    ["@id"] = $"{canonicalUrl}#faq",
                    ["mainEntity"] = entities
                };
        }

        private static string NormalizeFaqText(string? value)
        {
            var decoded = HttpUtility.HtmlDecode(value ?? string.Empty);
            return Regex.Replace(decoded, @"\s+", " ").Trim();
        }

        private static void RemoveNullStructuredDataValues(object? value)
        {
            if (value is IDictionary<string, object?> dictionary)
            {
                var nullKeys = dictionary
                    .Where(e => e.Value == null)
                    .Select(e => e.Key)
                    .ToList();
                foreach (var key in nullKeys)
                {
                    dictionary.Remove(key);
                }

                foreach (var child in dictionary.Values)
                {
                    RemoveNullStructuredDataValues(child);
                }
                return;
            }

            if (value is System.Collections.IEnumerable items && value is not string)
            {
                foreach (var item in items)
                {
                    RemoveNullStructuredDataValues(item);
                }
            }
        }

        private static Dictionary<string, object?> BuildProductOffer(
            string url,
            decimal price,
            bool isAvailable,
            string priceCurrency,
            IReadOnlyCollection<FreightDisplayDto> shippingPlans,
            Dictionary<string, object?>? returnPolicy)
            => new()
            {
                ["@type"] = "Offer",
                ["url"] = url,
                ["priceCurrency"] = priceCurrency,
                ["price"] = price.ToString("0.################", CultureInfo.InvariantCulture),
                ["availability"] = isAvailable
                    ? "https://schema.org/InStock"
                    : "https://schema.org/OutOfStock",
                ["shippingDetails"] = ProductOfferPolicyRules.BuildShippingDetails(shippingPlans, price, priceCurrency),
                ["hasMerchantReturnPolicy"] = returnPolicy
            };

        /// <summary>商店設定填的站內路徑或本站網址轉成絕對網址；其他網域或無效值不輸出。</summary>
        private static string? ResolveSiteAbsoluteUrl(Uri rootUri, string? link)
        {
            if (string.IsNullOrWhiteSpace(link)) return null;
            var value = link.Trim();
            if (value.StartsWith("/", StringComparison.Ordinal) && !value.StartsWith("//", StringComparison.Ordinal))
                return new Uri(rootUri, value).AbsoluteUri;
            return Uri.TryCreate(value, UriKind.Absolute, out var absolute) &&
                   absolute.Scheme is "http" or "https" &&
                   string.Equals(absolute.Host, rootUri.Host, StringComparison.OrdinalIgnoreCase)
                ? absolute.AbsoluteUri
                : null;
        }

        private static (string PropertyUrl, string Value)? ApplyVariantSemanticProperty(
            Dictionary<string, object?> variant,
            ProductSeoVariantOptionDto option)
        {
            var value = option.Value?.Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var propertyName = option.SeoVariantProperty switch
            {
                SeoVariantPropertyEnum.Color => "color",
                SeoVariantPropertyEnum.Size => "size",
                SeoVariantPropertyEnum.Material => "material",
                SeoVariantPropertyEnum.Pattern => "pattern",
                _ => null
            };
            if (propertyName != null)
            {
                // 同一變體若誤設兩個相同語意，保留第一個值，避免輸出互相矛盾的資料。
                if (!variant.ContainsKey(propertyName))
                {
                    variant[propertyName] = value;
                    return ($"https://schema.org/{propertyName}", value);
                }
                return null;
            }

            if (option.SeoVariantProperty == SeoVariantPropertyEnum.SuggestedGender &&
                TryNormalizeSuggestedGender(value, out var suggestedGender))
            {
                GetOrCreateAudience(variant)["suggestedGender"] = suggestedGender;
                return ("https://schema.org/suggestedGender", suggestedGender);
            }

            if (option.SeoVariantProperty == SeoVariantPropertyEnum.SuggestedAge &&
                TryBuildSuggestedAge(value, out var suggestedAge, out var normalizedAge))
            {
                GetOrCreateAudience(variant)["suggestedAge"] = suggestedAge;
                return ("https://schema.org/suggestedAge", normalizedAge);
            }

            return null;
        }

        private static Dictionary<string, object?> GetOrCreateAudience(
            Dictionary<string, object?> variant)
        {
            if (variant.TryGetValue("audience", out var existing) &&
                existing is Dictionary<string, object?> audience)
            {
                return audience;
            }

            audience = new Dictionary<string, object?>
            {
                ["@type"] = "PeopleAudience"
            };
            variant["audience"] = audience;
            return audience;
        }

        private static bool TryNormalizeSuggestedGender(string value, out string normalized)
        {
            var key = Regex.Replace(value.Trim().ToLowerInvariant(), @"[\s_\-－]+", string.Empty);
            normalized = key switch
            {
                "male" or "man" or "men" or "男" or "男性" or "男款" => "https://schema.org/Male",
                "female" or "woman" or "women" or "女" or "女性" or "女款" => "https://schema.org/Female",
                "unisex" or "中性" or "男女適用" or "男女通用" => "Unisex",
                _ => string.Empty
            };
            return normalized.Length > 0;
        }

        private static bool TryBuildSuggestedAge(
            string value,
            out Dictionary<string, object?> suggestedAge,
            out string normalizedAge)
        {
            var key = Regex.Replace(value.Trim().ToLowerInvariant(), @"[\s_\-－]+", string.Empty);
            decimal? minValue = null;
            decimal? maxValue = null;
            switch (key)
            {
                case "newborn":
                case "新生兒":
                    minValue = 0m;
                    maxValue = 0.25m;
                    break;
                case "infant":
                case "嬰兒":
                    minValue = 0.25m;
                    maxValue = 1m;
                    break;
                case "toddler":
                case "幼兒":
                    minValue = 1m;
                    maxValue = 5m;
                    break;
                case "kids":
                case "kid":
                case "children":
                case "兒童":
                case "孩童":
                    minValue = 5m;
                    maxValue = 13m;
                    break;
                case "adult":
                case "成人":
                    minValue = 13m;
                    break;
            }

            suggestedAge = new Dictionary<string, object?>();
            normalizedAge = string.Empty;
            if (!minValue.HasValue)
            {
                return false;
            }

            suggestedAge["@type"] = "QuantitativeValue";
            suggestedAge["minValue"] = minValue.Value;
            suggestedAge["maxValue"] = maxValue;
            suggestedAge["unitCode"] = "ANN";
            normalizedAge = $"{minValue.Value.ToString(CultureInfo.InvariantCulture)}-{maxValue?.ToString(CultureInfo.InvariantCulture) ?? string.Empty}";
            return true;
        }

        private static string? ResolveStructuredDataImage(Uri rootUri, string? imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl) ||
                !Uri.TryCreate(rootUri, imageUrl.Trim(), out var resolvedUri) ||
                (resolvedUri.Scheme != Uri.UriSchemeHttp &&
                 resolvedUri.Scheme != Uri.UriSchemeHttps))
            {
                return null;
            }

            return resolvedUri.AbsoluteUri;
        }

        private async Task<bool> IsFrontRoleDeniedAsync(long targetId, PermissionDetailsTypeEnum type)
        {
            var userInfo = await accountAppService.GetFrontUserData();

            var perm = await permissionsAppService.GetPagePermission(new GetPagePermissionInputDto
            {
                isFront = true,
                PageId = targetId,
                Type = type
            });

            if (!perm.Success || perm.Object == null)
            {
                return false;
            }

            var permissionOutput = (PagePermissionOutputDto)perm.Object;

            var allowedRoleIds = permissionOutput.Roles
                .Where(e => e.IsChecked)
                .Select(e => e.Id)
                .ToList();

            // 沒有設定任何角色限制，代表公開
            if (!allowedRoleIds.Any())
            {
                return false;
            }

            // 有設定限制，但會員未登入，拒絕
            if (!userInfo.Success || userInfo.data == null)
            {
                return true;
            }

            // 有設定限制，但目前會員角色不在允許清單，拒絕
            return !allowedRoleIds.Contains(userInfo.data.FK_RoleId);
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
