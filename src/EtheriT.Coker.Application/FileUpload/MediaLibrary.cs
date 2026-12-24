using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Dto.Files;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application;

// 媒體庫：列出目前網站可重複使用的檔案，並把既有檔案綁定到新的使用處，不複製實體檔案。
public partial class FileUploadAppService
{
    private const int MediaLibraryMaxPageSize = 60;

    private const string UnusedKey = "unused";

    // 使用處分類，依此順序顯示。
    private static readonly (string Key, string Name)[] MediaLibraryUsages =
    [
        ("product", "商品"), ("product-file", "商品檔案"),
        ("article", "文章"), ("article-file", "文章檔案"),
        ("page", "頁面內容"), ("menu", "選單圖片"),
        ("ad", "廣告"), ("certificate", "技術證照"), ("component", "元件"),
        ("site", "網站 Logo、頁首與頁尾"), ("video-cover", "外嵌影片封面"),
        ("other", "其他功能"), (UnusedKey, "尚未使用")
    ];

    // 系統上傳時使用的資料夾；檔案已依使用處分類，不在「其他資料夾」重複列出。
    private static readonly string[] MediaLibrarySystemFolders =
    [
        "Product", "Article", "htmlConten", "Menu", "MenuIcon", "MenuMouseOver", "CustomAd", "EnterAd", "RightSideAd",
        "TechnicalCertificate", "Component", "Website", "Share", "ExternalVideoThumbnail"
    ];

    private sealed record MediaLibraryUsage(long FileId, string Key, string Source, long SourceId);

