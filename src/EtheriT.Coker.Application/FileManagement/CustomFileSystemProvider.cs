using DevExtreme.AspNet.Mvc.FileManagement;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory;

namespace EtheriT.Coker.Application.FileManagement
{
    public class CustomFileSystemProvider : PhysicalFileSystemProvider
    {
        private readonly CokerDbContext _dbContext;
        private readonly long _userId;
        private readonly string _orgName;
        private readonly string _downloadFilePath;
        private readonly IConfiguration _configuration;
        private Microsoft.AspNetCore.Http.HttpRequest? _httpRequest;
        private readonly IFileReferenceScanner? _fileReferenceScanner;
        private readonly IUploadPathResolver _uploadPathResolver;

        private readonly int _maxFileSizeMB = 0;

        public CustomFileSystemProvider(string rootDirectoryPath,
                                        CokerDbContext dbContext,
                                        string orgName,
                                        long userId,
                                        IConfiguration configuration,
                                        HttpRequest httpRequest,
                                        IFileReferenceScanner fileReferenceScanner,
                                        IUploadPathResolver uploadPathResolver)
            : base(rootDirectoryPath)
        {
            _dbContext = dbContext;
            _userId = userId;
            _orgName = orgName;
            // _downloadFilePath 不要包含 orgName，需求確認於2025/5/26 by Charles LINE
            _downloadFilePath = $"/upload";
            _configuration = configuration;
            _httpRequest = httpRequest;
            _fileReferenceScanner = fileReferenceScanner;
            _uploadPathResolver = uploadPathResolver;

            // 讀取最大檔案大小的設定，預設為 0，表示不限制
            int.TryParse(_configuration.GetValue<string>("VirtualDirectory:FileAllow:MaxSize"), out _maxFileSizeMB);
        }

        public CustomFileSystemProvider(Action<FileSystemInfo, FileSystemItem> prepareFileSystemItemCallback,
                                        string rootDirectoryPath,
                                        CokerDbContext dbContext,
                                        string orgName,
                                        long userId,
                                        IConfiguration configuration,
                                        HttpRequest httpRequest,
                                        IFileReferenceScanner fileReferenceScanner,
                                        IUploadPathResolver uploadPathResolver)
            : base(rootDirectoryPath, prepareFileSystemItemCallback)
        {
            _dbContext = dbContext;
            _userId = userId;
            _orgName = orgName;
            // _downloadFilePath 不要包含 orgName，需求確認於2025/5/26 by Charles LINE
            _downloadFilePath = $"/upload";
            _configuration = configuration;
            _httpRequest = httpRequest;
            _fileReferenceScanner = fileReferenceScanner;
            _uploadPathResolver = uploadPathResolver;
        }

