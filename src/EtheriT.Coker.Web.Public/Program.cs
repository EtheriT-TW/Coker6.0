using DevExpress.CodeParser;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Advertise;
using EtheriT.Coker.Application.Article;
using EtheriT.Coker.Application.Authorization;
using EtheriT.Coker.Application.BonusManagement;
using EtheriT.Coker.Application.Cdn;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.Contact;
using EtheriT.Coker.Application.Contact.Export;
using EtheriT.Coker.Application.Directory;
using EtheriT.Coker.Application.Favorites;
using EtheriT.Coker.Application.Freight;
using EtheriT.Coker.Application.FileManagement;
using EtheriT.Coker.Application.HtmlContent;
using EtheriT.Coker.Application.JsonObject;
using EtheriT.Coker.Application.Marketing;
using EtheriT.Coker.Application.Marquee;
using EtheriT.Coker.Application.Member;
using EtheriT.Coker.Application.Newsletter;
using EtheriT.Coker.Application.Order;
using EtheriT.Coker.Application.Payment;
using EtheriT.Coker.Application.Permissions;
using EtheriT.Coker.Application.Processor;
using EtheriT.Coker.Application.Product;
using EtheriT.Coker.Application.Recipients;
using EtheriT.Coker.Application.Remote;
using EtheriT.Coker.Application.Search;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.Advertise;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.Shared.Authorization;
using EtheriT.Coker.Application.Shared.BonusManagement;
using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Directory;
using EtheriT.Coker.Application.Shared.Favorites;
using EtheriT.Coker.Application.Shared.Freight;
using EtheriT.Coker.Application.Shared.HtmlContent;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.Application.Shared.Marketing;
using EtheriT.Coker.Application.Shared.Marquee;
using EtheriT.Coker.Application.Shared.Member;
using EtheriT.Coker.Application.Shared.Order;
using EtheriT.Coker.Application.Shared.Payment;
using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.Application.Shared.Product;
using EtheriT.Coker.Application.Shared.Recipients;
using EtheriT.Coker.Application.Shared.Remote;
using EtheriT.Coker.Application.Shared.ShoppingCart;
using EtheriT.Coker.Application.Shared.Specification;
using EtheriT.Coker.Application.Shared.Tag;
using EtheriT.Coker.Application.Shared.TechnicalCertificate;
using EtheriT.Coker.Application.Shared.Templates;
using EtheriT.Coker.Application.Shared.ThirdParty;
using EtheriT.Coker.Application.ShoppingCart;
using EtheriT.Coker.Application.Specification;
using EtheriT.Coker.Application.StoreSet;
using EtheriT.Coker.Application.Tag;
using EtheriT.Coker.Application.TechnicalCertificate;
using EtheriT.Coker.Application.Templates;
using EtheriT.Coker.Application.ThirdParty;
using EtheriT.Coker.Application.Token;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Web.MVC.Resources;
using EtheriT.Coker.Web.Public.Authentication;
using EtheriT.Coker.Web.Public.Middlewares;
using EtheriT.Coker.Web.Public.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.CookiePolicy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
// using Serilog; // 流量紀錄功能暫停使用；恢復下方設定時需一併啟用。
using System.Net;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;
var env = builder.Environment;


builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Error);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Error);

// 前台 Cookie／JWT 認證與會員狀態驗證集中於 Authentication 模組。
builder.Services.AddFrontAuthentication(builder.Configuration);

builder.Services.AddAuthorization();

builder.Services.AddControllersWithViews();
builder.Services.AddHsts(options =>
{
    options.Preload = true;
    options.IncludeSubDomains = true;
    options.MaxAge = TimeSpan.FromDays(365);
});


if (builder.Configuration.GetValue<bool>("Verify:HttpOnly"))
{
    builder.Services.AddHttpsRedirection(options =>
    {
        options.RedirectStatusCode = (int)HttpStatusCode.MovedPermanently;
        if (env.IsProduction())
        {
            options.HttpsPort = 443;
        }
    });
}
builder.Services.AddAntiforgery(options =>
{
    // Set Cookie properties using CookieBuilder properties†.
    options.FormFieldName = "AntiforgeryFieldname";
    options.HeaderName = "X-CSRF-TOKEN-HEADERNAME";
    options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.HttpOnly = true;
    //iis setting
    //options.SuppressXFrameOptionsHeader = false;
});