    public async Task<MediaLibraryPageDto> getMediaLibrary(MediaLibraryQueryDto dto)
    {
        var websiteId = await loginUserData.GetWebsiteId();
        var orgName = await loginUserData.GetWebsiteOrgName();
        var page = Math.Clamp(dto.Page, 1, 100_000);
        var pageSize = Math.Clamp(dto.PageSize, 1, MediaLibraryMaxPageSize);

        var query = ReusableFiles(websiteId);
        query = dto.Kind switch
        {
            "image" => query.Where(file => file.ContentType.StartsWith("image/")),
            "video" => query.Where(file => file.ContentType.StartsWith("video/")),
            "media" => query.Where(file => file.ContentType.StartsWith("image/") || file.ContentType.StartsWith("video/")),
            _ => query.Where(file => !file.ContentType.StartsWith("image/") && !file.ContentType.StartsWith("video/"))
        };

        var formats = (dto.Formats ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (formats.Count > 0) query = query.Where(file => formats.Contains(file.ContentType));

        var folder = (dto.Folder ?? "").Trim().Trim('/');
        var keyword = (dto.Keyword ?? "").Trim().Trim('"');
        var usageKey = (dto.Usage ?? "").Trim();
        var isFolderPath = false;
        List<MediaLibraryUsageDto>? usages = null;
        List<MediaLibraryFolderDto>? folders = null;
        ILookup<long, MediaLibraryUsage>? siteUsages = null;
        if (dto.IncludeFolders || usageKey.Length > 0)
            siteUsages = (await LoadMediaLibraryUsagesAsync(websiteId, orgName, null)).ToLookup(item => item.FileId);
        if (dto.IncludeFolders)
        {
            var all = await query.Select(file => new { file.Id, Path = file.DownloadFileName! }).ToListAsync();
            var counts = all
                .SelectMany(file => siteUsages![file.Id].Select(item => item.Key).DefaultIfEmpty(UnusedKey).Distinct())
                .GroupBy(key => key)
                .ToDictionary(group => group.Key, group => group.Count());
            usages = MediaLibraryUsages.Where(item => counts.ContainsKey(item.Key))
                .Select(item => new MediaLibraryUsageDto { Key = item.Key, Name = item.Name, Count = counts[item.Key] })
                .ToList();
            folders = BuildMediaLibraryFolders(all.Select(file => file.Path), orgName);
        }
        if (TryParseUploadPath(keyword, orgName, out var pathFolder, out var pathFile))
        {
            folder = pathFolder;
            usageKey = "";
            if (pathFile.Length == 0) isFolderPath = true;
            else
            {
                // 前台顯示的可能是壓縮圖，要換回原本那張；檔案可能搬過，所以只比對檔名。
                var parents = await FindParentKeysAsync(websiteId, "/" + pathFile);
                query = query.Where(file => file.DownloadFileName!.EndsWith("/" + pathFile) || parents.Contains(file.GuidKey));
            }
        }
        else if (keyword.Length > 0)
        {
            if (keyword.Contains('.') || Regex.IsMatch(keyword, "^[0-9A-Fa-f-]{6,}$"))
            {
                var parents = await FindParentKeysAsync(websiteId, keyword);
                query = query.Where(file => file.OriginalFileName.Contains(keyword)
                    || file.DownloadFileName!.Contains(keyword) || parents.Contains(file.GuidKey));
            }
            else query = query.Where(file => file.OriginalFileName.Contains(keyword));
        }
        if (folder.Length > 0 && pathFile.Length == 0)
        {
            var prefix = $"/upload/{folder}/";
            var orgFolderPrefix = $"/upload/{orgName}/{folder}/";
            query = query.Where(file => file.DownloadFileName!.StartsWith(prefix)
                || file.DownloadFileName!.StartsWith(orgFolderPrefix));
        }

        // 一個分類可能有上千個檔案，先在記憶體比對，再只查這一頁的資料。
        List<long>? matchedIds = null;
        if (usageKey.Length > 0)
        {
            matchedIds = (await query.OrderByDescending(file => file.Id).Select(file => file.Id).ToListAsync())
                .Where(id => usageKey == UnusedKey ? !siteUsages!.Contains(id) : siteUsages![id].Any(item => item.Key == usageKey))
                .ToList();
        }

        var total = matchedIds?.Count ?? await query.CountAsync();
        var pageCount = Math.Max(1, (total + pageSize - 1) / pageSize);
        page = Math.Min(page, pageCount);
        var pageQuery = query.OrderByDescending(file => file.Id).Skip((page - 1) * pageSize).Take(pageSize);
        if (matchedIds != null)
        {
            var pageIds = matchedIds.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            pageQuery = query.Where(file => pageIds.Contains(file.Id)).OrderByDescending(file => file.Id);
        }
        var files = await pageQuery
            .Select(file => new
            {
                file.Id,
                file.OriginalFileName,
                file.ContentType,
                file.Size,
                file.DownloadFileName,
                file.CreationTime
            })
            .ToListAsync();
        if (pathFile.Length > 0 && files.Count > 0)
            folder = FolderOf(RelativeUploadPath(files[0].DownloadFileName, orgName));

        var pageUsages = siteUsages
            ?? (await LoadMediaLibraryUsagesAsync(websiteId, orgName, files.Select(file => file.Id).ToList())).ToLookup(item => item.FileId);
        return new MediaLibraryPageDto
        {
            Page = page,
            PageCount = pageCount,
            Total = total,
            Folder = folder,
            Usage = usageKey,
            Title = MediaLibraryUsages.FirstOrDefault(item => item.Key == usageKey).Name
                ?? (folder.Length > 0 ? folder : "全部"),
            IsFolderPath = isFolderPath,
            Usages = usages,
            Folders = folders,
            Items = files.Select(file =>
            {
                var relativePath = RelativeUploadPath(file.DownloadFileName, orgName);
                return new MediaLibraryItemDto
                {
                    Id = file.Id,
                    Name = SanitizeUploadedFileName(file.OriginalFileName),
                    StoredName = relativePath[(relativePath.LastIndexOf('/') + 1)..],
                    ContentType = file.ContentType,
                    Size = file.Size,
                    Path = ApplyOrgToUploadPath(file.DownloadFileName, orgName),
                    RelativePath = relativePath,
                    CreationTime = file.CreationTime,
                    UsageCount = pageUsages[file.Id].Count(),
                    UsageNames = MediaLibraryUsages
                        .Where(usage => pageUsages[file.Id].Any(item => item.Key == usage.Key))
                        .Select(usage => usage.Name)
                        .ToList()
                };
            }).ToList()
        };
    }

    public async Task<UploadFileOutputDto> bindMediaLibraryFile(MediaLibraryBindDto dto)
    {
        var response = new UploadFileOutputDto
        {
            Files = new List<FileItemDto>(),
            ErrorFiles = new List<string>()
        };
        try
        {
            var websiteId = await loginUserData.GetWebsiteId();
            var orgName = await loginUserData.GetWebsiteOrgName();
            var userId = await loginUserData.GetUserId();
            if (IsWebsiteOwnedFileType(dto.Type) && dto.Sid != websiteId)
                throw new UnauthorizedAccessException("不可修改其他網站的檔案");

            var file = await ReusableFiles(websiteId).FirstOrDefaultAsync(candidate => candidate.Id == dto.FileUploadId)
                ?? throw new InvalidOperationException("媒體庫找不到這個檔案，可能已被刪除，請重新選擇");
            EnsureMediaLibraryFileFits(dto.Type, file.ContentType);
            if (!System.IO.File.Exists(uploadPathResolver.GetPhysicalPathFromDownloadFileName(
                    orgName, NormalizeStoredUploadPath(file.DownloadFileName))))
                throw new InvalidOperationException("媒體庫檔案的實體檔案已不存在，請重新選擇或上傳新檔案");

            var item = new FileItemDto
            {
                Id = file.Id,
                Name = file.OriginalFileName,
                Path = file.DownloadFileName,
                Guid = file.GuidKey
            };
            // 內容圖片直接以網址引用，沒有對應的資料可綁定。
            if (dto.Type == (int)FileBindTypeEnum.Html)
            {
                item.Path = ApplyOrgToUploadPath(file.DownloadFileName, orgName);
                response.Files.Add(item);
                response.Success = true;
                return response;
            }
            if (dto.Sid <= 0) throw new InvalidOperationException("缺少要使用檔案的資料編號");

            // 加密會另存一份加密檔，媒體庫的原檔保持不變。
            if (dto.IsEncryption && dto.Type == (int)FileBindTypeEnum.文章檔案)
            {
                System.IO.Directory.CreateDirectory(uploadPathResolver.GetDirectoryPath(orgName, "Article/File"));
                var encrypted = await uploadFiles(new List<IFormFile>(), dto.FileName ?? "", dto.AreaKey ?? "",
                    dto.Type, file.Id, dto.Sid, dto.SerNo, "Article/File", dto.IsVisible, true);
                if (!encrypted.Success) encrypted.Error = "檔案加密失敗";
                return encrypted;
            }

            var bound = await db.FileBinds.FirstOrDefaultAsync(bind => !bind.IsDeleted
                && bind.Sid == dto.Sid && bind.type == dto.Type && bind.FK_FileUploadId == file.Id);
            if (bound == null)
            {
                if (dto.Type == (int)FileBindTypeEnum.自訂廣告) await RemoveCustomAdFileAsync(dto.Sid);
                bound = new FileBind
                {
                    Guid = Guid.NewGuid(),
                    Name = string.IsNullOrWhiteSpace(dto.FileName) ? file.OriginalFileName : dto.FileName,
                    type = dto.Type,
                    Sid = dto.Sid,
                    num = 1,
                    SerNo = dto.SerNo,
                    MediaLink = "",
                    FK_FileUploadId = file.Id,
                    IsVisible = dto.IsVisible,
                    AreaKey = dto.AreaKey
                };
                loginUserData.setOptionParameter(bound, userId);
                db.FileBinds.Add(bound);
            }
            else
            {
                bound.SerNo = dto.SerNo;
                bound.LastModifierUserId = userId;
                bound.LastModificationTime = DateTime.Now;
            }
            await ApplyBoundFileSlotAsync(dto.Type, dto.Sid, websiteId, item);
            await db.SaveChangesAsync();

            if (IsMenuFileType(dto.Type))
                await websiteCacheStateAppService.TouchByWebsiteIdAsync(websiteId, WebsiteCacheKeys.Menu);
            if ((FileBindTypeEnum)dto.Type is FileBindTypeEnum.產品 or FileBindTypeEnum.產品規格圖 or FileBindTypeEnum.技術證照)
                await EnsureImageSizesAsync(file.Id, websiteId, orgName);
            response.Files.Add(item);
            response.Success = true;
        }
        catch (Exception ex)
        {
            response.Error = ex.Message;
            response.ErrorFiles.Add(ex.Message);
        }
        return response;
    }

    // 商品與證照上傳時會另存中圖與小圖；從媒體庫選到沒有這兩種尺寸的圖片時補上，已有的沿用。
    // 補圖失敗不影響選用，畫面會先使用原圖。
    private async Task EnsureImageSizesAsync(long fileId, long websiteId, string orgName)
    {
        var gate = AtomicFileLocks.GetOrAdd($"image-sizes:{websiteId}:{fileId}", _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        var createdFiles = new List<string>();
        try
        {
            var source = await db.FileUploads.SingleAsync(item => item.Id == fileId);
            if (source.ContentType is not ("image/png" or "image/jpeg" or "image/webp" or "image/gif" or "image/avif")) return;

            var hasDisplay = false;
            var hasThumbnail = false;
            if (source.GuidKey != Guid.Empty)
            {
                var sizes = await (
                    from more in db.FileBindMores
                    join child in db.FileUploads on more.FK_FileUploadId equals (long?)child.Id
                    where !more.IsDeleted && more.type == (int)FileBindMoreEnum.壓縮圖片 && more.FK_FileBindGuid == source.GuidKey
                    select new { Relation = more, Child = child }
                ).ToListAsync();
                var widths = new List<uint>();
                foreach (var size in sizes)
                {
                    var sizePath = uploadPathResolver.GetPhysicalPathFromDownloadFileName(
                        orgName, NormalizeStoredUploadPath(size.Child.DownloadFileName));
                    if (size.Child.IsDeleted || !System.IO.File.Exists(sizePath))
                    {
                        // 尺寸檔已不存在：解除關聯，否則讀圖時仍會選到它。
                        size.Relation.IsDeleted = true;
                        size.Relation.DeletionTime = DateTime.Now;
                        continue;
                    }
                    using var info = new ImageMagick.MagickImage();
                    info.Ping(sizePath);
                    widths.Add(info.Width);
                }
                // 讀圖時以剛好兩張判斷中圖與小圖，舊流程的兩張可能一樣寬，已有兩張就不再補。
                hasDisplay = widths.Count >= 2 || widths.Any(width => width > 300);
                hasThumbnail = widths.Count >= 2 || widths.Any(width => width <= 300);
            }
            if (!hasDisplay || !hasThumbnail)
            {
                if (source.GuidKey == Guid.Empty) source.GuidKey = Guid.NewGuid();
                var directory = FolderOf(RelativeUploadPath(source.DownloadFileName, orgName));
                var directoryPath = uploadPathResolver.GetDirectoryPath(orgName, directory);
                var sourcePath = uploadPathResolver.GetPhysicalPathFromDownloadFileName(
                    orgName, NormalizeStoredUploadPath(source.DownloadFileName));
                await using var stream = System.IO.File.OpenRead(sourcePath);
                using var variants = await ProductImageVariants.CreateAsync(
                    new FormFile(stream, 0, stream.Length, "files", source.OriginalFileName)
                    {
                        Headers = new HeaderDictionary(),
                        ContentType = source.ContentType
                    });
                var userId = await loginUserData.GetUserId();
                // Files 依序是原圖、中圖、小圖。
                foreach (var variant in new[] { hasDisplay ? null : variants.Files[1], hasThumbnail ? null : variants.Files[2] })
                {
                    if (variant == null) continue;
                    var key = Guid.NewGuid();
                    await using var variantStream = variant.OpenReadStream();
                    var saved = await ConvertImageAsync(variantStream, directoryPath, directory, key.ToString());
                    createdFiles.Add(Path.Combine(directoryPath, Path.GetFileName(saved.Path)));
                    var child = new FileUpload
                    {
                        FK_WebsiteId = websiteId,
                        FileGuid = key,
                        GuidKey = Guid.NewGuid(),
                        DownloadFileName = "/upload/" + saved.Path.TrimStart('/'),
                        OriginalFileName = SanitizeUploadedFileName(variant.FileName),
                        ContentType = saved.ContentType,
                        Size = saved.FileLength
                    };
                    loginUserData.setOptionParameter(child, userId);
                    db.FileUploads.Add(child);
                    await db.SaveChangesAsync();
                    var relation = new FileBindMore
                    {
                        type = (int)FileBindMoreEnum.壓縮圖片,
                        FK_FileBindGuid = source.GuidKey,
                        FK_FileUploadId = child.Id
                    };
                    loginUserData.setOptionParameter(relation, userId);
                    db.FileBindMores.Add(relation);
                    await db.SaveChangesAsync();
                    createdFiles.Clear();
                }
            }
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            foreach (var path in createdFiles)
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            await loginUserData.SetLogs("媒體庫補圖片尺寸失敗", $"FileUpload {fileId}: {ex.Message}");
        }
        finally
        {
            gate.Release();
        }
    }

    private static string RelativeUploadPath(string? storedPath, string orgName)
    {
        var path = ApplyOrgToUploadPath(storedPath, orgName);
        var orgPrefix = $"/upload/{orgName}/";
        return path.StartsWith(orgPrefix, StringComparison.OrdinalIgnoreCase)
            ? path[orgPrefix.Length..]
            : path["/upload/".Length..];
    }

    private static string FolderOf(string relativePath)
    {
        var slash = relativePath.LastIndexOf('/');
        return slash < 0 ? "" : relativePath[..slash];
    }

    // 接受網址、/upload/ 路徑、Windows 路徑或「資料夾/檔名」；不含斜線就是一般關鍵字。
    internal static bool TryParseUploadPath(string value, string orgName, out string folder, out string fileName)
    {
        folder = "";
        fileName = "";
        if (!value.Contains('/') && !value.Contains('\\')) return false;

        var path = value.Replace('\\', '/');
        var end = path.IndexOfAny(['?', '#']);
        if (end >= 0) path = path[..end];
        try { path = Uri.UnescapeDataString(path); }
        catch (UriFormatException) { }

        var isUrl = path.Contains("://") || path.StartsWith("//");
        path = "/" + path.TrimStart('/');
        var upload = path.IndexOf("/upload/", StringComparison.OrdinalIgnoreCase);
        if (upload >= 0) path = path[(upload + "/upload/".Length)..];
        else if (isUrl) return false;
        path = path.Trim('/');
        if (path.Equals(orgName, StringComparison.OrdinalIgnoreCase)) path = "";
        else if (path.StartsWith(orgName + "/", StringComparison.OrdinalIgnoreCase)) path = path[(orgName.Length + 1)..];

        var last = path[(path.LastIndexOf('/') + 1)..];
        if (Regex.IsMatch(last, @"\.[A-Za-z0-9]{1,10}$"))
        {
            fileName = last;
            folder = FolderOf(path);
        }
        else folder = path;
        return true;
    }

    // 以縮圖或壓縮圖的檔名找出原本那張圖的 GuidKey。
    private async Task<List<Guid>> FindParentKeysAsync(long websiteId, string storedName)
    {
        return await (
            from child in db.FileUploads.AsNoTracking()
            join more in db.FileBindMores.AsNoTracking() on child.Id equals more.FK_FileUploadId
            where child.FK_WebsiteId == websiteId && !child.IsDeleted && !more.IsDeleted
                && child.DownloadFileName != null && child.DownloadFileName.Contains(storedName)
            select more.FK_FileBindGuid
        ).Distinct().Take(200).ToListAsync();
    }

    private static List<MediaLibraryFolderDto> BuildMediaLibraryFolders(IEnumerable<string> storedPaths, string orgName)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var storedPath in storedPaths)
        {
            var folder = FolderOf(RelativeUploadPath(storedPath, orgName));
            if (MediaLibrarySystemFolders.Contains(folder.Split('/')[0], StringComparer.OrdinalIgnoreCase)) continue;
            for (; folder.Length > 0; folder = FolderOf(folder))
                counts[folder] = counts.GetValueOrDefault(folder) + 1;
        }
        return counts
            // 斜線排在其他字元前面，子資料夾才會緊接在上層後面。
            .OrderBy(item => item.Key.Replace('/', '\u0001'), StringComparer.OrdinalIgnoreCase)
            .Select(item => new MediaLibraryFolderDto
            {
                Path = item.Key,
                Name = item.Key[(item.Key.LastIndexOf('/') + 1)..],
                Count = item.Value
            })
            .ToList();
    }

