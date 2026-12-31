using DevExpress.AspNetCore;
using DevExpress.AspNetCore.Reporting;
using DevExpress.XtraCharts;
using EtheriT.Coker.Authentication.Backoffice;
using EtheriT.Coker.Authentication.ExternalProviders;
using EtheriT.Coker.Application;
using EtheriT.Coker.Web.MVC.Diagnostics;
using EtheriT.Coker.Application.Advertise;
using EtheriT.Coker.Application.Article;
using EtheriT.Coker.Application.AuditLog;
using EtheriT.Coker.Application.Authorization;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.BonusManagement;
using EtheriT.Coker.Application.Cdn;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Company;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.Contact;
using EtheriT.Coker.Application.Contact.Export;
using EtheriT.Coker.Application.Dashboard;
using EtheriT.Coker.Application.Directory;
using EtheriT.Coker.Application.FileManagement;
using EtheriT.Coker.Application.Filters;
using EtheriT.Coker.Application.FlowSize;
using EtheriT.Coker.Application.Freight;
using EtheriT.Coker.Application.HtmlContent;
using EtheriT.Coker.Application.Import;
using EtheriT.Coker.Application.JsonObject;
using EtheriT.Coker.Application.Marketing;
using EtheriT.Coker.Application.Marquee;
using EtheriT.Coker.Application.Announcement;
using EtheriT.Coker.Application.Member;
using EtheriT.Coker.Application.Newsletter;
using EtheriT.Coker.Application.Order;
using EtheriT.Coker.Application.Payment;
using EtheriT.Coker.Application.Permissions;
using EtheriT.Coker.Application.Processor;
using EtheriT.Coker.Application.Product;
using EtheriT.Coker.Application.Remote;
using EtheriT.Coker.Application.Report;
using EtheriT.Coker.Application.Recipients;
using EtheriT.Coker.Application.Search;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.Advertise;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.Shared.Authorization;
using EtheriT.Coker.Application.Shared.BonusManagement;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dashboard;
using EtheriT.Coker.Application.Shared.Directory;
using EtheriT.Coker.Application.Shared.Dto.Authorizaion.Auth;
using EtheriT.Coker.Application.Shared.FileManagement;
using EtheriT.Coker.Application.Shared.FlowSize;
using EtheriT.Coker.Application.Shared.Freight;
using EtheriT.Coker.Application.Shared.HtmlContent;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.Application.Shared.Marketing;
using EtheriT.Coker.Application.Shared.Marquee;
using EtheriT.Coker.Application.Shared.Announcement;
using EtheriT.Coker.Application.Shared.Member;
using EtheriT.Coker.Application.Shared.Order;
using EtheriT.Coker.Application.Shared.Payment;
using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.Application.Shared.Product;
using EtheriT.Coker.Application.Shared.Remote;
using EtheriT.Coker.Application.Shared.Recipients;
using EtheriT.Coker.Application.Shared.Reporting;
using EtheriT.Coker.Application.Shared.ShoppingCart;
using EtheriT.Coker.Application.Shared.Specification;
using EtheriT.Coker.Application.Shared.Tag;
using EtheriT.Coker.Application.Shared.TechnicalCertificate;
using EtheriT.Coker.Application.Shared.Templates;
using EtheriT.Coker.Application.Shared.ThirdParty;
using EtheriT.Coker.Application.Shared.UserHabits;
using EtheriT.Coker.Application.ShoppingCart;
using EtheriT.Coker.Application.Specification;
using EtheriT.Coker.Application.StoreSet;
using EtheriT.Coker.Application.Tag;
using EtheriT.Coker.Application.TechnicalCertificate;
using EtheriT.Coker.Application.Templates;
using EtheriT.Coker.Application.ThirdParty;
using EtheriT.Coker.Application.Token;
using EtheriT.Coker.Application.UserHabits;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.MVC.Controllers.DevExpress;
using EtheriT.Coker.Web.MVC.Extensions;
using EtheriT.Coker.Web.MVC.Middleware;
using EtheriT.Coker.Web.MVC.Resources;
using EtheriT.Coker.Web.MVC.Security.Permissions;
using EtheriT.Coker.Web.MVC.Startup;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.SqlServer;
using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.Web.MVC.Services.SiteCrawl;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using MiniExcelLibs;
using System.Net;
using IODirectory = System.IO.Directory;