// Configure Kestrel to allow only HTTP/1.1 and HTTP/2
builder.WebHost.ConfigureKestrel(options =>
{
    options.ConfigureEndpointDefaults(lo =>
    {
        lo.Protocols = HttpProtocols.Http1AndHttp2; // 只允許 HTTP/1.1 和 HTTP/2
    });
});

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddScoped<JwtHelpers>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache()
    .AddSimpleCaptcha(builder =>
    {
        builder.UseMemoryStore();
        builder.AddConfiguration(options =>
        {
            options.CodeLength = 4;
            options.ImageWidth = 125;
            options.ImageHeight = 36;
        });
    });

builder.Services.AddSingleton<PageTimingSqlInterceptor>();
builder.Services.AddDbContext<CokerDbContext>((services, item) =>
{
    item.UseSqlServer(configuration.GetConnectionString("Default"), sqlServerOptionsAction: sqlOptions =>
    {
        // Migrations live in their own project; this stops EF tools from scaffolding into EntityFrameworkCore.
        sqlOptions.MigrationsAssembly("EtheriT.Coker.Migrations");
        sqlOptions.EnableRetryOnFailure();
        var migrationCommandTimeout = configuration.GetValue<int?>("DatabaseMigrationCommandTimeout");
        if (migrationCommandTimeout.HasValue)
            sqlOptions.CommandTimeout(migrationCommandTimeout.Value);
    });
    if (configuration.GetValue<bool>("PageDiagnostics:Enabled"))
        item.AddInterceptors(services.GetRequiredService<PageTimingSqlInterceptor>());
});

builder.Services.AddMvc(options =>
{
    options.OutputFormatters.Add(new XmlSerializerOutputFormatter());
});

