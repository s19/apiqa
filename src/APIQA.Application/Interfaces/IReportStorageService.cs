namespace APIQA.Application.Interfaces;

public interface IReportStorageService
{
    Task<string?> UploadHtmlAsync(string bucket, string objectKey, string html, CancellationToken ct = default);
    Task<string?> GetPresignedUrlAsync(string bucket, string objectKey, CancellationToken ct = default);
}
