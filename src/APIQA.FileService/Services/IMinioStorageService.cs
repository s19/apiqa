using APIQA.FileService.Models;

namespace APIQA.FileService.Services;

public interface IMinioStorageService
{
    Task<UploadResult> UploadAsync(string bucket, string objectKey, Stream content, string contentType, CancellationToken ct = default);
    Task<Stream> DownloadAsync(string bucket, string objectKey, CancellationToken ct = default);
    Task<string> GetPresignedUrlAsync(string bucket, string objectKey, int expirySeconds = 3600);
    Task DeleteAsync(string bucket, string objectKey, CancellationToken ct = default);
    Task<IEnumerable<FileMetadata>> ListAsync(string bucket, string prefix = "", CancellationToken ct = default);
    Task EnsureBucketsAsync(CancellationToken ct = default);
}