var builder = WebApplication.CreateBuilder(args);
// Local is a development launch profile, but only Development loads this manifest automatically.
// The SDK's Hot Reload scripts live under obj, not wwwroot or the frontend bundles.
if (builder.Environment.IsEnvironment("Local"))
{
    builder.WebHost.UseStaticWebAssets();
}
var provider = builder.Services.BuildServiceProvider();
var configuration = provider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();

builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Error);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Error);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddControllersWithViews().AddNewtonsoftJson();
builder.Services.AddScoped<JwtHelpers>();
builder.Services.AddCors();
builder.Services.AddMemoryCache()
    .AddSimpleCaptcha(builder =>
    {
        builder.UseMemoryStore();
    });

builder.Services
    .AddCokerBackofficeAuthentication(builder.Configuration)
    .AddCokerExternalProviders(builder.Configuration, IODirectory.GetCurrentDirectory());

builder.Services.AddAntiforgery(options =>
{
    // input name的名稱
    options.FormFieldName = "AntiforgeryField";
    // 指定header 的名稱
    options.HeaderName = "x-xsrf-token";
    options.Cookie.Name = "cokerAntiforgeryCookie"; // 指定固定的 Cookie 名稱
    options.Cookie.MaxAge = TimeSpan.FromMinutes(30); // 設置 Cookie 的有效期
    options.Cookie.HttpOnly = true;
});

// 添加 Hangfire 服務，並配置使用 SQL Server 存儲
builder.Services.AddHangfire(config =>
    config.SetDataCompatibilityLevel(CompatibilityLevel.Version_110)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UseSqlServerStorage(configuration.GetConnectionString("Default"))
);
// 註冊 Hangfire 跟蹤服務
builder.Services.AddHangfireServer();
// Browser diagnostics must not occupy the normal business-job workers.
builder.Services.AddHangfireServer(options =>
{
    options.Queues = new[] { "diagnostics" };
    options.WorkerCount = 1;
});
builder.Services.AddSingleton<DiagnosticsWorkStore>();
builder.Services.AddScoped<DiagnosticsPlanBuilder>();
builder.Services.AddScoped<DiagnosticsPageRunner>();
builder.Services.AddScoped<DiagnosticsBackgroundJob>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddAuthorization();
builder.Services.AddSingleton<BackgroundJobService>();
builder.Services.AddHostedService<RecurringJobInitializationService>();
builder.Services.AddScoped<LoginUserData>();
builder.Services.AddScoped<BackgroundOperationContext>();
builder.Services.AddScoped<NavigationProvider>();

// 設定 CORS 策略
builder.Services.AddScoped<ICorsPolicyProvider, DynamicCorsPolicyProvider>();

builder.Services.AddScoped<AccountAppService>();
builder.Services.AddScoped<FrontRegistrationService>();
builder.Services.AddScoped<FrontAccountEventRecorder>();
builder.Services.AddScoped<FrontMemberEmailValidationService>();
builder.Services.AddScoped<IFrontAccountAppService, FrontAccountAppService>();
builder.Services.AddScoped<IBackstageAccountAppService, BackstageAccountAppService>();
builder.Services.AddScoped<ITokenAppService, TokenAppService>();
builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
builder.Services.AddScoped<IWebsiteApplication, WebsiteApplication>();
builder.Services.AddScoped<IMarqueeAppService, MarqueeAppService>();
builder.Services.AddScoped<ISystemAnnouncementAppService, SystemAnnouncementAppService>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Security.SecurityMonitoringJob>();
builder.Services.AddHttpClient(EtheriT.Coker.Web.MVC.Services.Security.SecurityMonitoringJob.ClientName,
    client => client.Timeout = TimeSpan.FromSeconds(90))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IOrderAppService, OrderAppService>();