builder.Services.AddScoped<AccountAppService>();
builder.Services.AddScoped<FrontRegistrationService>();
builder.Services.AddScoped<FrontAccountEventRecorder>();
builder.Services.AddScoped<FrontMemberEmailValidationService>();
builder.Services.AddScoped<IFrontAccountAppService, FrontAccountAppService>();
builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
builder.Services.AddScoped<MailAppService, MailAppService>();
builder.Services.AddScoped<INewsletterAppService, NewsletterAppService>();
builder.Services.AddScoped<IMarqueeAppService, MarqueeAppService>();
builder.Services.AddScoped<IOrderAppService, OrderAppService>();
builder.Services.AddScoped<IPaymentAvailabilityService, PaymentAvailabilityService>();
builder.Services.AddScoped<IRecipientsAppService, RecipientsAppService>();
builder.Services.AddScoped<ITokenAppService, TokenAppService>();
builder.Services.AddScoped<IShoppingCartAppService, ShoppingCartAppService>();
builder.Services.AddScoped<IProductAppService, ProductAppService>();
builder.Services.AddScoped<IFavoritesAppService, FavoritesAppService>();
builder.Services.AddScoped<IFreightAppService, FreightAppService>();
builder.Services.AddScoped<IThirdPartyAppService, ThirdPartyAppService>();
builder.Services.AddScoped<ILinePayAppService, LinePayAppService>();
builder.Services.AddScoped<IPChomePayAppService, PChomePayAppService>();
builder.Services.AddScoped<IECPayAppService, ECPayAppService>();
builder.Services.AddScoped<IECPayLogisticsAppService, ECPayLogisticsAppService>();
builder.Services.AddScoped<IHtmlContentAppService, HtmlContentAppService>();
builder.Services.AddScoped<LoginUserData>();
builder.Services.AddScoped<BackgroundOperationContext>();
builder.Services.AddScoped<StringHandler>();
builder.Services.AddScoped<MailAppService>();
builder.Services.AddScoped<ITagAppService, TagAppService>();
builder.Services.AddScoped<IWebMenuApplication, WebMenuApplication>();
builder.Services.AddScoped<IWebsiteApplication, WebsiteApplication>();
builder.Services.Configure<VirtualDirectory>(builder.Configuration.GetSection("VirtualDirectory"));
builder.Services.AddScoped<IFileUploadAppService, FileUploadAppService>();
builder.Services.AddScoped<IFileReferenceWriter, FileReferenceIndexingService>();
builder.Services.AddScoped<IUploadPathResolver, UploadPathResolver>();
builder.Services.AddScoped<IImageDownloadAppService, ImageDownloadAppService>();
builder.Services.AddScoped<IAdvertiseAppService, AdvertiseAppService>();
builder.Services.AddScoped<IArticleAppService, ArticleAppService>();
builder.Services.AddScoped<ITechnicalCertificateAppService, TechnicalCertificateAppService>();
builder.Services.AddScoped<ISpecificationAppService, SpecificationAppService>();
builder.Services.AddScoped<IDirectoryAppService, DirectoryAppService>();
builder.Services.AddScoped<ISpecificationAppService, SpecificationAppService>();
builder.Services.AddScoped<IStoreSetAppService, StoreSetAppService>();
builder.Services.AddScoped<ICustSearchAppService, CustSearchAppService>();
builder.Services.AddScoped<ICaptchaAppService, CaptchaAppService>();
builder.Services.AddScoped<IContactAppService, ContactAppService>();
// ContactAppService 建構子需要匯出範本解析器；前台送出聯絡表單也會解析此服務，因此前台 DI 也必須註冊。
builder.Services.AddScoped<ExportTemplateResolver>();
builder.Services.AddScoped<IRemoteAppService, RemoteAppService>();
builder.Services.AddScoped<IPermissionsAppService, PermissionsAppService>();
builder.Services.AddScoped<IBonusManagementAppService, BonusManagementAppService>();
builder.Services.AddScoped<IJsonObjectAppService, JsonObjectAppService>();
builder.Services.AddScoped<ISitemap, Sitemap>();
builder.Services.AddScoped<ILlmsTxt, LlmsTxt>();
builder.Services.AddScoped<IHtmlProcessor, HtmlProcessor>();
builder.Services.AddScoped<ITemplatesApplicationService, TemplatesApplicationService> ();
builder.Services.AddScoped<ICookieManagerAppService, CookieManagerAppService>();
builder.Services.AddScoped<IMailTemplateAppService, MailTemplateAppService>();
builder.Services.AddScoped<IWebsiteCacheStateAppService, WebsiteCacheStateAppService>();
builder.Services.AddScoped<IFrontRoleContextService, FrontRoleContextService>();
builder.Services.AddScoped<IProductDisplayPriceService, ProductDisplayPriceService>();
builder.Services.AddScoped<IHtmlSanitizeService, HtmlSanitizeService>();
builder.Services.AddScoped<IHtmlSanitizer, HtmlSanitizer>();
builder.Services.AddScoped<PageArtifactStore>();
builder.Services.AddScoped<PageTimingFilter>();
builder.Services.AddScoped<EtheriT.Coker.Application.SharedTables.SharedTableReader>();
builder.Services.AddScoped<EtheriT.Coker.Web.Public.Helpers.PreparedHtmlContent>();
builder.Services.AddAutoMapper(cfg => { cfg.AddProfile<CustomDtoMapper>();});
builder.Services.AddScoped<IMarketingAppService, MarketingAppService>();
builder.Services.AddScoped<ICheckoutDiscountService, CheckoutDiscountService>();
builder.Services.AddSingleton<RemoteTrackingTokenService>();
builder.Services.AddScoped<CdnClientIpResolver>();

builder.Services.AddSingleton<JumpRedirectCache>();
builder.Services.AddSingleton<NotFoundImageVerifier>();
builder.Services.AddSingleton<RuntimeMetricsReporter>();
builder.Services.AddHostedService<RuntimeMetricsReporter>(services => services.GetRequiredService<RuntimeMetricsReporter>());
builder.Services.AddHostedService<ImageDownloadCacheCleaner>();

if (!builder.Environment.IsDevelopment())
{
    builder.Services.Configure<ApiBehaviorOptions>(options =>
    {
        options.SuppressModelStateInvalidFilter = true;
    });
}

//註冊HttpClient
builder.Services.AddHttpClient("ThirdPartyClient_Line", client =>
{
    client.BaseAddress = new Uri(configuration.GetValue<string>("ThirdParty:Line:PaymentUrl"));
});
builder.Services.AddHttpClient("ThirdPartyClient_PCHome", client =>
{
    client.BaseAddress = new Uri(configuration.GetValue<string>("ThirdParty:PCHomePay:PaymentUrl"));
});
builder.Services.AddHttpClient("ThirdPartyClient_ECPay", client =>
{
    client.BaseAddress = new Uri(configuration.GetValue<string>("ThirdParty:ECPay:PaymentUrl"));
});
builder.Services.AddHttpClient("ThirdPartyClient_ECPayLogistics", client =>
{
    client.BaseAddress = new Uri(configuration.GetValue<string>("ThirdParty:ECPayLogistics:LogisticsUrl"));
});

