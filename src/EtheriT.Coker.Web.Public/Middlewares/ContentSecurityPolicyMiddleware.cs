using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using EtheriT.Coker.Application.Shared.Processor;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Web.Public.Middlewares
{
    public class ContentSecurityPolicyMiddleware
    {
        internal static readonly object RewriteNonceKey = new();
        private readonly RequestDelegate _next;
        private readonly IServiceProvider _serviceProvider;
        private readonly IWebHostEnvironment _env;
        private readonly IConfiguration _configuration;

        public ContentSecurityPolicyMiddleware(RequestDelegate next,
            IServiceProvider serviceProvider,
            IWebHostEnvironment env,
            IConfiguration configuration)
        {
            _next = next;
            _serviceProvider = serviceProvider;
            _env = env;
            _configuration = configuration;
        }
        public async Task InvokeAsync(HttpContext context)
        {
            if (context.Request.Path.StartsWithSegments("/api/File/DecryptFile"))
            {
                await _next(context);
                return;
            }

            if (IsCrawlerMetadataRequest(context.Request.Path))
            {
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                await _next(context);
                return;
            }

            var nonce = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            using (var scope = _serviceProvider.CreateScope())
            {
                long siteId = _configuration.GetValue<long>("WebConfig:SiteId");
                var backstageUrl = _configuration.GetValue<string>("WebConfig:BackstageUrl") ?? "";
                var backstageHost = "";
                if (Uri.TryCreate(backstageUrl, UriKind.Absolute, out var uri))
                {
                    // 只取 scheme://host(:port) 這一段，避免 path
                    backstageHost = $"{uri.Scheme}://{uri.Host}{(uri.IsDefaultPort ? "" : $":{uri.Port}")}";
                }

                var dbContext = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
                // 只讀取 CSP 判斷需要的值，不載入／追蹤整筆設定或金流憑證。
                var inlineSetting = await dbContext.StoreSetDetail
                    .Where(e => e.FK_WebsiteId == siteId && e.FK_StoreSetId == 2)
                    .Select(e => e.value)
                    .FirstOrDefaultAsync(context.RequestAborted);
                string selfInline = $"nonce-{nonce}";
                string connectSrc = $"'self' *";
                context.Items["CSPNonce"] = nonce;
                bool isPaymentPage = context.Request.Path.HasValue &&
                    (context.Request.Path.Value.EndsWith("/ShoppingCar", StringComparison.OrdinalIgnoreCase) ||
                     context.Request.Path.Value.EndsWith("/Member", StringComparison.OrdinalIgnoreCase));
                bool allowsInlineContent = false;
                if (string.IsNullOrEmpty(inlineSetting) && isPaymentPage)
                {
                    var paymentSetting = await dbContext.ThirdPartyKeypairValues
                        .Where(e => e.FK_WebsiteId == siteId && e.FK_ThirdPartyKeypairId == 11)
                        .Select(e => e.Value)
                        .FirstOrDefaultAsync(context.RequestAborted);
                    allowsInlineContent = !string.IsNullOrEmpty(paymentSetting);
                }

                if (!string.IsNullOrEmpty(inlineSetting) || allowsInlineContent)
                {
                    selfInline = $"unsafe-inline";
                }
                if (_env.IsProduction())
                {
                    connectSrc = $"'self' {backstageHost} *.google.com *.google-analytics.com *.googleapis.com *.googleadservices.com https://ad.doubleclick.net https://stats.g.doubleclick.net https://ecpg-stage.ecpay.com.tw https://ecpg.ecpay.com.tw";
                }

                var scriptSrc = AppendAdditionalSources(
                    $"'self' '{selfInline}' *.google.com *.googletagmanager.com *.googleadservices.com *.googleapis.com *.facebook.net *.jquery.com *.yimg.com *.google-analytics.com translate.google.com scaleflex.cloudimg.io googleads.g.doubleclick.net d.line-scdn.net cdn.ckeditor.com www.instagram.com platform.twitter.com www.threads.com www.threads.net https://ecpg-stage.ecpay.com.tw https://ecpg.ecpay.com.tw https://applepay.cdn-apple.com logistics-stage.ecpay.com.tw logistics.ecpay.com.tw postgate-stage.ecpay.com.tw postgate.ecpay.com.tw glogistics.ecpay.com.tw https://cdn.jsdelivr.net",
                    "AdditionalScripts");
                var styleSrc = AppendAdditionalSources(
                    $"'self' '{selfInline}' {ExternalStylesheetPolicy.CspSourceExpression}",
                    "AdditionalStyles");
                var fontSrc = AppendAdditionalSources(
                    "'self' data: fonts.gstatic.com cdnjs.cloudflare.com use.fontawesome.com https://ecpg-stage.ecpay.com.tw https://ecpg.ecpay.com.tw https://applepay.cdn-apple.com logistics-stage.ecpay.com.tw logistics.ecpay.com.tw postgate-stage.ecpay.com.tw postgate.ecpay.com.tw",
                    "AdditionalFonts");
                var imageSrc = AppendAdditionalSources(
                    "'self' *.ezsale.tw *.facebook.com https://static.xx.fbcdn.net https://usage.trackjs.com *.yahoo.com *.google.com *.google.com.tw *.google-analytics.com *.googletagmanager.com *.gstatic.com *.googleapis.com *.youtube.com i.ytimg.com *.cdninstagram.com pbs.twimg.com abs.twimg.com ton.twimg.com ad.doubleclick.net googleads.g.doubleclick.net tr.line.me cdn.ckeditor.com i.imgur.com lh3.googleusercontent.com cdn.discordapp.com githubusercontent.com images.unsplash.com cdn.pixabay.com res.cloudinary.com scaleflex.cloudimg.io data: blob: https://ecpg-stage.ecpay.com.tw https://ecpg.ecpay.com.tw logistics-stage.ecpay.com.tw logistics.ecpay.com.tw postgate-stage.ecpay.com.tw postgate.ecpay.com.tw",
                    "AdditionalImages");
                var frameSrc = AppendAdditionalSources(
                    "'self' *.ezsale.tw *.google.com *.google.com.tw *.youtube.com *.youtube-nocookie.com *.facebook.com *.instagram.com *.threads.com *.threads.net platform.twitter.com syndication.twitter.com *.googletagmanager.com *.doubleclick.net v.qq.com https://applepay.cdn-apple.com/",
                    "AdditionalFrames");
                connectSrc = AppendAdditionalSources(connectSrc, "AdditionalConnections");
                connectSrc += " https://syndication.twitter.com https://www.threads.com https://www.threads.net https://graph.facebook.com https://www.facebook.com";
                // 只有開啟 RemoteJs 前端監控的站台（研發站）才放行 remotejs.com，其餘站台維持最小權限
                bool isRemoteJsEnabled = _configuration.GetValue<bool>("RemoteJs:Enabled", false);
                if (isRemoteJsEnabled)
                {
                    scriptSrc += " https://remotejs.com";
                    connectSrc += " https://remotejs.com wss://remotejs.com";
                }
                var frameAncestors = AppendAdditionalSources(
                    "'self' *.ezsale.tw",
                    "AdditionalFrameAncestors");

                // 將 nonce 存入 HttpContext.Items

                // 添加 CSP(內容限制) header
                // google 翻譯 script-src、style-src要加上 'unsafe-inline' 目前還找不到解決方案 
                context.Response.Headers["Content-Security-Policy"] =
                    $"default-src 'self';" +
                    $"script-src {scriptSrc}; " +
                    $"style-src {styleSrc}; " +
                    $"font-src {fontSrc}; " +
                    $"img-src {imageSrc}; " +
                    $"frame-src {frameSrc};" +
                    $"connect-src {connectSrc};" +
                    $"frame-ancestors {frameAncestors};" +
                    $"form-action 'self' https://ecpg-stage.ecpay.com.tw https://ecpg.ecpay.com.tw https://logistics-stage.ecpay.com.tw https://logistics.ecpay.com.tw;" +
                    $"base-uri 'self';" +
                    $"object-src 'none';";
                //cache 限制設定：Antiforgery 產生 token 時會把 Cache-Control 覆寫成 "no-cache, no-store"，
                //改在回應送出前才設定，確保最後輸出的是完整版本
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate, private";
                    return Task.CompletedTask;
                });
                //Pragma 為http 1.0以下使用，以上已被 Cache-Control取代
                context.Response.Headers["Pragma"] = "no-cache";
                context.Response.Headers["Expires"] = "0";
                //防止瀏覽器進行 MIME 嗅探
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                //舊瀏覽器不認 CSP frame-ancestors，補 X-Frame-Options；新瀏覽器兩者並存時以 frame-ancestors 為準，*.ezsale.tw 仍可嵌入
                context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
            }
            bool bypassBodyRewrite = context.Request.Path.HasValue &&
                (context.Request.Path.Value.EndsWith("/api/Captcha/index", StringComparison.OrdinalIgnoreCase) ||
                 context.Request.Path.Value.EndsWith("/ShoppingCar", StringComparison.OrdinalIgnoreCase));
            // 由外層版本號 middleware 共用一次 HTML 緩衝，亦涵蓋動態 HTML 中的 script。
            context.Items[RewriteNonceKey] = bypassBodyRewrite ? null : nonce;
            await _next(context);
        }

        private static bool IsCrawlerMetadataRequest(PathString path)
        {
            var value = path.Value?.TrimEnd('/');
            return string.Equals(value, "/robots.txt", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "/sitemap.xml", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "/sitemap", StringComparison.OrdinalIgnoreCase);
        }

        private string AppendAdditionalSources(string currentSources, string settingName)
        {
            var additionalSources = _configuration
                .GetSection($"ContentSecurityPolicy:{settingName}")
                .GetChildren()
                .Select(item => item.Value?.Trim())
                .Where(IsValidAdditionalSource)
                .Distinct(StringComparer.OrdinalIgnoreCase);

            return string.Join(" ", new[] { currentSources }.Concat(additionalSources!));
        }

        private static bool IsValidAdditionalSource(string? source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            // 每一筆只能是一個來源，避免設定值透過分號或空白插入其他 CSP 規則。
            return source.IndexOfAny([';', ',', '\r', '\n', '\t', ' ']) < 0;
        }
    }
}
