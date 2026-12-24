using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Dto.Files;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace EtheriT.Coker.Application;

// 頁面編輯器存檔後，清理編輯圖片時留下的舊版本。
public partial class FileUploadAppService
{
    private const int UnusedImagesMaxCount = 200;

    // 查詢時 Object 為沒有使用的圖片代號；移除時 Object 為移到資源回收桶的張數。
    public async Task<ResponseMessageDto> UnusedImagesAsync(UnusedImagesInputDto dto)
    {
        var response = new ResponseMessageDto();
        try
        {
            if (fileReferenceScanner == null)
                throw new InvalidOperationException("目前執行環境未啟用檔案引用掃描與回收權限");

            var websiteId = await loginUserData.GetWebsiteId();
            var keys = dto.Keys.Distinct().Take(UnusedImagesMaxCount).ToList();
            var paths = StoredUploadPaths(dto.Paths.Take(UnusedImagesMaxCount), await loginUserData.GetWebsiteOrgName());
            var files = await db.FileUploads.AsNoTracking()
                .Where(file => file.FK_WebsiteId == websiteId && !file.IsDeleted
                    && file.ContentType.StartsWith("image/")
                    && (keys.Contains(file.GuidKey) || paths.Contains(file.DownloadFileName!)))
                .Select(file => new { file.Id, file.GuidKey })
                .ToListAsync();
            var fileIds = files.Select(file => file.Id).ToList();

            if (dto.Recycle)
            {
                // 移除前會重新掃描，詢問期間又被使用的圖片會保留。
                if (fileIds.Count > 0)
                    await RecycleUnreferencedFilesAsync(fileIds, websiteId);
                var remaining = await db.FileUploads.AsNoTracking()
                    .CountAsync(file => fileIds.Contains(file.Id) && !file.IsDeleted);
                response.Object = files.Count - remaining;
            }
            else if (files.Count == 0)
            {
                response.Object = Array.Empty<Guid>();
            }
            else
            {
                var referencedIds = await fileReferenceScanner.GetReferencedFileIdsAsync(websiteId);
                var familyGraph = await GetRecycleFamilyGraphAsync(websiteId);
                response.Object = files
                    .Where(file => !ExpandRecycleFamily(file.Id, familyGraph).Any(referencedIds.Contains))
                    .Select(file => file.GuidKey)
                    .ToArray();
            }
            response.Success = true;
        }
        catch (Exception ex)
        {
            response.Error = ex.Message;
        }

        if (dto.Recycle)
            await loginUserData.SetLogs(
                string.Join(",", dto.Keys.Select(key => key.ToString()).Concat(dto.Paths).Take(UnusedImagesMaxCount)),
                JsonConvert.SerializeObject(response));
        return response;
    }

    // 檔案紀錄的路徑可能含或不含網站目錄，兩種寫法都要比對。
    private static List<string> StoredUploadPaths(IEnumerable<string> urls, string orgName)
    {
        var paths = new List<string>();
        foreach (var url in urls)
        {
            if (string.IsNullOrWhiteSpace(url)
                || !TryParseUploadPath(url, orgName, out var folder, out var fileName) || fileName == "") continue;
            var path = folder == "" ? fileName : $"{folder}/{fileName}";
            paths.Add($"/upload/{path}");
            paths.Add($"/upload/{orgName}/{path}");
        }
        return paths;
    }
}