        /// <summary>
        /// 覆寫取得檔案系統項目的方法，將資料庫中的檔案資訊加入到檔案系統項目中。
        /// </summary>
        /// <param name="options"></param>
        /// <returns></returns>
        public override IEnumerable<FileSystemItem> GetItems(FileSystemLoadItemOptions options)
        {
            var currentDirectory = options.Directory?.Path ?? string.Empty;
            if (HasReservedPathSegment(currentDirectory))
                return Array.Empty<FileSystemItem>();

            var items = base.GetItems(options)
                .Where(item => !item.IsDirectory || !item.Name.StartsWith("_", StringComparison.Ordinal))
                .ToList();

            // 從 FileSystemConfiguration.Request 中取得搜尋值
            string searchValue = GetSearchValue();

            var fileItems = items.Where(item => !item.IsDirectory).ToList();
            var fileGuids = fileItems
                .Select(item => Guid.TryParse(Path.GetFileNameWithoutExtension(item.Name), out var guid)
                    ? (Guid?)guid
                    : null)
                .Where(guid => guid.HasValue)
                .Select(guid => guid!.Value)
                .Distinct()
                .ToList();
            var expectedDownloadPaths = fileItems
                .Where(item => !Guid.TryParse(Path.GetFileNameWithoutExtension(item.Name), out _))
                .Select(item => Path.Combine(currentDirectory, item.Name).Replace("\\", "/").TrimStart('/'))
                .SelectMany(path => new[]
                {
                    $"/upload/{path}",
                    $"/upload/{_orgName}/{path}",
                    $"\\upload\\{path.Replace('/', '\\')}",
                    $"\\upload\\{_orgName}\\{path.Replace('/', '\\')}"
                })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var websiteId = GetWebsiteId();
            var dbFileUploads = new List<FileUpload>();
            if (fileItems.Count > 0 && websiteId > 0)
            {
                // SQL Server 單次查詢參數有上限，目錄檔案很多時分批查詢。
                foreach (var guidBatch in fileGuids.Chunk(500))
                {
                    dbFileUploads.AddRange(_dbContext.FileUploads
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .Where(f => f.FK_WebsiteId == websiteId)
                        .Where(f => f.FileGuid.HasValue && guidBatch.Contains(f.FileGuid.Value))
                        .ToList());
                }

                foreach (var pathBatch in expectedDownloadPaths.Chunk(500))
                {
                    dbFileUploads.AddRange(_dbContext.FileUploads
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .Where(f => f.FK_WebsiteId == websiteId)
                        .Where(f => f.DownloadFileName != null && pathBatch.Contains(f.DownloadFileName))
                        .ToList());
                }

                dbFileUploads = dbFileUploads
                    .GroupBy(file => file.Id)
                    .Select(group => group.First())
                    .ToList();
            }
            var uploadsByGuid = dbFileUploads
                .Where(file => file.FileGuid.HasValue)
                .GroupBy(file => file.FileGuid!.Value)
                .ToDictionary(group => group.Key, group => group.First());
            var uploadsByPath = dbFileUploads
                .Where(file => !string.IsNullOrWhiteSpace(file.DownloadFileName))
                .GroupBy(file => NormalizeDownloadPath(file.DownloadFileName!))
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var uploadIds = dbFileUploads.Select(file => file.Id).Distinct().ToArray();
            var referenceCounts = uploadIds.Length == 0
                ? new Dictionary<long, int>()
                : _dbContext.FileReferences.AsNoTracking()
                    .Where(reference => reference.FK_FileUploadId.HasValue
                        && uploadIds.Contains(reference.FK_FileUploadId.Value)
                        && !reference.IsDeleted)
                    .GroupBy(reference => reference.FK_FileUploadId!.Value)
                    .ToDictionary(group => group.Key, group => group.Sum(reference => reference.OccurrenceCount));
            if (uploadIds.Length > 0)
            {
                var bindingCounts = _dbContext.FileBinds.AsNoTracking()
                    .Where(binding => binding.FK_FileUploadId.HasValue
                        && uploadIds.Contains(binding.FK_FileUploadId.Value)
                        && !binding.IsDeleted)
                    .GroupBy(binding => binding.FK_FileUploadId!.Value)
                    .ToDictionary(group => group.Key, group => group.Count());
                var moreBindingCounts = (
                    from more in _dbContext.FileBindMores.AsNoTracking()
                    join binding in _dbContext.FileBinds.AsNoTracking()
                        on more.FK_FileBindGuid equals binding.Guid
                    where more.FK_FileUploadId.HasValue
                        && uploadIds.Contains(more.FK_FileUploadId.Value)
                        && !more.IsDeleted
                        && !binding.IsDeleted
                    group more by more.FK_FileUploadId!.Value into grouped
                    select new { FileUploadId = grouped.Key, Count = grouped.Count() }
                ).ToDictionary(item => item.FileUploadId, item => item.Count);
                foreach (var count in bindingCounts.Concat(moreBindingCounts))
                    referenceCounts[count.Key] = referenceCounts.GetValueOrDefault(count.Key) + count.Value;

                // 相簿中圖與縮圖是由大圖衍生，FileBindMore.FK_FileBindGuid
                // 指向的是大圖 FileUpload.GuidKey，而不是 FileBind.Guid。
                // 若大圖已被引用，衍生圖應顯示相同的有效引用次數。
                var uploadIdByGuid = dbFileUploads
                    .GroupBy(file => file.GuidKey)
                    .ToDictionary(group => group.Key, group => group.First().Id);
                var familyRelations = _dbContext.FileBindMores.AsNoTracking()
                    .Where(relation => relation.FK_FileUploadId.HasValue
                        && uploadIds.Contains(relation.FK_FileUploadId.Value)
                        && !relation.IsDeleted)
                    .Select(relation => new
                    {
                        relation.FK_FileBindGuid,
                        ChildFileUploadId = relation.FK_FileUploadId!.Value
                    })
                    .ToList();
                var changed = true;
                while (changed)
                {
                    changed = false;
                    foreach (var relation in familyRelations)
                    {
                        if (!uploadIdByGuid.TryGetValue(relation.FK_FileBindGuid, out var parentId))
                            continue;
                        var parentCount = referenceCounts.GetValueOrDefault(parentId);
                        if (parentCount <= referenceCounts.GetValueOrDefault(relation.ChildFileUploadId))
                            continue;
                        referenceCounts[relation.ChildFileUploadId] = parentCount;
                        changed = true;
                    }
                }
            }

            foreach (var item in items.ToList())
            {
                if (!item.IsDirectory)
                {
                    // 構建完整的相對路徑來進行精確匹配
                    string itemPath = Path.Combine(currentDirectory, item.Name).Replace("\\", "/");

                    FileUpload? matchingFileUpload = null;
                    if (Guid.TryParse(Path.GetFileNameWithoutExtension(item.Name), out var fileGuid))
                        uploadsByGuid.TryGetValue(fileGuid, out matchingFileUpload);

                    if (matchingFileUpload == null)
                    {
                        uploadsByPath.TryGetValue(
                            NormalizeDownloadPath($"/upload/{itemPath}"),
                            out matchingFileUpload);
                        if (matchingFileUpload == null)
                        {
                            uploadsByPath.TryGetValue(
                                NormalizeDownloadPath($"/upload/{_orgName}/{itemPath}"),
                                out matchingFileUpload);
                        }
                    }
                    if (matchingFileUpload != null)
                    {
                        if (matchingFileUpload.IsDeleted)
                        {
                            items.Remove(item);
                            continue;
                        }
                        item.CustomFields[nameof(matchingFileUpload.OriginalFileName)] = matchingFileUpload.OriginalFileName;
                        item.CustomFields[nameof(matchingFileUpload.DownloadFileName)] = matchingFileUpload.DownloadFileName;
                        item.CustomFields["FileUploadId"] = matchingFileUpload.Id;
                        item.CustomFields["ReferenceCount"] = referenceCounts.GetValueOrDefault(matchingFileUpload.Id);
                    }
                }
            }

            // 如果有搜尋值，則過濾檔案
            if (!string.IsNullOrEmpty(searchValue))
            {
                items = FilterItemsBySearchValue(items, searchValue).ToList();
            }

            return items;
        }