builder.Services.AddScoped<IPaymentAvailabilityService, PaymentAvailabilityService>();
builder.Services.AddScoped<IRecipientsAppService, RecipientsAppService>();
builder.Services.AddScoped<IShoppingCartAppService, ShoppingCartAppService>();
builder.Services.AddScoped<IMemberAppService, MemberAppService>();
builder.Services.AddScoped<IFreightAppService, FreightAppService>();
builder.Services.AddScoped<IProductAppService, ProductAppService>();
builder.Services.AddScoped<IProductImportAppService, ProductImportAppService>();
builder.Services.AddScoped<ProductExportBackgroundJob>();
builder.Services.AddScoped<SiteCrawlBackgroundJob>();
builder.Services.AddScoped<SiteDataClearBackgroundJob>();
builder.Services.AddScoped<EtheriT.Coker.Application.ArticleTemplates.ArticleTemplateAppService>();
builder.Services.AddScoped<ArticleTemplateApplyBackgroundJob>();
builder.Services.AddScoped<EtheriT.Coker.Application.ArticleImports.ArticleImportAppService>();
builder.Services.AddScoped<EtheriT.Coker.Application.ArticleImports.ArticleImportProcessor>();
builder.Services.AddScoped<EtheriT.Coker.Application.ArticleImports.ArticleImportWriter>();
builder.Services.AddScoped<EtheriT.Coker.Application.ArticleImports.ArticleImportAiFiller>();
builder.Services.AddScoped<EtheriT.Coker.Application.ArticleImports.ArticleImportFileCleaner>();
builder.Services.AddScoped<EtheriT.Coker.Application.ArticleImports.ArticleImportDriveDownloader>();
builder.Services.AddScoped<EtheriT.Coker.Application.ArticleImports.IArticleImportImageStore, EtheriT.Coker.Application.ArticleImports.ArticleImportImageStore>();
builder.Services.AddScoped<ArticleImportBackgroundJob>();
builder.Services.AddScoped<SiteLayoutScanner>();
builder.Services.AddScoped<SiteLayoutImporter>();
builder.Services.AddScoped<SiteMenuImporter>();
builder.Services.AddScoped<SiteContentImporter>();
builder.Services.AddScoped<SiteArticleImporter>();
builder.Services.AddScoped<SiteCrawlHtml>();
builder.Services.AddScoped<SiteCrawlStateStore>();
builder.Services.AddScoped<SiteCrawlPendingStore>();
builder.Services.AddScoped<SiteCrawlConflictService>();
builder.Services.AddScoped<SiteCrawlRemovalService>();
builder.Services.AddScoped<SiteMenuAdjuster>();
builder.Services.AddScoped<SiteImportRecorder>();
builder.Services.AddScoped<SiteImportHistory>();
builder.Services.AddScoped<OldUrlEditor>();
builder.Services.AddScoped<SiteImportLegacyCleaner>();
builder.Services.AddScoped<SiteImportRestoreService>();
builder.Services.AddScoped<SiteFullClearService>();
builder.Services.AddScoped<SiteCrawlMenuContent>();
builder.Services.AddScoped<SiteGlobalCssImporter>();
builder.Services.AddScoped<SiteMarqueeImporter>();
builder.Services.AddScoped<SiteGalleryBuilder>();
builder.Services.AddScoped<SiteListDetector>();
builder.Services.AddScoped<SiteRouteNamer>();
builder.Services.AddScoped<SiteRouteRenamer>();
builder.Services.AddScoped<SiteCrawlHttp>();
builder.Services.AddScoped<ISiteCrawlBrowserFactory, PlaywrightSiteCrawlBrowserFactory>();
builder.Services.AddOptions<SiteCrawlOptions>().BindConfiguration("SiteCrawl")
    .Validate(options => options.MaxPages >= 0 && options.MaxArticles >= 0 && options.MaxQueryVariantsPerPath >= 0
        && options.MaxSeconds >= 0, "Invalid site crawl limits.");
builder.Services.AddHttpClient(SiteCrawlHttp.ClientName)
    .ConfigurePrimaryHttpMessageHandler(SiteCrawlHttp.CreateHandler);