builder.Services.AddResponseCompression(options =>
{
	options.EnableForHttps = true; // 啟用 HTTPS 壓縮
});


// 配置 Serilog
// 流量紀錄功能暫停使用。
// 此設定即使沒有符合 Filter 的訊息，Serilog File Sink 仍會在前台啟動時
// 於 VirtualDirectory:upload\logs 建立當日的 0 KB 檔案與缺少的父目錄。
// 未來若恢復，建議改用 RollingInterval.Day 與 retainedFileCountLimit 控制保留天數。
/*
string logPath = $"{configuration.GetValue<string>("VirtualDirectory:upload")}\\logs\\{DateTime.Now.Date.ToString("yyyy-MM-dd")}.txt";
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information() // 設定最低記錄層級
    .WriteTo.Console()          // 在控制台顯示日誌
    .WriteTo.File(logPath) // 輸出到檔案
    .Filter.ByIncludingOnly(logEvent =>
        logEvent.MessageTemplate.Text.Contains("IP:") &&
        logEvent.MessageTemplate.Text.Contains("URL:") &&
        logEvent.MessageTemplate.Text.Contains("User-Agent:") &&
        logEvent.MessageTemplate.Text.Contains("Request Size:") &&
        logEvent.MessageTemplate.Text.Contains("Response Size:"))
    .CreateLogger();

builder.Host.UseSerilog();
*/

var app = builder.Build();
app.UseMiddleware<PageTimingMiddleware>();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/App_Data", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next(context);
});
var runtimeMetrics = app.Services.GetRequiredService<RuntimeMetricsReporter>();
if (runtimeMetrics.Enabled)
{
    app.Use(async (context, next) =>
    {
        runtimeMetrics.BeginRequest();
        try { await next(context); }
        finally { runtimeMetrics.EndRequest(); }
    });
}
// Keep ahead of cookies, redirects, error-page re-execution and all MVC/DB work.
app.UseMiddleware<ScanPathBlockMiddleware>();

// 使用響應壓縮中間件
//app.UseResponseCompression();

// 中間件來記錄流量
//app.UseMiddleware<FlowSizeLogMiddleware>();

if (!app.Environment.IsProduction())
{
    IHostApplicationLifetime lifetime = app.Lifetime;
    // 檢查是否是應用程式的啟動階段
    lifetime.ApplicationStarted.Register(() =>
    {
        // 在應用程式啟動時執行一次的程式碼
        Console.WriteLine("應用程式已啟動，執行初始化程式碼...");

        // 在這裡可以做一些初始化的工作，例如註冊服務或設定狀態
    });
}
var antiforgery = app.Services.GetRequiredService<IAntiforgery>();

if (app.Environment.IsProduction()) 
{
    app.Use((context, next) =>
    {
        var requestPath = context.Request.Path.Value;
        if (context.Request.IsHttps &&
            (string.Equals(requestPath, "/", StringComparison.OrdinalIgnoreCase) || string.Equals(requestPath, "/home", StringComparison.OrdinalIgnoreCase))
        )
        {
            var tokenSet = antiforgery.GetAndStoreTokens(context);
            context.Response.Cookies.Append("XSRF-TOKEN", tokenSet.RequestToken!,
                new CookieOptions { HttpOnly = true, Secure = true, SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict });
        }
        return next(context);
    });
}
app.UseCookiePolicy(
    new CookiePolicyOptions
    {
        Secure = CookieSecurePolicy.Always,
        HttpOnly = HttpOnlyPolicy.Always,
        MinimumSameSitePolicy = Microsoft.AspNetCore.Http.SameSiteMode.Lax
    }
);
app.UseMiddleware<CookieHandlingMiddleware>();

//禁用X-HTTP-Method-Override
app.Use(async (context, next) =>
{
    if (context.Request.Headers.ContainsKey("X-HTTP-Method-Override"))
    {
        context.Request.Headers.Remove("X-HTTP-Method-Override");
    }
    await next();
});