        private static string NormalizeDownloadPath(string path)
            => path.Replace('\\', '/').Trim().TrimEnd('/');

        private static bool HasReservedPathSegment(string path)
            => path.Replace('\\', '/')
                .Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Any(segment => segment.StartsWith("_", StringComparison.Ordinal));

        /// <summary>
        /// 覆寫刪除檔案的方法：檔案搬入 _Remove 隔離區，資料庫標記為已刪除並加入資源回收桶。
        /// </summary>
        /// <param name="options"></param>
        public override void DeleteItem(FileSystemDeleteItemOptions options)
        {
            //刪除的時候直接針對 FileUploads 做刪除即可
            //update FileUploads set IsDeleted = 1, DeletionTime = GETDATE(), DeleterUserId =? where GuidKey =?
            //需求確認於2025/5/16 by Charles LINE

            string path = options.Item.Path;
            string fullPath = Path.Combine(RootDirectoryPath, PreparePath(path));

            // 檢查是否為資料夾，如果是資料夾且包含檔案則不允許刪除
            if (options.Item.IsDirectory)
            {
                if (System.IO.Directory.Exists(fullPath))
                {
                    var directoryFiles = System.IO.Directory.GetFiles(
                        fullPath,
                        "*",
                        SearchOption.AllDirectories);
                    if (directoryFiles.Length > 0)
                    {
                        throw new FileSystemException(FileSystemErrorCode.NoAccess, "不允許刪除，因為該資料夾內還有檔案");
                    }
                }
                base.DeleteItem(options);
                return;
            }

            var websiteId = GetWebsiteId();
            string fileName = Path.GetFileNameWithoutExtension(path);
            Guid.TryParse(fileName, out var fileGuid);
            var normalizedPath = NormalizeDownloadPath($"/upload/{path}");
            var normalizedOrgPath = NormalizeDownloadPath($"/upload/{_orgName}/{path}");
            var fileUpload = _dbContext.FileUploads
                .FirstOrDefault(file => file.FK_WebsiteId == websiteId
                    && ((fileGuid != Guid.Empty && file.FileGuid == fileGuid)
                        || file.DownloadFileName == normalizedPath
                        || file.DownloadFileName == normalizedOrgPath));
            if (fileUpload == null)
            {
                throw new FileSystemException(
                    FileSystemErrorCode.NoAccess,
                    "找不到檔案資料庫紀錄，無法安全移至資源回收桶");
            }

            var relations = _dbContext.FileBindMores
                .Where(item => !item.IsDeleted && item.FK_FileUploadId.HasValue)
                .Select(item => new { item.FK_FileBindGuid, FileId = item.FK_FileUploadId!.Value })
                .ToList();
            var parentGuids = relations
                .Where(item => item.FileId == fileUpload.Id)
                .Select(item => item.FK_FileBindGuid)
                .Append(fileUpload.GuidKey)
                .Distinct()
                .ToList();
            var familyIds = relations
                .Where(item => parentGuids.Contains(item.FK_FileBindGuid))
                .Select(item => item.FileId)
                .Append(fileUpload.Id)
                .ToHashSet();
            var parentIds = _dbContext.FileUploads
                .Where(item => item.FK_WebsiteId == websiteId
                    && parentGuids.Contains(item.GuidKey))
                .Select(item => item.Id)
                .ToList();
            familyIds.UnionWith(parentIds);

            var referencedIds = _fileReferenceScanner?
                .GetReferencedFileIdsAsync(websiteId)
                .GetAwaiter()
                .GetResult() ?? new HashSet<long>();
            if (familyIds.Any(referencedIds.Contains))
            {
                throw new FileSystemException(
                    FileSystemErrorCode.NoAccess,
                    "此檔案或其圖片組仍被系統使用中，無法移至資源回收桶");
            }

            var now = DateTime.Now;
            var files = _dbContext.FileUploads
                .Where(item => familyIds.Contains(item.Id))
                .ToList();
            var movedFiles = FileRecycleStorage.MoveToRecycleBin(
                _uploadPathResolver,
                _orgName,
                files);
            foreach (var file in files)
            {
                file.IsDeleted = true;
                file.DeletionTime = now;
                file.DeleterUserId = _userId;
            }
            var recycleEntries = _dbContext.FileRecycleBinItems.IgnoreQueryFilters()
                .Where(item => item.FK_WebsiteId == websiteId
                    && familyIds.Contains(item.FK_FileUploadId))
                .ToList();
            foreach (var file in files)
            {
                var entry = recycleEntries.FirstOrDefault(item => item.FK_FileUploadId == file.Id);
                if (entry == null)
                {
                    _dbContext.FileRecycleBinItems.Add(new FileRecycleBinItem
                    {
                        FK_WebsiteId = websiteId,
                        FK_FileUploadId = file.Id,
                        RecycledTime = now,
                        OriginalPath = file.DownloadFileName ?? string.Empty,
                        Reason = "由檔案管理移入",
                        CreatorUserId = _userId
                    });
                }
                else
                {
                    entry.IsDeleted = false;
                    entry.DeletionTime = null;
                    entry.DeleterUserId = null;
                    entry.RecycledTime = now;
                    entry.OriginalPath = file.DownloadFileName ?? entry.OriginalPath;
                    entry.Reason = "由檔案管理移入";
                    entry.LastModificationTime = now;
                    entry.LastModifierUserId = _userId;
                }
            }
            var candidates = _dbContext.FileCleanupCandidates
                .Where(item => familyIds.Contains(item.FK_FileUploadId))
                .ToList();
            foreach (var candidate in candidates)
            {
                candidate.IsDeleted = true;
                candidate.DeletionTime = now;
                candidate.DeleterUserId = _userId;
            }
            try
            {
                _dbContext.SaveChanges();
            }
            catch
            {
                FileRecycleStorage.RestoreMovedFiles(movedFiles);
                throw;
            }
        }