builder.Services.AddScoped<BackgroundTaskService>();
builder.Services.AddScoped<EtheriT.Coker.Application.ImportLogs.ImportLogService>();
builder.Services.AddScoped<PageTextBackfillJob>();
builder.Services.AddScoped<HtmlLegacyAttributeNormalizationJob>();
builder.Services.AddScoped<CdnProviderIpRangeDownloader>();
builder.Services.AddScoped<CdnProviderSyncAlertService>();
builder.Services.AddScoped<CdnProviderIpRangeSyncJob>();
builder.Services.AddScoped<IFrontRoleContextService, FrontRoleContextService>();
builder.Services.AddScoped<IProductDisplayPriceService, ProductDisplayPriceService>();
builder.Services.AddScoped<IHtmlContentAppService, HtmlContentAppService>();
builder.Services.AddScoped<ITechnicalCertificateAppService, TechnicalCertificateAppService>();
builder.Services.AddScoped<EtheriT.Coker.Application.SharedTables.SharedTableAppService>();
builder.Services.AddScoped<EtheriT.Coker.Application.Guides.GuideRecordAppService>();
builder.Services.AddScoped<IWebMenuApplication, WebMenuApplication>();
builder.Services.AddScoped<ImportAppService>();
builder.Services.AddScoped<StringHandler>();
builder.Services.AddScoped<MailAppService>();
builder.Services.AddScoped<PermissionStateStore>();
builder.Services.AddScoped<ISpecificationAppService, SpecificationAppService>();
builder.Services.AddScoped<ITagAppService, TagAppService>();
builder.Services.AddScoped<FileUploadAppService>();
builder.Services.AddScoped<IFileUploadAppService>(services => services.GetRequiredService<FileUploadAppService>());
builder.Services.AddScoped<IUploadPathResolver, UploadPathResolver>();
builder.Services.AddScoped<IObjectTypeAppService, ObjectTypeAppService>();
builder.Services.AddScoped<IArticleAppService, ArticleAppService>();
builder.Services.AddScoped<IAdvertiseAppService, AdvertiseAppService>();
builder.Services.AddScoped<IDirectoryAppService, DirectoryAppService>();
builder.Services.AddScoped<IStoreSetAppService, StoreSetAppService>();
builder.Services.AddScoped<ICustSearchAppService, CustSearchAppService>();
builder.Services.AddScoped<ICompanyAppService, CompanyAppService>();
builder.Services.AddScoped<IAuditLogAppService, AuditLogAppService>();
builder.Services.AddScoped<INewsletterAppService, NewsletterAppService>();
builder.Services.AddScoped<IPermissionsAppService, PermissionsAppService>();
builder.Services.AddScoped<IRemoteAppService, RemoteAppService>();
builder.Services.AddScoped<IDashboardAppService, DashboardAppService>();
builder.Services.AddScoped<IRevenueReportAppService, RevenueReportAppService>();
builder.Services.AddScoped<IJsonObjectAppService, JsonObjectAppService>();
builder.Services.AddScoped<ICaptchaAppService, CaptchaAppService>();
builder.Services.AddScoped<IContactAppService, ContactAppService>();
builder.Services.AddScoped<ExportTemplateResolver>();
builder.Services.AddScoped<IThirdPartyAppService, ThirdPartyAppService>();
builder.Services.AddScoped<ILinePayAppService, LinePayAppService>();
builder.Services.AddScoped<IPChomePayAppService, PChomePayAppService>();
builder.Services.AddScoped<IECPayLogisticsAppService, ECPayLogisticsAppService>();
builder.Services.AddScoped<IShoppingCartAppService, ShoppingCartAppService>();
builder.Services.AddScoped<IHtmlProcessor, HtmlProcessor>();
builder.Services.AddScoped<IUserHabitsAppService, UserHabitsAppService>();
builder.Services.AddScoped<IFlowSizeAppService, FlowSizeAppService>();
builder.Services.AddScoped<IReportingAppService, ReportingAppService>();
builder.Services.AddTransient<IDashboardAuthorizationFilter, HangfireDashboardAuthorizationFilter>();
builder.Services.AddTransient<ITemplatesApplicationService, TemplatesApplicationService>();
builder.Services.AddScoped<UserHabitsWorking>();
builder.Services.AddScoped<TagProductIdfWorking>();
builder.Services.AddScoped<LogCleanupWorking>();
builder.Services.AddScoped<OrderAutoCompleteWorking>();
builder.Services.AddScoped<AssistantChatRetentionWorking>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AssistantConversationStore>();
builder.Services.AddOptions<EtheriT.Coker.Application.Shared.Ai.AssistantChatRetentionOptions>()
    .Bind(builder.Configuration.GetSection("AssistantChatRetention"))
    .Validate(x => x.ConversationDays is >= 1 and <= 3650 && x.ExecutionDays is >= 1 and <= 3650 &&
        x.BatchSize is >= 1 and <= 100 && x.MaxBatches is >= 1 and <= 100, "AI chat retention settings are invalid.")
    .ValidateOnStart();
