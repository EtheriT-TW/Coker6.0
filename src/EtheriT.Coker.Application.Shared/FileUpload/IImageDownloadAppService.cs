using EtheriT.Coker.Application.Shared.Dto.Files;

namespace EtheriT.Coker.Application
{
    public interface IImageDownloadAppService
    {
        Task<ImageDownloadResultDto> PrepareAsync(string? imagePath, CancellationToken token);
    }
}
