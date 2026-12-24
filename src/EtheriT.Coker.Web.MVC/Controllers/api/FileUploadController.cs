using AutoMapper;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.Advertise;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Dto.Files;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.Advertise;
using EtheriT.Coker.Application.Shared.Dto.Files;
using EtheriT.Coker.Application.Shared.Freight;
using EtheriT.Coker.Application.Shared.HtmlContent;
using EtheriT.Coker.Application.Shared.Dto.StoreSet;
using EtheriT.Coker.Application.StoreSet;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace EtheriT.Coker.Web.MVC.Controllers.api
{
    [Route("api/[controller]/[action]")]
    [ApiController]
    [Authorize]
    public class FileUploadController : Controller
    {
        private const int SpecMediaLimitForLayout1 = 1;

        private readonly IFileUploadAppService fileUploadAppService;
        private readonly IHtmlContentAppService htmlContentAppService;
        private readonly IStoreSetAppService storeSetAppService;
        private readonly LoginUserData loginUserData;


        public FileUploadController(IFileUploadAppService fileUploadAppService, IHtmlContentAppService htmlContentAppService, IStoreSetAppService storeSetAppService, LoginUserData loginUserData)
        {
            this.fileUploadAppService = fileUploadAppService;
            this.htmlContentAppService = htmlContentAppService;
            this.storeSetAppService = storeSetAppService;
            this.loginUserData = loginUserData;
        }
        [HttpPost]
        //[ValidateAntiForgeryToken]
        public async Task<ResponseMessageDto> uploadFiles(IList<IFormFile> files, [FromForm] string? areakey, [FromForm] string? filename, [FromForm] int type, [FromForm] long? id, [FromForm] long? sid, [FromForm] int serno, [FromForm] bool isVisible, [FromForm] bool convert = true, [FromForm] bool isEncryption = false, [FromForm] bool gallery = false, [FromForm] string? progressId = null)
        {
            // 前端帶 progressId 時，動畫圖片逐格處理的進度可由 uploadProgress 輪詢。
            using var progress = UploadProcessingProgress.IsValidId(progressId)
                ? UploadProcessingProgress.Begin(await loginUserData.GetUserId(), progressId)
                : null;
            return await uploadFilesCore(files, areakey, filename, type, id, sid, serno, isVisible, convert, isEncryption, gallery);
        }

        /// <summary>查詢上傳後伺服器處理進度（例如 GIF 第幾張影格）。查無資料時 found=false。</summary>
        [HttpGet]
        public async Task<IActionResult> uploadProgress(string? id)
        {
            var snapshot = UploadProcessingProgress.Find(await loginUserData.GetUserId(), id);
            Response.Headers.CacheControl = "no-store";
            return snapshot == null
                ? Json(new { found = false })
                : Json(new
                {
                    found = true,
                    fileIndex = snapshot.FileIndex,
                    fileCount = snapshot.FileCount,
                    fileName = snapshot.FileName,
                    step = snapshot.Step,
                    stage = snapshot.Stage,
                    current = snapshot.Current,
                    total = snapshot.Total,
                    finished = snapshot.Finished,
                    secondsSinceUpdate = snapshot.SecondsSinceUpdate
                });
        }

        private async Task<ResponseMessageDto> uploadFilesCore(IList<IFormFile> files, string? areakey, string? filename, int type, long? id, long? sid, int serno, bool isVisible, bool convert, bool isEncryption, bool gallery)
        {
            if (gallery)
                return await fileUploadAppService.uploadGalleryFiles(files);

            FileBindTypeEnum s = (FileBindTypeEnum)type;
            switch (s)
            {
                case FileBindTypeEnum.產品:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "Product", convert);
                case FileBindTypeEnum.產品規格圖:
                    {
                        var limitError = await CheckSpecMediaLimitAsync((long)sid);
                        if (limitError != null) return limitError;

                        return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "Product", convert);
                    }
                case FileBindTypeEnum.產品檔案:
                    return await fileUploadAppService.uploadFiles(files, filename ?? "", areakey ?? "", type, id ?? 0, (long)sid, serno, "Product/File", isVisible, false);
                case FileBindTypeEnum.選單圖:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "Menu", convert);
                case FileBindTypeEnum.選單Icon:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "MenuIcon", convert);
                case FileBindTypeEnum.選單覆蓋:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "MenuMouseOver", convert);
                case FileBindTypeEnum.技術證照:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "TechnicalCertificate", convert);
                case FileBindTypeEnum.右側浮動廣告:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "RightSideAd", convert);
                case FileBindTypeEnum.文章管理:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "Article", convert);
                case FileBindTypeEnum.文章檔案:
                    return await fileUploadAppService.uploadFiles(files, filename ?? "", areakey ?? "", type, id ?? 0, (long)sid, serno, "Article/File", isVisible, isEncryption);
                case FileBindTypeEnum.進入廣告:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "EnterAd", convert);
                case FileBindTypeEnum.自訂廣告:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "CustomAd", convert);
                case FileBindTypeEnum.網站圖示:
                case FileBindTypeEnum.網站Logo:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "Website", convert);
                case FileBindTypeEnum.分享圖示:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "Share", convert);
                case FileBindTypeEnum.大頭貼:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "SelfData", convert);
                case FileBindTypeEnum.元件圖片:
                    return await fileUploadAppService.uploadMediaFiles(files, type, (long)sid, serno, "Component", convert);
                default:
                    return await fileUploadAppService.uploadHtmlContentFiles(files);
            }
        }
        // 目前商品頁版型不是 Layout_2 時限制規格圖片張數；未超過時回傳 null。
        private async Task<ResponseMessageDto?> CheckSpecMediaLimitAsync(long sid)
        {
            var productPageLayout = await storeSetAppService.getValues(new StoreSetGetValueInput { key = "ProductPageLayout" });
            var isLayout2 = productPageLayout.Success
                && productPageLayout.detailItem?.value != null
                && productPageLayout.detailItem.value.Contains("Layout_2");
            if (isLayout2) return null;

            // 一次呼叫的多個 files 是「同一張圖的原圖／壓縮／縮圖」，只會建立一筆 FileBind，
            // 所以這裡比的是既有張數，不是 files.Count。
            var existing = await fileUploadAppService.CountBindFilesAsync(sid, (int)FileBindTypeEnum.產品規格圖);
            return existing < SpecMediaLimitForLayout1
                ? null
                : new ResponseMessageDto
                {
                    Success = false,
                    Error = $"目前商品頁版型的規格圖片最多 {SpecMediaLimitForLayout1} 張"
                };
        }
        /// <summary>媒體庫：目前網站可重複使用的檔案清單。</summary>
        [HttpGet]
        public async Task<MediaLibraryPageDto> MediaLibrary([FromQuery] MediaLibraryQueryDto dto)
        {
            Response.Headers.CacheControl = "no-store";
            return await fileUploadAppService.getMediaLibrary(dto);
        }
        /// <summary>使用媒體庫的既有檔案，回傳格式與 uploadFiles 相同。</summary>
        [HttpPost]
        public async Task<ResponseMessageDto> BindMediaLibraryFile(MediaLibraryBindDto dto)
        {
            if (dto.Type == (int)FileBindTypeEnum.產品規格圖)
            {
                var limitError = await CheckSpecMediaLimitAsync(dto.Sid);
                if (limitError != null) return limitError;
            }
            return await fileUploadAppService.bindMediaLibraryFile(dto);
        }
        [HttpPost]
        public async Task<UploadFileOutputDto> EnsureGalleryImages(GalleryImagesEnsureDto dto)
        {
            return await fileUploadAppService.ensureGalleryImages(dto.Paths);
        }
        [HttpPost]
        public async Task<ActionResult<CanvasImageInspectOutputDto>> InspectCanvasImages(CanvasImageInspectInputDto dto)
        {
            if (!await loginUserData.isSystemUser()) return Forbid();
            return await fileUploadAppService.inspectCanvasImages(dto.Paths);
        }
        [HttpPost]
        public async Task<ActionResult<UploadFileOutputDto>> ImportCanvasImages(CanvasImageImportInputDto dto)
        {
            if (!await loginUserData.isSystemUser()) return Forbid();
            return await fileUploadAppService.importCanvasImages(dto.Paths);
        }
        [HttpPost]
        //[ValidateAntiForgeryToken]
        public async Task<UploadFileOutputDto> upload360Files(
            IList<IFormFile> files,
            [FromForm] IList<int>? fileIndexes,
            [FromForm] IList<long>? frameIds,
            [FromForm] int type,
            [FromForm] long sid,
            [FromForm] int serno,
            [FromForm] long id = 0)
        {
            FileBindTypeEnum s = (FileBindTypeEnum)type;
            switch (s)
            {
                case FileBindTypeEnum.產品:
                    return await fileUploadAppService.upload360Files(
                        files,
                        fileIndexes ?? new List<int>(),
                        frameIds ?? new List<long>(),
                        type,
                        sid,
                        serno,
                        id,
                        "Product");
                default:
                    return null;
            }
        }
        [HttpPost]
        public async Task<ResponseMessageDto> uploadYTLink(FileYTLinkUploadDto dto)
        {
            FileBindTypeEnum s = (FileBindTypeEnum)dto.Type;
            switch (s)
            {
                case FileBindTypeEnum.產品:
                case FileBindTypeEnum.產品規格圖:
                case FileBindTypeEnum.自訂廣告:
                    return await fileUploadAppService.uploadYTLink(dto);
                default:
                    return null;
            }
        }
        [HttpPost]
        public async Task<ResponseMessageDto> uploadExternalVideo([FromForm] FileYTLinkUploadDto dto, IFormFile? thumbnail, [FromForm] bool removeThumbnail = false, [FromForm] string aspectRatio = "auto")
        {
            FileBindTypeEnum s = (FileBindTypeEnum)dto.Type;
            switch (s)
            {
                case FileBindTypeEnum.產品:
                case FileBindTypeEnum.產品規格圖:
                case FileBindTypeEnum.自訂廣告:
                    if (fileUploadAppService is FileUploadAppService service)
                        return await service.uploadExternalVideo(dto, thumbnail, removeThumbnail, aspectRatio);
                    return new ResponseMessageDto { Success = false, Error = "外嵌影片服務尚未就緒" };
                default:
                    return new ResponseMessageDto { Success = false, Error = "不支援的檔案綁定類型" };
            }
        }
        [HttpPost]
        public async Task<ResponseMessageDto> getFileList(GetFileListDto dto)
        {
            return await htmlContentAppService.getHtmlContentFiles(dto);
        }
        [HttpPost]
        public async Task<List<FileGetImgDto>> getImgFiles(FileGetImgInputDto dto)
        {
            return await fileUploadAppService.getImgFiles(dto);
        }
        [HttpGet]
        public async Task<List<FileGetDisplayDto>> getAdvertiseFiles(long Aid, int type)
        {
            return await fileUploadAppService.getAdvertiseFiles(Aid, type);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> fileSortChange(FileChangeSortDto dto)
        {
            return await fileUploadAppService.fileSortChange(dto);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> fileDataChange(FileDataChangeDto dto)
        {
            return await fileUploadAppService.fileDataChange(dto);
        }
        [HttpDelete]
        public async Task<ResponseMessageDto> DeleteFile(DeleteDtoByKey dto)
        {
            return await fileUploadAppService.deleteFile(dto.key);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> UnusedImages(UnusedImagesInputDto dto)
        {
            return await fileUploadAppService.UnusedImagesAsync(dto);
        }
        [HttpPost]
        public async Task<ResponseMessageDto> DeleteFileById(FileDeleteDto dto)
        {
            return await fileUploadAppService.deleteFileById(dto);
        }
        [HttpGet]
        public async Task<IActionResult> DecryptFile(long fid)
        {
            var result = await fileUploadAppService.DecryptFile(fid);

            if (!result.Success) return BadRequest(result.ErrorMessage);

            var disposition = CanInline(result.ContentType) ? "inline" : "attachment";

            var ext = Path.GetExtension(result.FileName);
            var asciiFileName = $"download{ext}";

            var contentDisposition = new ContentDispositionHeaderValue(disposition)
            {
                FileName = asciiFileName,
                FileNameStar = result.FileName
            };

            Response.Headers["Content-Disposition"] = contentDisposition.ToString();

            if (!result.IsEncryptedFile)
            {
                var stream = new FileStream(result.PhysicalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                return File(stream, result.ContentType);
            }
            else return File(result.Bytes, result.ContentType);
        }
        private bool CanInline(string? contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType)) return false;
            return contentType.StartsWith("image/") || contentType == "application/pdf" || contentType.StartsWith("text/") || contentType.StartsWith("video/");
        }
    }
}