builder.Services.AddScoped<DatabaseRetentionWorking>();
builder.Services.AddScoped<RemoteRetentionWorking>();
builder.Services.AddScoped<FileCleanupWorking>();
builder.Services.AddScoped<IFileReferenceScanner, FileReferenceScanner>();
builder.Services.AddScoped<FileReferenceIndexingService>();
builder.Services.AddScoped<IFileReferenceWriter>(serviceProvider =>
    serviceProvider.GetRequiredService<FileReferenceIndexingService>());
builder.Services.Configure<FileCleanupOptions>(
    builder.Configuration.GetSection("FileCleanup"));
builder.Services.Configure<DatabaseRetentionOptions>(
    builder.Configuration.GetSection("DatabaseRetention"));
builder.Services.AddScoped<RemoteDailyStatisticsWorking>();
builder.Services.Configure<RemoteAnalyticsOptions>(
    builder.Configuration.GetSection("RemoteAnalytics"));
builder.Services.AddScoped<ECPayPaymentReconciliationWorking>();
builder.Services.Configure<ECPayPaymentReconciliationOptions>(
    builder.Configuration.GetSection("PaymentReconciliation:ECPay"));
builder.Services.AddScoped<IBonusManagementAppService, BonusManagementAppService>();
builder.Services.AddScoped<IFileManagementAppService, FileManagementAppService>();
builder.Services.Configure<AuthenticationSettings>(builder.Configuration.GetSection("Authentication"));
builder.Services.AddSingleton<IThumbnailGeneratorService, ThumbnailGeneratorService>();
builder.Services.AddScoped<IMailTemplateAppService, MailTemplateAppService>();
builder.Services.AddScoped<ICookieManagerAppService, CookieManagerAppService>();
builder.Services.AddScoped<IWebsiteCacheStateAppService, WebsiteCacheStateAppService>();
builder.Services.AddScoped<IHtmlSanitizeService, HtmlSanitizeService>();
builder.Services.AddScoped<IHtmlSanitizer, HtmlSanitizer>();
builder.Services.AddScoped<IMarketingAppService, MarketingAppService>();
builder.Services.AddScoped<ICheckoutDiscountService, CheckoutDiscountService>();

//多語系
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
builder.Services.AddMvc()
        .AddViewLocalization(LanguageViewLocationExpanderFormat.Suffix);//要使用View多國語系的話就加這行程式碼

builder.Services.AddAutoMapper(cfg => { cfg.AddProfile<CustomDtoMapper>(); });
builder.Services.Configure<VirtualDirectory>(builder.Configuration.GetSection("VirtualDirectory"));
// Add services to the container.
builder.Services.AddControllersWithViews();

//item.UseSqlServer(configuration.GetConnectionString("Default"))

builder.Services.AddDbContext<CokerDbContext>((services, options) =>
    {
        options.AddInterceptors(new EtheriT.Coker.Web.MVC.Diagnostics.DiagnosticsSaveGuard(),
            new EtheriT.Coker.Web.MVC.Diagnostics.DiagnosticsCommandGuard(),
            services.GetRequiredService<SiteImportRecorder>());
        options.UseSqlServer(configuration.GetConnectionString("Default"),
            sqlServerOptionsAction: sqlOptions =>
            {
                // Migrations live in their own project; this stops EF tools from scaffolding into EntityFrameworkCore.
                sqlOptions.MigrationsAssembly("EtheriT.Coker.Migrations");
                sqlOptions.EnableRetryOnFailure();
                var migrationCommandTimeout = configuration.GetValue<int?>("DatabaseMigrationCommandTimeout");
                if (migrationCommandTimeout.HasValue)
                    sqlOptions.CommandTimeout(migrationCommandTimeout.Value);
            }
        );
    }
);

