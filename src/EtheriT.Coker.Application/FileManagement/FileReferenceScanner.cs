using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application.FileManagement
{
    public interface IFileReferenceScanner
    {
        Task<HashSet<long>> GetReferencedFileIdsAsync(
            long websiteId,
            CancellationToken cancellationToken = default);
    }

    public sealed class FileReferenceScanner : IFileReferenceScanner
    {
        private static readonly Regex UploadPathRegex = new(
            "/upload/[^\\s\\\"'<>\\)\\(]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly CokerDbContext db;

        public FileReferenceScanner(CokerDbContext db)
        {
            this.db = db;
        }

        public async Task<HashSet<long>> GetReferencedFileIdsAsync(
            long websiteId,
            CancellationToken cancellationToken = default)
        {
            var website = await db.Websites
                .AsNoTracking()
                .Where(item => item.Id == websiteId)
                .Select(item => new
                {
                    item.OrgName,
                    item.DefaultUrl,
                    item.Icon,
                    item.Logo,
                    item.Css,
                    item.Description,
                    item.Statement
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (website == null)
                return new HashSet<long>();

            var uploads = await db.FileUploads
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId)
                .Select(item => new
                {
                    item.Id,
                    item.GuidKey,
                    item.DownloadFileName
                })
                .ToListAsync(cancellationToken);
            var uploadsByPath = uploads
                .Where(item => !string.IsNullOrWhiteSpace(item.DownloadFileName))
                .GroupBy(item => NormalizeUploadPath(item.DownloadFileName!, website.OrgName), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(item => item.Id).ToArray(),
                    StringComparer.OrdinalIgnoreCase);
            var uploadPathById = uploads
                .Where(item => !string.IsNullOrWhiteSpace(item.DownloadFileName))
                .ToDictionary(
                    item => item.Id,
                    item => NormalizeUploadPath(item.DownloadFileName!, website.OrgName));
            // 外站匯入的 GuidKey 是依來源網址算出的，重新匯入會留下同 key 的多筆，不能假設唯一。
            var uploadIdsByGuid = uploads.ToLookup(item => item.GuidKey, item => item.Id);
            var uploadIds = uploads.Select(item => item.Id).ToHashSet();

            var activeBindings = await (
                from binding in db.FileBinds.AsNoTracking()
                join upload in db.FileUploads.IgnoreQueryFilters().AsNoTracking()
                    on binding.FK_FileUploadId equals (long?)upload.Id
                where !binding.IsDeleted && upload.FK_WebsiteId == websiteId
                select new { FileUploadId = upload.Id, binding.MediaLink, binding.AreaKey }
            ).ToListAsync(cancellationToken);
            var referenced = activeBindings
                .Select(item => item.FileUploadId)
                .ToHashSet();

            var indexedReferenceIds = await db.FileReferences.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId
                    && !item.IsDeleted
                    && item.FK_FileUploadId.HasValue)
                .Select(item => item.FK_FileUploadId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken);
            referenced.UnionWith(indexedReferenceIds);

            var texts = new List<string?>
            {
                website.DefaultUrl,
                website.Icon,
                website.Logo,
                website.Css,
                website.Description,
                website.Statement
            };
            // 舊商品圖片主要由 FileBind.MediaLink 顯示；即使 FileUpload 關聯資料曾有
            // 重複或搬移，仍必須以實際使用中的路徑保護對應實體檔案。
            texts.AddRange(activeBindings.Select(item => item.MediaLink));
            // 外嵌影片的自訂封面沒有自己的 FileBind，路徑只記在影片關聯的 AreaKey。
            texts.AddRange(activeBindings.Select(item => item.AreaKey));
            await AppendContentTextsAsync(texts, websiteId, cancellationToken);

            // 檔名含空白、括號或引號時，擷取到的路徑會在該字元中斷；先依中斷前的部分找出候選，再比對完整檔名。
            var interruptedPaths = uploadsByPath.Keys
                .Select(path => (Path: path, Prefix: NormalizeUploadPath(UploadPathRegex.Match(path).Value, website.OrgName)))
                .Where(item => item.Prefix.Length > 0 && item.Prefix.Length < item.Path.Length)
                .ToLookup(item => item.Prefix, item => item.Path, StringComparer.OrdinalIgnoreCase);

            foreach (var text in texts.Where(value => !string.IsNullOrWhiteSpace(value)))
            {
                var decoded = DecodeText(text!);
                foreach (Match match in UploadPathRegex.Matches(decoded))
                {
                    var path = NormalizeUploadPath(match.Value, website.OrgName);
                    if (interruptedPaths.Contains(path))
                    {
                        var following = NormalizeUploadPath(
                            decoded.Substring(match.Index, Math.Min(2000, decoded.Length - match.Index)), website.OrgName);
                        foreach (var fullPath in interruptedPaths[path]
                            .Where(item => following.StartsWith(item, StringComparison.OrdinalIgnoreCase)))
                            referenced.UnionWith(uploadsByPath[fullPath]);
                    }
                    if (!uploadsByPath.TryGetValue(path, out var ids))
                        continue;

                    foreach (var id in ids)
                        referenced.Add(id);
                }
            }

            var relations = await (
                from relation in db.FileBindMores.AsNoTracking()
                join upload in db.FileUploads.IgnoreQueryFilters().AsNoTracking()
                    on relation.FK_FileUploadId equals (long?)upload.Id
                where !relation.IsDeleted && upload.FK_WebsiteId == websiteId
                select new { relation.FK_FileBindGuid, FileId = upload.Id }
            ).ToListAsync(cancellationToken);
            var familyEdges = new Dictionary<long, HashSet<long>>();
            foreach (var relation in relations)
            {
                if (!uploadIds.Contains(relation.FileId))
                    continue;

                foreach (var parentId in uploadIdsByGuid[relation.FK_FileBindGuid])
                {
                    AddFamilyEdge(familyEdges, parentId, relation.FileId);
                    AddFamilyEdge(familyEdges, relation.FileId, parentId);
                }
            }

            var queue = new Queue<long>(referenced);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();

                // 舊資料可能有多筆 FileUpload 指向同一實體路徑。只要其中一筆有引用，
                // 其他同路徑紀錄也不能列入清理，否則搬檔時會讓真正使用中的圖片掉圖。
                if (uploadPathById.TryGetValue(current, out var currentPath)
                    && uploadsByPath.TryGetValue(currentPath, out var samePathIds))
                {
                    foreach (var samePathId in samePathIds)
                    {
                        if (referenced.Add(samePathId))
                            queue.Enqueue(samePathId);
                    }
                }

                if (familyEdges.TryGetValue(current, out var family))
                {
                    foreach (var familyId in family)
                    {
                        if (referenced.Add(familyId))
                            queue.Enqueue(familyId);
                    }
                }
            }

            return referenced;
        }

        private async Task AppendContentTextsAsync(
            List<string?> texts,
            long websiteId,
            CancellationToken cancellationToken)
        {
            var articles = await db.Article.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => new
                {
                    item.SaveHtml, item.SaveCss, item.Html, item.Css,
                    item.NewsletterHtml, item.NewsletterCss, item.DataJson,
                    item.Description, item.Subtitle, item.LinkUrl, item.FieldDataJson
                }).ToListAsync(cancellationToken);
            articles.ForEach(item => texts.AddRange(new[] {
                item.SaveHtml, item.SaveCss, item.Html, item.Css,
                item.NewsletterHtml, item.NewsletterCss, item.DataJson,
                item.Description, item.Subtitle, item.LinkUrl, item.FieldDataJson
            }));

            var menus = await db.WebMenus.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => new {
                    item.SaveHtml, item.SaveCss, item.Html, item.Css,
                    item.icon, item.LinkUrl, item.Description
                }).ToListAsync(cancellationToken);
            menus.ForEach(item => texts.AddRange(new[] {
                item.SaveHtml, item.SaveCss, item.Html, item.Css,
                item.icon, item.LinkUrl, item.Description
            }));

            var products = await db.Prods.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => new {
                    item.SaveHtml, item.SaveCss, item.Html, item.Css,
                    item.Introduction, item.Description
                })
                .ToListAsync(cancellationToken);
            products.ForEach(item => texts.AddRange(new[] {
                item.SaveHtml, item.SaveCss, item.Html, item.Css,
                item.Introduction, item.Description
            }));

            var advertisements = await db.Advertise.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => new {
                    item.SaveHtml, item.SaveCss, item.Html, item.Css,
                    item.Img, item.Link, item.Describe
                }).ToListAsync(cancellationToken);
            advertisements.ForEach(item => texts.AddRange(new[] {
                item.SaveHtml, item.SaveCss, item.Html, item.Css,
                item.Img, item.Link, item.Describe
            }));

            var htmlContents = await db.Html_Contents.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => new { item.Html, item.Css, item.Img, item.Icon, item.Link })
                .ToListAsync(cancellationToken);
            htmlContents.ForEach(item => texts.AddRange(new[] {
                item.Html, item.Css, item.Img, item.Icon, item.Link
            }));

            var certificates = await db.TechnicalCertificates.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => new {
                    item.SaveHtml, item.SaveCss, item.Html, item.Css,
                    item.Img, item.Description
                }).ToListAsync(cancellationToken);
            certificates.ForEach(item => texts.AddRange(new[] {
                item.SaveHtml, item.SaveCss, item.Html, item.Css,
                item.Img, item.Description
            }));

            var sharedTables = await db.SharedTables.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => new { item.SaveHtml, item.Html }).ToListAsync(cancellationToken);
            sharedTables.ForEach(item => texts.AddRange(new[] { item.SaveHtml, item.Html }));

            texts.AddRange(await (
                from contact in db.Contacts.AsNoTracking()
                join menu in db.WebMenus.AsNoTracking()
                    on contact.FK_WebMenuId equals menu.Id
                where !contact.IsDeleted
                    && !menu.IsDeleted
                    && menu.FK_WebsiteId == websiteId
                select contact.Html
            ).ToListAsync(cancellationToken));

            texts.AddRange(await db.JsonObjects.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => item.Json)
                .ToListAsync(cancellationToken));

            texts.AddRange(await db.StoreSetDetail.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => item.value)
                .ToListAsync(cancellationToken));
            texts.AddRange(await db.Marquees.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => item.link)
                .ToListAsync(cancellationToken));
            texts.AddRange(await db.MarketingCampaigns.AsNoTracking()
                .Where(item => item.FK_WebsiteId == websiteId && !item.IsDeleted)
                .Select(item => item.Description)
                .ToListAsync(cancellationToken));
            texts.AddRange(await (
                from stock in db.Prod_Stocks.AsNoTracking()
                join product in db.Prods.AsNoTracking() on stock.FK_Pid equals product.Id
                where product.FK_WebsiteId == websiteId && !stock.IsDeleted && !product.IsDeleted
                select stock.SpecDescription
            ).ToListAsync(cancellationToken));

            var templates = await db.Templates.AsNoTracking()
                .Where(item => item.FK_WebsiteID == websiteId && !item.IsDeleted)
                .Select(item => new { item.LayoutConfig, item.Css })
                .ToListAsync(cancellationToken);
            templates.ForEach(item => texts.AddRange(new[] { item.LayoutConfig, item.Css }));

            var sections = await (
                from section in db.TemplateSections.AsNoTracking()
                join template in db.Templates.AsNoTracking()
                    on section.FK_TemplateID equals template.Id
                where template.FK_WebsiteID == websiteId
                    && !section.IsDeleted
                    && !template.IsDeleted
                select section.ContentConfig
            ).ToListAsync(cancellationToken);
            texts.AddRange(sections);

            var footers = await (
                from footer in db.FooterTemplates.AsNoTracking()
                join section in db.TemplateSections.AsNoTracking()
                    on footer.FK_TemplateSectionsId equals section.Id
                join template in db.Templates.AsNoTracking()
                    on section.FK_TemplateID equals template.Id
                where template.FK_WebsiteID == websiteId
                    && !footer.IsDeleted
                    && !section.IsDeleted
                    && !template.IsDeleted
                select new { footer.html, footer.css, footer.saveHtml, footer.saveCss }
            ).ToListAsync(cancellationToken);
            footers.ForEach(item => texts.AddRange(new[] {
                item.html, item.css, item.saveHtml, item.saveCss
            }));
        }

        private static void AddFamilyEdge(
            Dictionary<long, HashSet<long>> edges,
            long source,
            long target)
        {
            if (!edges.TryGetValue(source, out var targets))
            {
                targets = new HashSet<long>();
                edges[source] = targets;
            }
            targets.Add(target);
        }

        // JSON 內的斜線與中文可能被跳脫，屬性內的 HTML 可能編碼兩次，都要還原才對得到檔名。
        internal static string DecodeText(string text)
        {
            if (text.Contains("\\u", StringComparison.Ordinal))
                text = Regex.Replace(text, @"\\u([0-9a-fA-F]{4})",
                    match => ((char)Convert.ToInt32(match.Groups[1].Value, 16)).ToString());
            return WebUtility.HtmlDecode(WebUtility.HtmlDecode(text.Replace("\\/", "/"))).Replace('\\', '/');
        }

        private static string NormalizeUploadPath(string value, string orgName)
        {
            var path = Uri.UnescapeDataString(value)
                .Replace('\\', '/')
                .Split('?', '#')[0]
                .TrimEnd('/', ',', ';');
            var uploadIndex = path.IndexOf("/upload/", StringComparison.OrdinalIgnoreCase);
            if (uploadIndex >= 0)
                path = path[uploadIndex..];
            var orgPrefix = $"/upload/{orgName}/";
            if (path.StartsWith(orgPrefix, StringComparison.OrdinalIgnoreCase))
                path = "/upload/" + path[orgPrefix.Length..];
            return path;
        }
    }
}