        /// <summary>
        /// 覆寫移動檔案的方法，將檔案從來源目錄移動到目標目錄，並更新資料庫中的 FileUpload 記錄。
        /// </summary>
        /// <param name="options"></param>
        public override void MoveItem(FileSystemMoveItemOptions options)
        {
            var source = FilePathChange.Normalize(options.Item.Path);
            var destination = FilePathChange.Normalize(options.DestinationDirectory.Path ?? string.Empty);
            var name = Path.GetFileName(source);
            ChangePath(source, destination.Length == 0 ? name : $"{destination}/{name}", () => base.MoveItem(options));
        }

        /// <summary>
        /// 完成的路徑變更，供呼叫端更新快取與操作紀錄。
        /// </summary>
        public (string OldPath, string NewPath, int UpdatedCount)? PathChange { get; private set; }

        /// <summary>
        /// 搬移或改名，並把檔案紀錄與站內使用中的路徑一起換成新位置。路徑都相對於上傳根目錄。
        /// </summary>
        private void ChangePath(string source, string target, Action change)
        {
            var fullSource = Path.Combine(RootDirectoryPath, PreparePath(source));
            var fullTarget = Path.Combine(RootDirectoryPath, PreparePath(target));
            var isDirectory = System.IO.Directory.Exists(fullSource);
            // 檔名可以用底線開頭，只有底線開頭的資料夾保留給系統。
            if (new[] { source, target }.Any(path => HasReservedPathSegment(isDirectory ? path : Path.GetDirectoryName(path) ?? string.Empty)))
                throw new FileSystemException(FileSystemErrorCode.NoAccess, "名稱以底線開頭的是系統資料夾，不能搬移或改名。");
            if (isDirectory && (target + "/").StartsWith(source + "/", StringComparison.OrdinalIgnoreCase))
                throw new FileSystemException(FileSystemErrorCode.NoAccess, "不能把資料夾搬移到自己裡面。");
            if (File.Exists(fullTarget) || System.IO.Directory.Exists(fullTarget))
                throw new FileSystemException(FileSystemErrorCode.FileExists, $"「{Path.GetFileName(target)}」已存在");

            var websiteId = GetWebsiteId();
            if (websiteId <= 0)
                throw new FileSystemException(FileSystemErrorCode.Unspecified, "找不到網站資料，檔案沒有變更。");

            void Undo()
            {
                if (isDirectory)
                    System.IO.Directory.Move(fullTarget, fullSource);
                else
                    File.Move(fullTarget, fullSource);
            }

            try
            {
                var updated = new FilePathChange(_dbContext, websiteId, _orgName, new[] { new FilePathRule(source, target, isDirectory) })
                    .ApplyAsync(_userId, change, Undo).GetAwaiter().GetResult();
                PathChange = (source, target, updated);
            }
            catch (FileSystemException)
            {
                throw;
            }
            catch (InvalidOperationException ex)
            {
                throw new FileSystemException(FileSystemErrorCode.Unspecified, ex.Message);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error changing file path: {ex}");
                throw new FileSystemException(FileSystemErrorCode.Unspecified, "變更沒有完成，請重新整理確認後再試。");
            }
        }