    // 可重複使用的檔案：排除加密檔、大頭貼、網站圖示、外部連結、縮圖等衍生檔，以及 360 圖片的影格。
    private IQueryable<FileUpload> ReusableFiles(long websiteId)
    {
        return db.FileUploads.AsNoTracking().Where(file => file.FK_WebsiteId == websiteId
            && !file.IsDeleted
            && !file.IsEncryption
            && file.DownloadFileName != null
            && file.DownloadFileName.StartsWith("/upload/")
            && !file.DownloadFileName.EndsWith("/favicon.ico")
            && !file.DownloadFileName.Contains("/SelfData/")
            && !db.FileBindMores.Any(more => !more.IsDeleted && more.FK_FileUploadId == file.Id)
            && !db.FileBindMores.Any(more => !more.IsDeleted
                && more.type == (int)FileBindMoreEnum.立體圖片 && more.FK_FileBindGuid == file.GuidKey)
            && !db.FileBinds.Any(bind => !bind.IsDeleted
                && bind.type == (int)FileBindTypeEnum.大頭貼 && bind.FK_FileUploadId == file.Id));
    }

    private static void EnsureMediaLibraryFileFits(int type, string? contentType)
    {
        var isImage = contentType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true;
        var isVideo = contentType?.StartsWith("video/", StringComparison.OrdinalIgnoreCase) == true;
        switch ((FileBindTypeEnum)type)
        {
            case FileBindTypeEnum.Html:
            case FileBindTypeEnum.產品檔案:
            case FileBindTypeEnum.文章檔案:
                return;
            case FileBindTypeEnum.產品:
            case FileBindTypeEnum.產品規格圖:
            case FileBindTypeEnum.自訂廣告:
                if (!isImage && !isVideo) throw new InvalidOperationException("這個欄位只能使用圖片或影片");
                return;
            case FileBindTypeEnum.分享圖示:
                // 社群平台讀不到 AVIF，上傳時也不轉檔。
                if (!isImage || string.Equals(contentType, "image/avif", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("分享圖只能使用 JPG、PNG 等一般圖片，不能使用 AVIF");
                return;
            case FileBindTypeEnum.選單圖:
            case FileBindTypeEnum.選單覆蓋:
            case FileBindTypeEnum.選單Icon:
            case FileBindTypeEnum.技術證照:
            case FileBindTypeEnum.右側浮動廣告:
            case FileBindTypeEnum.文章管理:
            case FileBindTypeEnum.進入廣告:
            case FileBindTypeEnum.網站Logo:
            case FileBindTypeEnum.元件圖片:
                if (!isImage) throw new InvalidOperationException("這個欄位只能使用圖片");
                return;
            default:
                throw new InvalidOperationException("這個欄位只能上傳新檔案，不能從媒體庫選擇");
        }
    }

    // 檔案用在哪些資料；fileIds 為 null 時讀取整個網站。內容引用縮圖或壓縮圖時，算在原本那張圖上。
    private async Task<List<MediaLibraryUsage>> LoadMediaLibraryUsagesAsync(long websiteId, string orgName, List<long>? fileIds)
    {
        var files = db.FileUploads.AsNoTracking().Where(file => file.FK_WebsiteId == websiteId && !file.IsDeleted);
        var scope = fileIds == null ? files : files.Where(file => fileIds.Contains(file.Id));

        var bindings = await (
            from bind in db.FileBinds.AsNoTracking()
            join file in scope on bind.FK_FileUploadId equals (long?)file.Id
            where !bind.IsDeleted
            select new { file.Id, bind.type, bind.Sid }
        ).Distinct().ToListAsync();
        var result = bindings
            .Select(item => new MediaLibraryUsage(item.Id, UsageKeyOfBinding(item.type), "FileBind:" + item.type, item.Sid))
            .ToList();

        var parentOf = (await (
            from more in db.FileBindMores.AsNoTracking()
            join file in scope on more.FK_FileBindGuid equals file.GuidKey
            where !more.IsDeleted && more.FK_FileUploadId.HasValue
            select new { ParentId = file.Id, ChildId = more.FK_FileUploadId!.Value }
        ).ToListAsync()).ToLookup(item => item.ChildId, item => item.ParentId);

        var referenceQuery = db.FileReferences.AsNoTracking()
            .Where(reference => !reference.IsDeleted && reference.FK_WebsiteId == websiteId && reference.FK_FileUploadId.HasValue);
        if (fileIds != null)
        {
            var familyIds = fileIds.Concat(parentOf.Select(group => group.Key)).Distinct().ToList();
            referenceQuery = referenceQuery.Where(reference => familyIds.Contains(reference.FK_FileUploadId!.Value));
        }
        var references = await referenceQuery
            .Select(reference => new { Id = reference.FK_FileUploadId!.Value, reference.SourceType, reference.SourceId })
            .Distinct()
            .ToListAsync();
        foreach (var reference in references)
        {
            foreach (var fileId in parentOf[reference.Id].Append(reference.Id))
                result.Add(new MediaLibraryUsage(fileId, UsageKeyOfReference(reference.SourceType), reference.SourceType, reference.SourceId));
        }

        // 外嵌影片的自訂封面沒有檔案關聯，路徑記在影片那筆資料的 AreaKey。
        var covers = await scope.Where(file => file.DownloadFileName != null && file.DownloadFileName.Contains("/ExternalVideoThumbnail/"))
            .Select(file => new { file.Id, Path = file.DownloadFileName! })
            .ToListAsync();
        if (covers.Count > 0)
        {
            var videos = await (
                from bind in db.FileBinds.AsNoTracking()
                join file in files on bind.FK_FileUploadId equals (long?)file.Id
                where !bind.IsDeleted && bind.AreaKey != null && bind.AreaKey.Contains("/ExternalVideoThumbnail/")
                select new { bind.type, bind.Sid, bind.AreaKey }
            ).ToListAsync();
            var coverIds = covers.ToLookup(item => RelativeUploadPath(item.Path, orgName), item => item.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var video in videos)
            {
                ParseExternalVideoMetadata(video.AreaKey, out var thumbnail, out _);
                if (!thumbnail.StartsWith("/upload/", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var fileId in coverIds[RelativeUploadPath(thumbnail, orgName)])
                    result.Add(new MediaLibraryUsage(fileId, "video-cover", "VideoCover:" + video.type, video.Sid));
            }
        }
        return result.Distinct().ToList();
    }

    private static string UsageKeyOfBinding(int type) => (FileBindTypeEnum)type switch
    {
        FileBindTypeEnum.產品 or FileBindTypeEnum.產品規格圖 => "product",
        FileBindTypeEnum.產品檔案 => "product-file",
        FileBindTypeEnum.文章管理 => "article",
        FileBindTypeEnum.文章檔案 => "article-file",
        FileBindTypeEnum.選單圖 or FileBindTypeEnum.選單覆蓋 or FileBindTypeEnum.選單Icon => "menu",
        FileBindTypeEnum.右側浮動廣告 or FileBindTypeEnum.進入廣告 or FileBindTypeEnum.自訂廣告 => "ad",
        FileBindTypeEnum.技術證照 => "certificate",
        FileBindTypeEnum.元件圖片 => "component",
        FileBindTypeEnum.網站圖示 or FileBindTypeEnum.網站Logo or FileBindTypeEnum.分享圖示 => "site",
        _ => "other"
    };

    private static string UsageKeyOfReference(string sourceType) => sourceType switch
    {
        "Product" => "product",
        "Article" => "article",
        "WebMenu" => "page",
        "Advertise" => "ad",
        "TechnicalCertificate" => "certificate",
        "HtmlContent" => "component",
        "Website" or "Header" or "Footer" or "Template" or "TemplateSection" => "site",
        _ => "other"
    };
}
