using DevExtreme.AspNet.Mvc.FileManagement;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EtheriT.Coker.Application.Shared.FileManagement
{
    public interface IFileManagementAppService
    {
        object FileSystem(FileSystemCommand command, string arguments, HttpRequest request);
        Task<bool> CheckFileHasBindingsAsync(string filePath);
        Task<bool> CheckFileExistsAsync(string directoryPath, string fileName);
        Task<IReadOnlyList<FileCleanupItemDto>> GetUnreferencedFilesAsync();
        Task<IReadOnlyList<FileCleanupItemDto>> GetRecycleBinFilesAsync();
        Task<FileReferenceResultDto> GetFileReferencesAsync(long fileUploadId);
        Task<FilePathUsageDto> GetPathUsageAsync(FilePathUsageRequestDto request);
        Task MoveToRecycleBinAsync(long fileUploadId);
        Task<FileCleanupBatchResultDto> MoveAllUnreferencedToRecycleBinAsync();
        Task<int> MoveFilesToRecycleBinAsync(IReadOnlyCollection<long> fileUploadIds, string reason, bool includeReferenced = false);
        Task RestoreFromRecycleBinAsync(long fileUploadId);
        Task PermanentlyDeleteAsync(long fileUploadId);
    }
}