builder.Services.AddSwaggerGen(option =>
{
    option.SwaggerDoc("EtheriT.Coker.Web.MVC", new OpenApiInfo
    {
        Title = "EtheriT.Coker.Web.MVC API",
        Version = "v1"
    });

    option.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Description = "Please enter a valid token",
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        BearerFormat = "JWT",
        Scheme = "Bearer"
    });

    option.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecuritySchemeReference("Bearer", document),
            new List<string>()
        }
    });
});

if (builder.Configuration.GetValue<bool>("Verify:HttpOnly"))
{
    builder.Services.AddHttpsRedirection(options =>
    {
        options.RedirectStatusCode = (int)HttpStatusCode.TemporaryRedirect;
        options.HttpsPort = 443;
    });
}

//註冊HttpClient
builder.Services.AddHttpClient("ParallelAi", client =>
{
    client.Timeout = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue<int?>("ParallelAi:TimeoutSeconds") ?? 600, 10, 600));
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.CanvasAiService>();
builder.Services.AddSingleton<EtheriT.Coker.Web.MVC.Services.Ai.CanvasKnowledgeService>();
builder.Services.AddSingleton<EtheriT.Coker.Application.Shared.Ai.IAiMemoryStore, EtheriT.Coker.Web.MVC.Services.Ai.DbAiMemoryStore>();
builder.Services.AddSingleton<EtheriT.Coker.Web.MVC.Services.Ai.CanvasAiAvailability>();
builder.Services.AddDataProtection();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.WebsiteAiSettingsService>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AiQuotaService>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AiQuotaCalculator>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AiConnectionProbe>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AiQuotaJob>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AiOfficialPriceSyncJob>();
builder.Services.AddHttpClient("AiOfficialPriceDocuments", client =>
{
    client.DefaultRequestHeaders.Accept.ParseAdd("text/markdown");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Coker/6.0 (public model pricing sync)");
})
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AiObservationService>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AiUsageRecorder>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AiUsageQueryService>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AssistantKnowledgeRegistry>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AssistantKnowledgeWorking>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AssistantGapVerification>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AssistantEngine>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AssistantModelTransport>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AssistantProductCreator>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AssistantProductWorkflow>();
// 小助手新架構：核心迴圈（無狀態）＋ Coker 後台工具與修改提案。
builder.Services.AddSingleton<EtheriT.Assistant.Core.AssistantRuntime>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.CokerAssistantToolbox>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.AssistantProposalService>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.AssistantCoverageService>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.AssistantRequestContext>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ProductDetailTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.CanvasInspectTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.CanvasEditTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.CanvasLayoutListTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.CanvasInsertTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ProductSearchTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ArticleSearchTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.UrlResolveTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.CartDiagnoseTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.FeatureExplainTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.FeatureNavigateTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.FeatureSearchTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.TaskExplainTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.KnowledgeBrowseTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ProductDraftTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.TagListTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.TagBrandProposalTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.TagGroupListTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.TagSetProposalTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.MenuListTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.DirectoryListTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.DirectoryProposalTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.MenuProposalTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.MenuToArticlesTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.StoreSetProposalTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.FreightListTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.Assistant.ICokerAssistantTool, EtheriT.Coker.Web.MVC.Services.Ai.Assistant.FreightProposalTool>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.AiModelCatalog>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.WebsiteAiAvailability>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.IAiClient, EtheriT.Coker.Web.MVC.Services.Ai.AiClient>();
builder.Services.AddScoped<EtheriT.Coker.Application.Shared.Ai.IWebsiteAiService, EtheriT.Coker.Web.MVC.Services.Ai.WebsiteAiService>();
builder.Services.AddScoped<EtheriT.Coker.Web.MVC.Services.Ai.CanvasAiClient>();
builder.Services.AddHttpClient("WebsiteAi", client => client.Timeout = TimeSpan.FromSeconds(600))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