// 定義共用的 OnPrepareResponse 委派
static void ConfigureStaticFileHeaders(StaticFileResponseContext ctx)
{
    var res = ctx.Context.Response;
    var req = ctx.Context.Request;

    // 固定 headers
    res.Headers["Accept-Ranges"] = "bytes";
    res.Headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains; preload";
    res.Headers["X-Content-Type-Options"] = "nosniff";

    // 判斷是否為版本化資源
    var isVersioned = req.Query.ContainsKey("v");
    if (isVersioned)
    {
        res.Headers["Cache-Control"] = "public,max-age=31536000,immutable";
        res.Headers["Expires"] = DateTime.UtcNow.AddYears(1).ToString("R");
    }
    else
    {
        res.Headers["Cache-Control"] = "no-cache";
        res.Headers.Remove("Expires");
    }

    // ---- 以下處理 Last-Modified / ETag（安全處理 PhysicalPath 可能為 null） ----
    if (!string.IsNullOrEmpty(ctx.File?.PhysicalPath) && File.Exists(ctx.File.PhysicalPath))
    {
        var fi = new FileInfo(ctx.File.PhysicalPath);
        var lastModifiedUtc = fi.LastWriteTimeUtc;

        // Last-Modified
        res.Headers["Last-Modified"] = lastModifiedUtc.ToString("R");

        // 弱 ETag（內容變動一定會變）
        var etag = $"W/\"{lastModifiedUtc.Ticks:x}-{fi.Length:x}\"";
        res.Headers["ETag"] = etag;
    }
    else
    {
        // 不強行產生 ETag / Last-Modified，避免錯誤或錯誤快取
        res.Headers.Remove("Last-Modified");
        res.Headers.Remove("ETag");
    }
}

// 新增一個 Middleware 處理 favicon.ico 的請求
app.Use(async (context, next) =>
{
    if (context.Request.Path == "/favicon.ico")
    {
        // 直接提供 /upload/favicon.ico 檔案
        var filePath = Path.Combine(builder.Configuration.GetValue<string>("VirtualDirectory:upload"), "favicon.ico");

        if (File.Exists(filePath))
        {
            context.Response.ContentType = "image/x-icon"; // 設定正確的 Content-Type
            await context.Response.SendFileAsync(filePath); // 直接提供檔案
            return; // 停止後續處理
        }
    }
    await next(); // 否則繼續處理其他請求
});

app.UseDefaultFiles();
//wwwroot資料夾下的文件
app.UseStaticFiles(new StaticFileOptions()
{
    OnPrepareResponse = ConfigureStaticFileHeaders
});
//upload資料夾下的靜態文件
//其他靜態文件
var fileProvider = new FileExtensionContentTypeProvider();
fileProvider.Mappings[".properties"] = "application/octet-stream";
fileProvider.Mappings[".bcmap"] = "image/svg+xml";
fileProvider.Mappings[".ftl"] = "application/l10n";
fileProvider.Mappings[".dwg"] = "image/vnd.dwg";
fileProvider.Mappings[".avif"] = "image/avif";

//app.UseVirtualDirectory("upload", builder.Configuration.GetValue<string>("VirtualDirectory:upload"));
// Upload 底下以底線開頭的目錄為後台保留區（例如 _Remove），不得由前台公開。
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
app.UseStaticFiles(new StaticFileOptions()
{
    FileProvider = new PhysicalFileProvider(builder.Configuration.GetValue<string>("VirtualDirectory:upload")),
    RequestPath = "/upload",
    OnPrepareResponse = ConfigureStaticFileHeaders,
    ContentTypeProvider = fileProvider
});
//子站靜態文件
List<string> childOrgNames = new List<string>();
builder.Configuration.GetSection("WebConfig:childSiteOrgName").Bind(childOrgNames);

List<string> childFilePath = new List<string>();
builder.Configuration.GetSection("WebConfig:childPath").Bind(childFilePath);

if (childOrgNames != null)
{
    for (int i = 0; i < childOrgNames.Count; i++)
    {
        //app.UseVirtualDirectory($"upload/{childOrgNames[i]}",childFilePath[i]);
        app.UseStaticFiles(new StaticFileOptions()
        {
            FileProvider = new PhysicalFileProvider(childFilePath[i]),
            RequestPath = $"/upload/{childOrgNames[i]}",
            OnPrepareResponse = ConfigureStaticFileHeaders,
            ContentTypeProvider = fileProvider
        });
    }
}

