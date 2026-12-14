using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu;
using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using HtmlAgilityPack;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EtheriT.Coker.Application.SiteCrawl;

internal sealed record SiteLayoutSelection(
    IReadOnlyList<SiteLayoutScanner.LayoutPage> Pages,
    SiteLayoutScanner.LayoutPage? BannerPage,
    SiteLayoutScanner.LayoutPage? FooterPage);

public sealed class SiteContentImporter(SiteCrawlHtml html, SiteGalleryBuilder gallery, IWebMenuApplication webMenu, IHtmlSanitizer sanitizer,
    CokerDbContext db, LoginUserData user, SiteCrawlMenuContent menuContent, ILogger<SiteContentImporter> logger)
{
    // 不能用 VisibleHeader=false：前台會把整個 <header> 連主選單一起藏掉。
    private const string HideGlobalBanner = "header #banner,header .image-wh,header .full-banner{display:none !important;}";
    // 舊站空白頁匯入後的內容（使用者 2026-12-04 要求），只用 Bootstrap class，不寫 inline style。
    private const string EmptyPageClass = "import-empty-page";
    private const string EmptyPageHtml =
        "<div class=\"container " + EmptyPageClass + " py-5\"><p class=\"text-center text-muted mb-0\">暫無資料</p></div>";
    private static readonly string[] NoiseClasses = ["hide", "popularity", "loader", "img_icon_menu_row", "img_icon_menu"];
    private const string LoadingStateClass = "opacity";
    private const string LoadingStateSelector =
        "descendant-or-self::*[contains(concat(' ',normalize-space(@class),' '),' " + LoadingStateClass + " ')]";
    // img_icon_menu：舊站列表的「圖文｜圖片｜文字」切換鈕；lroadingBox：列表載入動畫圖。都靠舊站 JS，新站沒有作用。
    // hd_marquee：首頁沒有 #cont、內文是整個 body，跑馬燈已匯入成全站跑馬燈，內文不再放一份。
    private static readonly string[] NoiseIds = ["list_ctrl", "pageBlock", "titleBlock", "hd_marquee", "lroadingBox", "scrollLen"];
    private const string HiddenClass = "hide";
    // 舊站首頁整頁包在 #wrap.hide 裡、等 JS 載完才拿掉 hide（superiorlink default1.asp）：包著版頭或頁尾的 .hide 是載入遮罩，不是隱藏內容。
    private const string LoadingCover =
        ".//*[contains(concat(' ',normalize-space(@class),' '),' " + HiddenClass + " ')][.//header or .//footer or .//*[@id='bannerCont' or @id='foot']]";
    private const string PageChrome = ".//header|.//nav|.//footer|.//aside|.//*[@role='navigation' or @role='banner' or @role='contentinfo']";

    internal async Task ImportAsync(SiteLayoutSelection layout, IReadOnlySet<long> handledMenuIds, SiteLayoutResult result,
        Func<Task> checkpoint, CancellationToken token)
    {
        var menus = result.ImportedMenus
            .Where(SiteLayoutScanner.CanHoldContent)
            .GroupBy(menu => SiteLayoutScanner.PageKey(new Uri(menu.SourceUrl!)))
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var websiteId = await user.GetWebsiteId();
        var recipient = await FormRecipientAsync(websiteId, token);
        var matched = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in layout.Pages.Where(page => page.Content != null))
        {
            await checkpoint();
            var key = SiteLayoutScanner.PageKey(page.Url);
            if (!menus.TryGetValue(key, out var menu) || !matched.Add(key)) continue;
            if (handledMenuIds.Contains(menu.Id)) continue; // 列表頁已改用文章匯入目錄元件
            result.Logs.EnterPage(page.Url, menu.Title);
            try
            {
                await ImportPageAsync(page, menu, layout, websiteId, recipient, result, checkpoint, token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !token.IsCancellationRequested)
            {
                logger.LogError(ex, "Site crawl content import failed for menu {MenuId}", menu.Id);
                result.AddError($"選單「{menu.Title}」的內容匯入失敗，請查看匯入紀錄。", ex);
            }
        }
        foreach (var (key, menu) in menus)
            if (!matched.Contains(key))
                result.AddErrorAt(new Uri(menu.SourceUrl!), menu.Title, $"選單「{menu.Title}」沒有抓到對應的頁面內容。");
    }

    private async Task ImportPageAsync(SiteLayoutScanner.LayoutPage page, ImportedSiteMenu menu, SiteLayoutSelection layout,
        long websiteId, SiteFormRecipient recipient, SiteLayoutResult result, Func<Task> checkpoint, CancellationToken token)
    {
        if (await menuContent.PrepareAsync(websiteId, menu, page, result, token) is not { } write) return;
        var ownBanner = layout.BannerPage != null && !SiteLayoutScanner.IsSameSection(page.Banner, page.Url,
            layout.BannerPage.Banner, layout.BannerPage.Url);
        var ownFooter = layout.FooterPage != null && !SiteLayoutScanner.IsSameSection(page.Footer, page.Url,
            layout.FooterPage.Footer, layout.FooterPage.Url);

        result.ContentSource = SiteLayoutResult.SourceName(menu.Title, page.Url, "頁面");
        var useGallery = page.Article != null && SiteImportTemplates.HasGallery(page.Content!);
        var built = useGallery
            ? await gallery.BuildAsync(PrepareContent(page.Content!), page.Url, websiteId, isArticle: false,
                page.SubTitle ?? MenuPageTitle(page, menu), result, checkpoint, token)
            : await BuildPageAsync(page, ownBanner, ownFooter, recipient, result, checkpoint, token);
        if (built == null)
        {
            // 舊站這頁空白：新站寫「暫無資料」，不留空白頁；新站已有內容時不覆蓋（衝突時交給使用者選）。
            if ((write.Content.IsEmpty || write.Content.Html?.Contains(EmptyPageClass, StringComparison.Ordinal) == true
                    || write.Decision == SiteCrawlImportDecision.Conflict)
                && await menuContent.CanWriteAsync(websiteId, menu, write, EmptyPageHtml, "", result, token))
            {
                var saved = await webMenu.importConten(new MenuSaveContenDto
                {
                    Id = checked((int)menu.Id),
                    SaveHtml = EmptyPageHtml,
                    SaveCss = ""
                });
                if (!saved.Success)
                {
                    logger.LogWarning("Site crawl empty page save failed for menu {MenuId}: {Reason}", menu.Id, saved.Error);
                    result.AddError($"選單「{menu.Title}」的暫無資料內容儲存失敗，請查看匯入紀錄。", saved.Error);
                    return;
                }
                await menuContent.CompleteAsync(websiteId, menu, write, result);
            }
            else if (write.Decision == SiteCrawlImportDecision.Write && !write.Content.IsEmpty)
                result.AddError($"選單「{menu.Title}」的來源頁面沒有內容，未覆蓋。");
            return;
        }

        await checkpoint();
        // 沒套樣板的頁面一律用 container 包起來（使用者 2026-12-07 要求）；樣板自己有 container，
        // 一般頁面在 BuildPageAsync 包（頁尾要留在外面），這裡只處理相簿沒套成樣板的頁面。
        if (useGallery && !built.UsedTemplate)
        {
            var title = PageTitleHtml(page.SubTitle);
            built = built with { Html = $"<div class=\"container\">{title}{built.Html}</div>", Css = WithTitleCss(title, built.Css) };
        }
        var css = ownBanner ? built.Css + "\n" + HideGlobalBanner : built.Css;
        if (!await menuContent.CanWriteAsync(websiteId, menu, write, built.Html, css, result, token, hideGlobalFooter: ownFooter)) return;
        var response = await webMenu.importConten(new MenuSaveContenDto
        {
            Id = checked((int)menu.Id),
            SaveHtml = built.Html,
            SaveCss = css
        });
        if (!response.Success)
        {
            logger.LogWarning("Site crawl content save failed for menu {MenuId}: {Reason}", menu.Id, response.Error);
            result.AddError($"選單「{menu.Title}」的內容儲存失敗，請查看匯入紀錄。", response.Error);
            return;
        }

        await menuContent.CompleteAsync(websiteId, menu, write, result);
        if (ownFooter) await HideGlobalFooterAsync(menu.Id, websiteId, token);
        if (built.UsedTemplate) result.ArticleTemplatesApplied++;
        result.PagesImported++;
    }

    private async Task<SiteGalleryContent?> BuildPageAsync(SiteLayoutScanner.LayoutPage page, bool ownBanner, bool ownFooter,
        SiteFormRecipient recipient, SiteLayoutResult result, Func<Task> checkpoint, CancellationToken token)
    {
        var wrapper = HtmlNode.CreateNode("<div></div>");
        var container = HtmlNode.CreateNode("<div class=\"container\"></div>");
        wrapper.AppendChild(container);
        if (ownBanner && page.Banner != null)
        {
            // 頁面自己的版頭（例 superiorlink 首頁輪播和內頁不同）是腳本讀出的輪播時，轉成新站輪播，不要變成一疊圖片。
            var banner = HtmlNode.CreateNode("<div></div>");
            banner.AppendChild(page.Banner.CloneNode(true));
            SiteSwiperMarkup.ConvertCarousels(banner);
            foreach (var child in banner.ChildNodes.ToArray()) container.AppendChild(child);
        }
        // 舊站內頁的標題圖（#titleImg）在內文區外面，原本只有文章子頁會放（例 drhsu-biotech 聯絡我們上方的圖被略過）。
        if (page.TitleImage != null)
            container.AppendChild(HtmlNode.CreateNode(
                $"<div class=\"text-center mb-3\"><img class=\"img-fluid\" src=\"{System.Web.HttpUtility.HtmlAttributeEncode(page.TitleImage.AbsoluteUri)}\" " +
                $"alt=\"{System.Web.HttpUtility.HtmlAttributeEncode(page.SubTitle ?? page.Title ?? "")}\"></div>"));
        if (page.MissedImages is { Count: > 0 } missed)
            result.AddWarningAt(page.Url, $"舊站頁面有 {missed.Count} 張圖片不在內文區，沒有匯入，請人工確認：" +
                string.Join("、", missed.Take(5).Select(x => Path.GetFileName(x.AbsolutePath))) + (missed.Count > 5 ? " 等" : ""));
        var title = PageTitleHtml(page.SubTitle);
        if (title != null) container.AppendChild(HtmlNode.CreateNode(title));
        foreach (var child in PrepareContent(page.Content!).ChildNodes.ToArray()) container.AppendChild(child.CloneNode(true));
        // 頁尾不用 container 包（使用者 2026-12-07 要求）。
        if (ownFooter && page.Footer != null) wrapper.AppendChild(PrepareFooter(page.Footer));

        var forms = SiteFormConverter.Extract(wrapper, recipient);
        var css = await html.CleanAsync(wrapper, page.Url, result, allowIframes: true, checkpoint, token);
        SiteFormConverter.Restore(wrapper, forms);
        result.FormsConverted += forms.Count;
        // 只有補上的標題、舊站內文是空的：仍當空白頁處理（寫「暫無資料」）。
        return HasContent(WithoutPageTitle(wrapper))
            ? new SiteGalleryContent(sanitizer.SanitizePublicHtml(wrapper.InnerHtml), WithTitleCss(title, sanitizer.SanitizePublicCss(css)), false)
            : null;
    }

    // 舊站標題在 #titleBlock 的 h2#sub_title，位置在 #cont 外面，只抓 #cont 會漏掉（例 sf2 公司簡介）。
    // 一般頁補上和文章同樣式的標題列（使用者 2026-12-14 要求）；舊站沒有 #sub_title 就不補。
    private const string PageTitleClass = "import-article-title";
    private const string PageTitleSelector = ".//*[contains(concat(' ',normalize-space(@class),' '),' " + PageTitleClass + " ')]";

    private static string? PageTitleHtml(string? subTitle) =>
        string.IsNullOrWhiteSpace(subTitle) ? null
            : $"<div class=\"{PageTitleClass} mb-3\"><span class=\"d-inline-block fw-bold p-2\">{System.Net.WebUtility.HtmlEncode(subTitle.Trim())}</span></div>";

    private static string WithTitleCss(string? titleHtml, string css) =>
        titleHtml == null ? css : SiteBuiltInTemplates.ArticleTitleCss + "\n" + css;

    private static HtmlNode WithoutPageTitle(HtmlNode wrapper)
    {
        var copy = wrapper.CloneNode(true);
        foreach (var title in copy.SelectNodes(PageTitleSelector)?.ToArray() ?? []) title.Remove();
        return copy;
    }

    private async Task HideGlobalFooterAsync(long menuId, long websiteId, CancellationToken token)
    {
        var entity = await db.WebMenus.FirstOrDefaultAsync(x => x.Id == menuId && x.FK_WebsiteId == websiteId, token);
        if (entity is not { VisibleFooter: true }) return;
        entity.VisibleFooter = false;
        await user.SaveChanges(entity);
    }

    // 舊站沒有 #sub_title 時的備案：左欄給這頁的名稱（例 飯店設施直接連到「泡湯游泳」的文章頁）；左欄沒有這頁時用選單名稱。
    private static string MenuPageTitle(SiteLayoutScanner.LayoutPage page, ImportedSiteMenu menu)
    {
        var key = SiteLayoutScanner.PageKey(page.Url);
        return page.SectionLinks?.FirstOrDefault(link => link.Url != null && SiteLayoutScanner.PageKey(link.Url) == key)?.Title
            ?? menu.SourceTitle.Trim();
    }

    internal static HtmlNode PrepareContent(HtmlNode content)
    {
        var node = content.CloneNode(true);
        if (node.Name == "body")
            foreach (var cover in node.SelectNodes(LoadingCover) ?? Enumerable.Empty<HtmlNode>())
                cover.RemoveClass(HiddenClass);
        foreach (var noise in node.SelectNodes(NoiseSelector()) ?? Enumerable.Empty<HtmlNode>())
            noise.Remove();
        if (node.Name == "body")
            foreach (var chrome in node.SelectNodes(PageChrome) ?? Enumerable.Empty<HtmlNode>())
                chrome.Remove();
        // 舊站載入中狀態：#moduleCont.opacity > .span12 { opacity:0 }，等舊站 JS 載完才拿掉 class；新站沒有那段 JS，內容會一直透明。
        foreach (var loading in node.SelectNodes(LoadingStateSelector) ?? Enumerable.Empty<HtmlNode>())
            loading.RemoveClass(LoadingStateClass);
        RemovePageJump(node);
        SiteSwiperMarkup.ConvertCarousels(node);
        SiteLegacyBootstrap.Convert(node);
        return node;
    }

    // 舊站下載頁的「前往：1」分頁下拉靠舊站 JS 動作，新站沒有作用；拿掉後空的外層一併移除。
    private static void RemovePageJump(HtmlNode node)
    {
        foreach (var item in node.SelectNodes(".//select[@id='pageJump'] | .//label[@for='pageJump']")?.ToArray() ?? [])
        {
            var holder = item.ParentNode;
            item.Remove();
            while (holder != null && holder != node && !HasContent(holder))
            {
                var parent = holder.ParentNode;
                holder.Remove();
                holder = parent;
            }
        }
    }

    // 舊站頁尾最外層常自帶 container（例 dingyu9989 #foot.container），拿掉讓頁尾滿版；裡面的 container 是內容排版，保留。
    // 新站頁尾外層是置中的 flex 欄，沒有寬度會縮成內容寬，舊站用百分比寬度＋浮動排的頁尾會被擠成直排（drhsu-biotech），要補滿版。
    internal static HtmlNode PrepareFooter(HtmlNode footer)
    {
        var node = footer.CloneNode(true);
        node.RemoveClass("container");
        node.AddClass("w-100");
        SiteLegacyBootstrap.Convert(node);
        return node;
    }

    private static string NoiseSelector()
    {
        var classes = NoiseClasses.Select(name => $"contains(concat(' ',normalize-space(@class),' '),' {name} ')");
        var ids = NoiseIds.Select(id => $"@id='{id}'");
        return $".//comment()|.//*[{string.Join(" or ", classes.Concat(ids))}]";
    }

    internal static bool HasContent(HtmlNode node) =>
        !string.IsNullOrWhiteSpace(HtmlEntity.DeEntitize(node.InnerText)) || node.SelectSingleNode(".//img|.//iframe|.//form") != null;

    // 舊站表單的收件信箱存在舊站後台、HTML 抓不到，使用者決定先一律用佔位信箱，上線前再到編輯器改成正式信箱。
    private const string PlaceholderFormRecipient = "temple@testmail.com";

    private async Task<SiteFormRecipient> FormRecipientAsync(long websiteId, CancellationToken token)
    {
        var site = await db.Websites.Where(x => x.Id == websiteId)
            .Select(x => new { x.Contact, x.Title })
            .FirstOrDefaultAsync(token);
        var title = string.IsNullOrWhiteSpace(site?.Contact) ? site?.Title ?? "" : site.Contact;
        return new SiteFormRecipient(PlaceholderFormRecipient, title);
    }
}