builder.Services.AddHttpClient("ThirdPartyClient_Front", client =>
{
    client.BaseAddress = new Uri("https://defaultFrontApi.com");
});
builder.Services.AddHttpClient("ThirdPartyClient_Line", client =>
{
    client.BaseAddress = new Uri("https://sandbox-api-pay.line.me");
    //client.BaseAddress = new Uri("https://api-pay.line.me");
});
builder.Services.AddHttpClient("ThirdPartyClient_PCHome", client =>
{
    client.BaseAddress = new Uri("https://sandbox-api.pchomepay.com.tw");
    //client.BaseAddress = new Uri("https://api.pchomepay.com.tw");
});
builder.Services.AddHttpClient("ThirdPartyClient_ECPay", client =>
{
    client.BaseAddress = new Uri("https://ecpg-stage.ecpay.com.tw/Merchant");
    //client.BaseAddress = new Uri("https://ecpg.ecpay.com.tw/Merchant");
});
builder.Services.AddHttpClient("ThirdPartyClient_ECPayLogistics", client =>
{
    client.BaseAddress = new Uri("https://logistics-stage.ecpay.com.tw");
    //client.BaseAddress = new Uri("https://logistics.ecpay.com.tw");
});
builder.Services.AddHttpClient(CdnProviderIpRangeDownloader.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("EtheriT.Coker-CDN-IP-Sync/1.0");
});
builder.Services.AddDevExpressControls();
// DevExpress Reporting
builder.Services.ConfigureReportingServices(configurator =>
{
    configurator.ConfigureWebDocumentViewer(viewerConfigurator =>
    {
        viewerConfigurator.UseCachedReportSourceBuilder();
    });
    configurator.UseAsyncEngine();
    configurator.UseDevelopmentMode();
});
builder.Services.AddTransient<CustomWebDocumentViewerController>();
builder.Services.AddTransient<CustomReportDesignerController>();
builder.Services.AddTransient<CustomQueryBuilderController>();

var diagnosticsRegistrations = builder.Services.ToArray();
builder.Services.AddSingleton(new EtheriT.Coker.Web.MVC.Diagnostics.BackofficeSandboxFactory(diagnosticsRegistrations));
var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsProduction())
{
    app.UseExceptionHandler("/Error/404");
    //app.UseStatusCodePagesWithReExecute("/error/{0}");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
else
{
    // SonarQube: suppress false positive (only runs when not Production)
    app.UseDeveloperExceptionPage();  // NOSONAR
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/EtheriT.Coker.Web.MVC/swagger.json", "EtheriT.Coker.Web.MVC v1");
    });
}

var antiforgery = app.Services.GetRequiredService<IAntiforgery>();
app.UseCookiePolicy(
    new CookiePolicyOptions
    {
        Secure = CookieSecurePolicy.Always,
        HttpOnly = Microsoft.AspNetCore.CookiePolicy.HttpOnlyPolicy.Always,
        MinimumSameSitePolicy = Microsoft.AspNetCore.Http.SameSiteMode.Strict,
        OnAppendCookie = ctx =>
        {
            var isCorrelation = ctx.CookieName.StartsWith(".AspNetCore.Correlation.", StringComparison.Ordinal);
            var isNonce = ctx.CookieName.StartsWith(".AspNetCore.Nonce.", StringComparison.Ordinal);
            var isAuth = 
                ctx.CookieName == BackofficeAuthenticationDefaults.CookieName ||
                ctx.CookieName == ".AspNetCore.Cookies";

            var isExternal = ctx.CookieName == ExternalAuthenticationDefaults.TemporaryCookieName;

            if (isCorrelation || isNonce || isAuth || isExternal)
            {
                ctx.CookieOptions.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.None;
                ctx.CookieOptions.Secure = true; // 符合 Chrome 規範
            }
        }
    }
);

/*
app.Use((context, next) =>
{
    var requestPath = context.Request.Path.Value;

    if (string.Equals(requestPath, "/", StringComparison.OrdinalIgnoreCase)
        || string.Equals(requestPath, "/Account", StringComparison.OrdinalIgnoreCase))
    {
        var tokenSet = antiforgery.GetAndStoreTokens(context);
        context.Response.Cookies.Append("XSRF-TOKEN", tokenSet.RequestToken!,
            new CookieOptions { HttpOnly = false });
    }

    return next(context);
});*/