app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = fileProvider,
    OnPrepareResponse = ConfigureStaticFileHeaders
});

// 所有 upload provider 都未提供的資源直接回 404，包含 PDF／影片／無副檔名檔案。
// 不進入 HTML 緩衝、CSP 資料庫查詢或 PageController 的頁面回退。
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/upload", StringComparison.OrdinalIgnoreCase))
    {
        if (await OldUrlHandler.HandleAsync(context, filesOnly: true)) return;
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "text/plain; charset=utf-8";
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (!HttpMethods.IsHead(context.Request.Method))
            await context.Response.WriteAsync("404", context.RequestAborted);
        return;
    }
    await next(context);
});

// 靜態檔案先直接輸出，避免版本號處理將圖片、PDF 等完整緩衝到記憶體。
// 必須位於 ContentSecurityPolicyMiddleware 外層，共用一次 HTML 緩衝處理版本號與 nonce。
app.UseMiddleware<StaticFileVersionMiddleware>();

app.UseMiddleware<PreventHttpRequestSmugglingMiddleware>();
app.UseMiddleware<CdnTrustedProxyMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsProduction())
{
    app.UseExceptionHandler("/Error");
    app.UseStatusCodePagesWithReExecute("/Error/{0}");
    app.UseMiddleware<CustomBadRequestMiddleware>();
    app.UseHsts();
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
}
else {
    app.UseExceptionHandler("/Error");
    app.UseStatusCodePagesWithReExecute("/Error/{0}");
    app.UseMiddleware<CustomBadRequestMiddleware>();
    app.UseHsts();
    app.UseDeveloperExceptionPage();
}

app.UseHttpsRedirection();
app.UseMiddleware<ContentSecurityPolicyMiddleware>();

// Existing images have already been served by the static-file middleware above.
// Missing images must not fall through to PageController's home-page fallback,
// including direct navigation to an image outside /upload (for example /test.jpg).
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (!path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
        && fileProvider.TryGetContentType(path.Value ?? "", out var contentType)
        && contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
    {
        if (await OldUrlHandler.HandleAsync(context, filesOnly: true)) return;
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "text/plain; charset=utf-8";
        if (!HttpMethods.IsHead(context.Request.Method))
        {
            await context.Response.WriteAsync("404", context.RequestAborted);
        }
        return;
    }
    await next(context);
});

app.UseRouting();
app.UseMiddleware<RedirectMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "Robots",
    pattern: "robots.txt",
    defaults: new { controller = "Robots", action = "Index" }
);

app.MapControllerRoute(
    name: "LlmsTxt",
    pattern: "llms.txt",
    defaults: new { controller = "LlmsTxt", action = "Index" }
);

app.MapControllerRoute(
    name: "Sitemap",
    pattern: "sitemap.xml",
    defaults: new { controller = "Sitemap", action = "Index" }
);

app.MapControllerRoute(
    name: "SitemapLegacy",
    pattern: "Sitemap",
    defaults: new { controller = "Sitemap", action = "Legacy" }
);

// 舊版網站的 sitemap 網址，Search Console 可能還留著，永久轉到新版。
app.MapControllerRoute(
    name: "SitemapLegacyAshx",
    pattern: "tw/getXML/sitemaps.ashx",
    defaults: new { controller = "Sitemap", action = "Legacy" }
);

app.MapControllerRoute(
    name: "Verify",
    pattern: ".well-known/{option}/{key?}",
    defaults: new { controller = "Verify", action = "Index" }
);

app.MapControllerRoute(
    name: "api",
    pattern: "api/{controller=Home}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "Embed",
    pattern: "embed/posts/{id}",
    defaults: new { controller = "Page", action = "Embed" }
);

app.MapControllerRoute(
    name: "Page",
    pattern: "{website}/{key}/{option?}/{detailId?}/{search?}",
    defaults: new { controller = "Page", action = "Index" },
    constraints: new { website = new NotEqual(new List<string> { "upload", "css", "js", "images", "Shared", "lib" }) }
);

app.MapControllerRoute(
    name: "default",
    pattern: "{key?}/{option?}/{detailId?}/{search?}",
    defaults: new { controller = "Page", action = "Index" },
    constraints: new { key = new NotEqual(new List<string> { "upload", "css", "js", "images", "Shared", "lib" }) }
);

app.Run();
