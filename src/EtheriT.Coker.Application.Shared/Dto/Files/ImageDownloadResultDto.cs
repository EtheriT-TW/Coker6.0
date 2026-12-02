namespace EtheriT.Coker.Application.Shared.Dto.Files
{
    public sealed class ImageDownloadResultDto
    {
        public bool Success { get; init; }
        public string? PhysicalPath { get; init; }
        public string? ContentType { get; init; }
        public string? FileName { get; init; }
        public string? ErrorMessage { get; init; }
    }
}