//設定虛擬目錄
// 設定 MIME 類型映射，包括 AVIF 檔案
var fileProvider = new FileExtensionContentTypeProvider();
fileProvider.Mappings[".avif"] = "image/avif";

// 設定 UploadRoots 底下各網站的靜態目錄
var uploadRoots = builder.Configuration
    .GetSection("VirtualDirectory:UploadRoots")
    .Get<Dictionary<string, string>>() ?? new Dictionary<string, string>();

var registeredUploadSites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

// Upload 底下以底線開頭的目錄為保留區，只能由有權限的後台 API 存取。
app.Use(async (context, next) =>
{
    var pathSegments = context.Request.Path.Value?
        .Split('/', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
    var isPrivateUploadPath = pathSegments.Length > 1
        && string.Equals(pathSegments[0], "upload", StringComparison.OrdinalIgnoreCase)
        && pathSegments.Skip(1).Any(segment => segment.StartsWith("_", StringComparison.Ordinal));
    if (isPrivateUploadPath)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next();
});

foreach (var uploadRoot in uploadRoots)
{
    var storageKey = uploadRoot.Key;
    var rootPath = uploadRoot.Value;

    if (string.IsNullOrWhiteSpace(rootPath))
    {
        app.Logger.LogWarning("UploadRoot 未設定：{StorageKey}", storageKey);
        continue;
    }

    if (!IODirectory.Exists(rootPath))
    {
        app.Logger.LogWarning("UploadRoot 不存在或無法存取：{StorageKey} => {RootPath}", storageKey, rootPath);
        continue;
    }

    string[] siteDirectories;

    try
    {
        siteDirectories = IODirectory.GetDirectories(rootPath);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "掃描 UploadRoot 失敗：{StorageKey} => {RootPath}", storageKey, rootPath);
        continue;
    }

    foreach (var siteDirectory in siteDirectories)
    {
        var siteName = Path.GetFileName(siteDirectory);

        if (string.IsNullOrWhiteSpace(siteName))
            continue;

        if (!registeredUploadSites.Add(siteName))
        {
            app.Logger.LogWarning(
                "Upload siteName 重複，已略過：{SiteName} => {SiteDirectory}",
                siteName,
                siteDirectory
            );
            continue;
        }

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(siteDirectory),
            RequestPath = $"/upload/{siteName}",
            ContentTypeProvider = fileProvider
        });

        app.Logger.LogInformation(
            "註冊 Upload 靜態目錄：/upload/{SiteName} => {SiteDirectory}",
            siteName,
            siteDirectory
        );
    }
}

// 其他固定虛擬目錄維持原本方式
app.UseVirtualDirectory("shared", builder.Configuration.GetValue<string>("VirtualDirectory:Shared"));
app.UseVirtualDirectory("layout", builder.Configuration.GetValue<string>("VirtualDirectory:Layout"));

// Platform 上傳的公告圖片，只提供白名單內的圖片格式
app.UseAnnouncementFiles(builder.Configuration, app.Logger);

app.UseHttpsRedirection();

app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = fileProvider
});

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.UseCors();

app.UseDevExpressControls();
// 添加 AntiforgeryDebugMiddleware
app.UseMiddleware<AntiforgeryDebugMiddleware>();
app.UseMiddleware<AuthenticationMiddleware>();
app.UseMiddleware<BackofficeNavigationPreferenceMiddleware>();

// 設定 Hangfire 儀表板（可以設置需要權限控制的路徑）
app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = new[] { app.Services.GetRequiredService<IDashboardAuthorizationFilter>() },  // 使用 DI 解析授權過濾器
    IgnoreAntiforgeryToken = true,
    StatsPollingInterval = 60 * 1000
});

app.MapControllers();

app.MapControllerRoute(
    name: "error",
    pattern: "error/{code:int}",
    defaults: new { controller = "Error", action = "Code" });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Index}/{id?}");

app.Run();
