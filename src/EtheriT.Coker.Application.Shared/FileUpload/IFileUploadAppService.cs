using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Dto.Files;
using EtheriT.Coker.Application.Shared.Dto.Files;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Application
{
    public interface IFileUploadAppService
    {
        public Task<UploadFileOutputDto> uploadTempFiles(IList<IFormFile> files);
        public Task<(string Html, string Css)> NormalizeInlineImagesAsync(string? html, string? css);
        public Task<UploadFileOutputDto> uploadHtmlContentFiles(IList<IFormFile> files);
        public Task<UploadFileOutputDto> uploadGalleryFiles(IList<IFormFile> files);
        public Task<UploadFileOutputDto> ensureGalleryImages(IReadOnlyCollection<string> paths);
        public Task<CanvasImageInspectOutputDto> inspectCanvasImages(IReadOnlyCollection<string> paths);
        public Task<UploadFileOutputDto> importCanvasImages(IReadOnlyCollection<string> paths);
        public Task<UploadFileOutputDto> uploadMediaFiles(IList<IFormFile> files, int type, long sid, int serno, string page, bool convert);
        public Task<UploadFileOutputDto> uploadFiles(IList<IFormFile> files, string filename, string areakey, int type,long id, long sid, int serno, string page, bool isVisible, bool isEncryption);
        /// <summary>列出目前網站可重複使用的檔案。</summary>
        public Task<MediaLibraryPageDto> getMediaLibrary(MediaLibraryQueryDto dto);
        /// <summary>把媒體庫的既有檔案綁定到指定資料，不複製檔案；回傳格式與上傳相同。</summary>
        public Task<UploadFileOutputDto> bindMediaLibraryFile(MediaLibraryBindDto dto);
        public Task<UploadFileOutputDto> upload360Files(IList<IFormFile> files, IList<int> fileIndexes, IList<long> frameIds, int type, long sid, int serno, long id, string page);
        public Task<ResponseMessageDto> uploadYTLink(FileYTLinkUploadDto dto);
        public Task<ResponseMessageDto> uploadImageLink(List<FileImageImportDto> dto);
		public Task<ResponseMessageDto> uploadImageLink(FileImageImportDto dto);
        public Task<string> getImgUrl(long? imgid, long websiteid);
        public Task<List<FileGetImgDto>> getImgFiles(FileGetImgInputDto dto);
        public Task<List<FileGetImgDto>> getImgsFiles(FileGetImgsInputDto dto);
        public Task<List<string>> getImgFilesById(List<long> Ids, int size);
        public Task<Dictionary<long, string>> GetImgFileMapByIdAsync(List<long> ids, int size);
        public Task<List<FileGetProdDisplayDto>> getProdFiles(long Pid);
        public Task<List<FileGetArticleDisplayDto>> getArticleFiles(long Aid);
        public Task<List<FileGetDisplayDto>> getAdvertiseFiles(long Aid, int type);
        public Task<Dictionary<long, List<FileGetDisplayDto>>> GetAdvertiseFilesBatchAsync(IReadOnlyCollection<long> advertiseIds, int type);
        public Task<List<FileGetProdDisplayDto>> getProdMultimedia(long Pid, int size);
        public Task<List<FileGetProdDisplayDto>> getSpecMultimedia(long Pid, int size);
        public Task<int> CountBindFilesAsync(long sid, int type);
        public Task<ResponseMessageDto> fileSortChange(FileChangeSortDto dto);
        public Task<ResponseMessageDto> fileDataChange(FileDataChangeDto dto);
        public Task<string?> GetProductImageAltAsync(long prodId, long uploadId);
        public Task<ResponseMessageDto> deleteFile(Guid key);
        public Task<ResponseMessageDto> deleteFileById(FileDeleteDto dto);
        public Task<ResponseMessageDto> deleteFile(string path);
        public Task<ResponseMessageDto> UnusedImagesAsync(UnusedImagesInputDto dto);
        public Task<ResponseMessageDto> insertNotFondFile(InsertNotFoundFileDto dto);
        public Task<Dictionary<long, string>> GetMinImageMapAsync(List<long> prodIds);
        public Task<Dictionary<long, long>> GetValidCoverUploadIdMapAsync(List<long> prodIds, long websiteId);
        public Task<bool> IsProductCoverCandidateAsync(long prodId, long uploadId, long websiteId);
        public Task<Dictionary<long, long>> GetProductDisplayUploadIdMapAsync(List<long> prodIds, long websiteId);
        public Task<Dictionary<long, string>> GetProductDisplayImageMapAsync(List<long> prodIds, long websiteId, int size);
        public Task<DownloadPayload> DecryptFile(long fid);

    }
}
