namespace APIQA.FileService.Models;

public record UploadResult(
    Guid FileId,
    string Bucket,
    string ObjectKey,
    string? Url,
    long SizeBytes,
    string ContentType,
    DateTime CreatedAt);

public record FileMetadata(
    Guid FileId,
    string Bucket,
    string ObjectKey,
    string? ProjectId,
    string? ReportType,
    long SizeBytes,
    string ContentType,
    DateTime CreatedAt);
