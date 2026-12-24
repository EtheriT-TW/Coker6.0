using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Core.Models;
using IODirectory = System.IO.Directory;

namespace EtheriT.Coker.Application.FileManagement
{
    public sealed record FileRecycleMove(string OriginalPath, string RecyclePath);

    public static class FileRecycleStorage
    {
        public const string DirectoryName = "_Remove";

        // 由「清除站台資料」指定類別移入的檔案：滿保留天數就永久刪除，仍被頁面引用也刪。
        public const string PartialClearReason = "由清除站台資料（指定類別）移入";

        // 外嵌影片、Excel 匯入的圖片連結只存網址、沒有實體檔：移入、還原、永久刪除都只處理資料，不搬檔。
        public static bool IsExternalUrl(string? downloadFileName)
        {
            var path = downloadFileName?.Trim();
            return path != null
                && (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
        }

        public static IReadOnlyList<FileRecycleMove> MoveToRecycleBin(
            IUploadPathResolver uploadPathResolver,
            string orgName,
            IEnumerable<FileUpload> files)
        {
            var moved = new List<FileRecycleMove>();
            try
            {
                foreach (var file in files)
                {
                    if (string.IsNullOrWhiteSpace(file.DownloadFileName) || IsExternalUrl(file.DownloadFileName))
                        continue;

                    var originalPath = uploadPathResolver
                        .GetPhysicalPathFromDownloadFileName(orgName, file.DownloadFileName);
                    var recyclePath = GetRecyclePath(
                        uploadPathResolver,
                        orgName,
                        file.DownloadFileName);

                    if (!File.Exists(originalPath))
                    {
                        // 已搬入隔離區時視為完成，讓先前中斷的操作可以安全重試。
                        if (File.Exists(recyclePath))
                            continue;
                        throw new FileNotFoundException("找不到要移入資源回收桶的實體檔案。", originalPath);
                    }
                    if (File.Exists(recyclePath))
                        throw new IOException($"資源回收桶已存在同路徑檔案：{recyclePath}");

                    IODirectory.CreateDirectory(Path.GetDirectoryName(recyclePath)!);
                    File.Move(originalPath, recyclePath);
                    moved.Add(new FileRecycleMove(originalPath, recyclePath));
                }
                return moved;
            }
            catch
            {
                RestoreMovedFiles(moved);
                throw;
            }
        }

        public static IReadOnlyList<FileRecycleMove> RestoreFromRecycleBin(
            IUploadPathResolver uploadPathResolver,
            string orgName,
            IEnumerable<FileUpload> files)
        {
            var restored = new List<FileRecycleMove>();
            try
            {
                foreach (var file in files)
                {
                    if (string.IsNullOrWhiteSpace(file.DownloadFileName) || IsExternalUrl(file.DownloadFileName))
                        continue;

                    var originalPath = uploadPathResolver
                        .GetPhysicalPathFromDownloadFileName(orgName, file.DownloadFileName);
                    var recyclePath = GetRecyclePath(
                        uploadPathResolver,
                        orgName,
                        file.DownloadFileName);

                    // 相容功能上線前只做軟刪除、檔案仍在原路徑的回收桶資料。
                    if (!File.Exists(recyclePath))
                    {
                        if (File.Exists(originalPath))
                            continue;
                        throw new FileNotFoundException("找不到可還原的實體檔案。", recyclePath);
                    }
                    if (File.Exists(originalPath))
                        throw new IOException($"原路徑已有檔案，無法還原：{originalPath}");

                    IODirectory.CreateDirectory(Path.GetDirectoryName(originalPath)!);
                    File.Move(recyclePath, originalPath);
                    restored.Add(new FileRecycleMove(originalPath, recyclePath));
                    DeleteEmptyRecycleDirectories(uploadPathResolver, orgName, recyclePath);
                }
                return restored;
            }
            catch
            {
                MoveRestoredFilesBack(restored);
                throw;
            }
        }

        public static string GetStoredRecyclePath(
            IUploadPathResolver uploadPathResolver,
            string orgName,
            string downloadFileName)
        {
            var recyclePath = GetRecyclePath(uploadPathResolver, orgName, downloadFileName);
            if (File.Exists(recyclePath))
                return recyclePath;

            // 相容功能上線前的回收桶資料。
            return uploadPathResolver.GetPhysicalPathFromDownloadFileName(orgName, downloadFileName);
        }

        public static void PermanentlyDelete(
            IUploadPathResolver uploadPathResolver,
            string orgName,
            string downloadFileName,
            bool recycledOnly = false)
        {
            if (IsExternalUrl(downloadFileName))
                return;

            var recyclePath = GetRecyclePath(uploadPathResolver, orgName, downloadFileName);
            if (File.Exists(recyclePath))
            {
                File.Delete(recyclePath);
                DeleteEmptyRecycleDirectories(uploadPathResolver, orgName, recyclePath);
                return;
            }

            // 原路徑可能已重新上傳新檔案，只刪回收桶裡的。
            if (recycledOnly)
                return;

            // 相容功能上線前尚未搬入隔離區的回收桶資料。
            var originalPath = uploadPathResolver
                .GetPhysicalPathFromDownloadFileName(orgName, downloadFileName);
            if (File.Exists(originalPath))
                File.Delete(originalPath);
        }

        public static void RestoreMovedFiles(IEnumerable<FileRecycleMove> movedFiles)
        {
            foreach (var moved in movedFiles.Reverse())
            {
                if (!File.Exists(moved.RecyclePath) || File.Exists(moved.OriginalPath))
                    continue;
                IODirectory.CreateDirectory(Path.GetDirectoryName(moved.OriginalPath)!);
                File.Move(moved.RecyclePath, moved.OriginalPath);
            }
        }

        public static void MoveRestoredFilesBack(IEnumerable<FileRecycleMove> restoredFiles)
        {
            foreach (var restored in restoredFiles.Reverse())
            {
                if (!File.Exists(restored.OriginalPath) || File.Exists(restored.RecyclePath))
                    continue;
                IODirectory.CreateDirectory(Path.GetDirectoryName(restored.RecyclePath)!);
                File.Move(restored.OriginalPath, restored.RecyclePath);
            }
        }

        private static string GetRecyclePath(
            IUploadPathResolver uploadPathResolver,
            string orgName,
            string downloadFileName)
        {
            var rootPath = Path.GetFullPath(uploadPathResolver.GetRootPath(orgName));
            var originalPath = Path.GetFullPath(uploadPathResolver
                .GetPhysicalPathFromDownloadFileName(orgName, downloadFileName));
            var relativePath = Path.GetRelativePath(rootPath, originalPath);
            if (relativePath.StartsWith("..", StringComparison.Ordinal)
                || Path.IsPathRooted(relativePath))
            {
                throw new IOException("檔案不在網站 Upload 目錄內。");
            }

            var recycleRoot = Path.GetFullPath(Path.Combine(rootPath, DirectoryName));
            var recyclePath = Path.GetFullPath(Path.Combine(recycleRoot, relativePath));
            if (!recyclePath.StartsWith(
                recycleRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("資源回收桶路徑不合法。");
            }
            return recyclePath;
        }

        private static void DeleteEmptyRecycleDirectories(
            IUploadPathResolver uploadPathResolver,
            string orgName,
            string filePath)
        {
            var recycleRoot = Path.GetFullPath(Path.Combine(
                uploadPathResolver.GetRootPath(orgName),
                DirectoryName));
            var directory = Path.GetDirectoryName(filePath);
            while (!string.IsNullOrWhiteSpace(directory)
                && directory.StartsWith(recycleRoot, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(directory, recycleRoot, StringComparison.OrdinalIgnoreCase))
            {
                if (IODirectory.EnumerateFileSystemEntries(directory).Any())
                    break;
                IODirectory.Delete(directory);
                directory = Path.GetDirectoryName(directory);
            }
        }
    }
}