        /// <summary>
        /// 覆寫上傳檔案的方法，將檔案上傳到指定的目錄並在資料庫中建立 FileUpload 記錄。
        /// 如果上傳的檔名已存在會蓋掉舊檔，並更新資料庫欄位。
        /// </summary>
        /// <param name="options"></param>
        public override void UploadFile(FileSystemUploadFileOptions options)
        {
            if (_maxFileSizeMB > 0 &&
                options.TempFile.Length > _maxFileSizeMB * 1024 * 1024)
            {
                throw new FileSystemException(FileSystemErrorCode.MaxFileSizeExceeded, $"檔案過大，不可超過{_maxFileSizeMB}MB");
            }

            try
            {
                // 獲取目標路徑和檔案名稱
                string targetDirectory = PreparePath(options.DestinationDirectory.Path);
                string targetFileName = Path.GetFileName(options.FileName);
                string targetFilePath = Path.Combine(RootDirectoryPath, targetDirectory, targetFileName);
                string relativePath = Path.Combine(targetDirectory, targetFileName).Replace("\\", "/");
                string downloadFilePath = Path.Combine(_downloadFilePath, relativePath).Replace("\\", "/");



                // 生成新的檔案 GUID
                Guid fileGuid = Guid.NewGuid();
                string extension = Path.GetExtension(targetFileName);
                string newFileName = fileGuid.ToString() + extension;
                string newFilePath = Path.Combine(RootDirectoryPath, targetDirectory, newFileName);

                if (File.Exists(targetFilePath))
                {
                    // 檔案已存在的情況，進行更新
                    // 1. 備份原始檔案
                    string backupFilePath = targetFilePath + ".bak";
                    if (File.Exists(backupFilePath))
                    {
                        File.Delete(backupFilePath);
                    }
                    File.Move(targetFilePath, backupFilePath);

                    try
                    {
                        // 2. 上傳新檔案
                        base.UploadFile(options);

                        // 3. 檢查是否存在相同下載路徑的檔案記錄
                        var existingFileUpload = _dbContext.FileUploads
                            .FirstOrDefault(f => f.DownloadFileName == downloadFilePath && !f.IsDeleted);
                        if (existingFileUpload != null)
                        {
                            // 4. 更新資料庫記錄
                            existingFileUpload.Size = new FileInfo(targetFilePath).Length;
                            existingFileUpload.LastModificationTime = DateTime.Now;
                            existingFileUpload.LastModifierUserId = _userId;
                        }

                        // 5. 刪除備份檔案
                        if (File.Exists(backupFilePath))
                        {
                            File.Delete(backupFilePath);
                        }

                        _dbContext.SaveChanges();
                    }
                    catch (IOException ex)
                    {
                        // 發生 IO 異常時還原備份
                        RestoreBackupFile(backupFilePath, targetFilePath);
                        throw new FileSystemException(FileSystemErrorCode.NoAccess, $"檔案 IO 錯誤：{ex.Message}");
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        // 發生權限異常時還原備份
                        RestoreBackupFile(backupFilePath, targetFilePath);
                        throw new FileSystemException(FileSystemErrorCode.NoAccess, $"沒有足夠權限存取檔案：{ex.Message}");
                    }
                    catch (Exception ex)
                    {
                        // 發生其他異常時還原備份
                        RestoreBackupFile(backupFilePath, targetFilePath);
                        throw new FileSystemException(FileSystemErrorCode.Unspecified, $"上傳檔案時發生錯誤：{ex.Message}");
                    }
                }
                else
                {
                    // 檔案不存在的情況，建立新記錄
                    // 1. 上傳檔案
                    base.UploadFile(options);

                    // 2. 重新命名為 GUID.副檔名 格式
                    if (File.Exists(targetFilePath))
                    {
                        if (File.Exists(newFilePath))
                        {
                            File.Delete(newFilePath);
                        }
                        File.Move(targetFilePath, newFilePath);
                    }

                    // 3. 建立資料庫記錄
                    // 建立新的下載路徑，使用 fileGuid + 副檔名
                    string guidDownloadFilePath = Path.Combine(_downloadFilePath, targetDirectory, newFileName).Replace("\\", "/");

                    var fileUpload = new FileUpload
                    {
                        FK_WebsiteId = GetWebsiteId(),
                        FileGuid = fileGuid,
                        GuidKey = Guid.NewGuid(),
                        DownloadFileName = guidDownloadFilePath,
                        OriginalFileName = options.FileName,
                        ContentType = GetContentType(extension),
                        Size = new FileInfo(newFilePath).Length,
                        CreatorUserId = _userId,
                        CreationTime = DateTime.Now
                    };

                    _dbContext.FileUploads.Add(fileUpload);
                    _dbContext.SaveChanges();
                }
            }
            catch (IOException ex)
            {
                // 處理 IO 相關的異常
                System.Diagnostics.Debug.WriteLine($"IO error uploading file: {ex.Message}");
                throw new FileSystemException(FileSystemErrorCode.NoAccess, $"檔案存取錯誤：{ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                // 處理權限相關的異常
                System.Diagnostics.Debug.WriteLine($"Access error uploading file: {ex.Message}");
                throw new FileSystemException(FileSystemErrorCode.NoAccess, $"沒有足夠權限存取檔案：{ex.Message}");
            }
            catch (Exception ex)
            {
                // 處理其他上傳過程中的異常
                System.Diagnostics.Debug.WriteLine($"Error uploading file: {ex.Message}");
                throw new FileSystemException(FileSystemErrorCode.Unspecified, $"上傳檔案時發生錯誤：{ex.Message}");
            }
        }

        /// <summary>
        /// 重新命名檔案，將檔案從舊名稱更改為新名稱。會檢查副檔名是否為允許的類型。
        /// </summary>
        /// <param name="options"></param>
        /// <exception cref="FileSystemException"></exception>
        public override void RenameItem(FileSystemRenameItemOptions options)
        {
            if (RenameError(options.ItemNewName) is { } error)
                throw new FileSystemException(FileSystemErrorCode.WrongFileExtension, error);

            var source = FilePathChange.Normalize(options.Item.Path);
            var directory = FilePathChange.Normalize(Path.GetDirectoryName(source) ?? string.Empty);
            var target = directory.Length == 0 ? options.ItemNewName : $"{directory}/{options.ItemNewName}";
            ChangePath(source, target, () => File.Move(
                Path.Combine(RootDirectoryPath, PreparePath(source)),
                Path.Combine(RootDirectoryPath, PreparePath(target))));
        }

        /// <summary>
        /// 新檔名不能使用時傳回原因。
        /// </summary>
        internal static string? RenameError(string newName)
        {
            if (string.IsNullOrWhiteSpace(newName) || newName.IndexOfAny(new[] { '/', '\\' }) >= 0)
                return "檔名不可空白，也不可包含斜線。";
            // 允許更改檔名的類型
            var allowedExtensions = new[] { ".pdf", ".dwg" };
            return allowedExtensions.Contains(Path.GetExtension(newName).ToLowerInvariant())
                ? null
                : $"僅支援更名的副檔名為 {string.Join(", ", allowedExtensions)} 檔案";
        }

        /// <summary>
        /// 還原備份檔案，將備份檔案還原到原始路徑。上傳發生錯誤時會使用此方法。
        /// </summary>
        /// <param name="backupFilePath"></param>
        /// <param name="targetFilePath"></param>
        private void RestoreBackupFile(string backupFilePath, string targetFilePath)
        {
            try
            {
                // 發生異常時還原備份
                if (File.Exists(backupFilePath))
                {
                    if (File.Exists(targetFilePath))
                    {
                        File.Delete(targetFilePath);
                    }
                    File.Move(backupFilePath, targetFilePath);
                }
            }
            catch (Exception ex)
            {
                // 記錄備份還原失敗，但不拋出新的異常
                System.Diagnostics.Debug.WriteLine($"Failed to restore backup file: {ex.Message}");
            }
        }

        /// <summary>
        /// 取得檔案的 MIME 類型，根據副檔名來判斷。
        /// </summary>
        /// <param name="extension"></param>
        /// <returns></returns>
        private string GetContentType(string extension)
        {
            // 使用 FileExtensionContentTypeProvider 來取得對應的 MIME 類型
            var provider = new FileExtensionContentTypeProvider();
            string? contentType;
            if (provider.TryGetContentType("file" + extension, out contentType))
            {
                return contentType;
            }
            return "application/octet-stream";
        }

        /// <summary>
        /// 取得當前網站的 ID
        /// </summary>
        /// <returns></returns>
        private long GetWebsiteId()
        {
            try
            {
                // 從資料庫或其他方式獲取當前網站 ID
                // 這裡簡化處理，從目錄結構獲取網站 ID
                string orgName = Path.GetFileName(RootDirectoryPath);
                var website = _dbContext.Websites.FirstOrDefault(w => w.OrgName == orgName);
                return website?.Id ?? 0;
            }
            catch
            {
                return 0;
            }
        }        /// <summary>
                 /// 處理路徑，將斜線轉換為反斜線並去除多餘的反斜線。
                 /// </summary>
                 /// <param name="path"></param>
                 /// <returns></returns>
        private string PreparePath(string path)
        {
            return path?.Replace('/', '\\').Trim('\\') ?? string.Empty;
        }

        /// <summary>
        /// 從 HttpRequest 中取得搜尋值
        /// </summary>
        /// <returns></returns>
        private string GetSearchValue()
        {
            if (_httpRequest == null)
            {
                return string.Empty;
            }

            // 嘗試從 Form 中取得 searchValue 參數
            if (_httpRequest.HasFormContentType && _httpRequest.Form.ContainsKey("searchValue"))
            {
                return _httpRequest.Form["searchValue"].ToString().Trim();
            }

            // 嘗試從 QueryString 中取得 searchValue 參數
            if (_httpRequest.Query.ContainsKey("searchValue"))
            {
                return _httpRequest.Query["searchValue"].ToString().Trim();
            }

            return string.Empty;
        }

        /// <summary>
        /// 根據搜尋值過濾檔案項目
        /// </summary>
        /// <param name="items"></param>
        /// <param name="searchValue"></param>
        /// <returns></returns>
        private IEnumerable<FileSystemItem> FilterItemsBySearchValue(IEnumerable<FileSystemItem> items, string searchValue)
        {
            if (string.IsNullOrEmpty(searchValue))
            {
                return items;
            }

            items = items.Where(item =>
            {
                // 如果是目錄，不過濾
                if (item.IsDirectory)
                    return true;

                // 搜尋檔案名稱（不含副檔名）
                string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item.Name);
                if (fileNameWithoutExtension.Contains(searchValue, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                // 搜尋完整檔案名稱
                if (item.Name.Contains(searchValue, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                // 搜尋原始檔案名稱（如果有的話）
                if (item.CustomFields.ContainsKey(nameof(FileUpload.OriginalFileName)))
                {
                    string originalFileName = item.CustomFields[nameof(FileUpload.OriginalFileName)]?.ToString() ?? string.Empty;
                    if (originalFileName.Contains(searchValue, StringComparison.OrdinalIgnoreCase))
                        return true;

                    // 也搜尋原始檔案名稱不含副檔名的部分
                    string originalFileNameWithoutExtension = Path.GetFileNameWithoutExtension(originalFileName);
                    if (originalFileNameWithoutExtension.Contains(searchValue, StringComparison.OrdinalIgnoreCase))
                        return true;
                }

                return false;
            });

            return items;
        }

    }
}
