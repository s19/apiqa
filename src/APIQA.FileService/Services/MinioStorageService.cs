using APIQA.FileService.Models;
using Minio;
using Minio.DataModel.Args;

namespace APIQA.FileService.Services;

public class MinioStorageService : IMinioStorageService
{
    private readonly IMinioClient _minio;
    private readonly IConfiguration _cfg;

    public MinioStorageService(IMinioClient minio, IConfiguration cfg)
    {
        _minio = minio;
        _cfg = cfg;
    }

    public async Task EnsureBucketsAsync(CancellationToken ct = default)
    {
        var buckets = _cfg.GetSection("MinIO:Buckets").Get<string[]>()
                      ?? new[] { "quality-reports", "security-reports", "k6-reports" };
        foreach (var bucket in buckets)
        {
            var exists = await _minio.BucketExistsAsync(new BucketExistsArgs().WithBucket(bucket), ct);
            if (!exists)
                await _minio.MakeBucketAsync(new MakeBucketArgs().WithBucket(bucket), ct);
        }
    }

    public async Task<UploadResult> UploadAsync(
        string bucket, string objectKey, Stream content, string contentType, CancellationToken ct = default)
    {
        var exists = await _minio.BucketExistsAsync(new BucketExistsArgs().WithBucket(bucket), ct);
        if (!exists)
            await _minio.MakeBucketAsync(new MakeBucketArgs().WithBucket(bucket), ct);

        if (!content.CanSeek)
        {
            var ms = new MemoryStream();
            await content.CopyToAsync(ms, ct);
            ms.Position = 0;
            content = ms;
        }

        var size = content.Length;
        await _minio.PutObjectAsync(new PutObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey)
            .WithStreamData(content)
            .WithObjectSize(size)
            .WithContentType(contentType), ct);

        string? url = null;
        try { url = await GetPresignedUrlAsync(bucket, objectKey); }
        catch { /* optional */ }

        return new UploadResult(Guid.NewGuid(), bucket, objectKey, url, size, contentType, DateTime.UtcNow);
    }

    public async Task<Stream> DownloadAsync(string bucket, string objectKey, CancellationToken ct = default)
    {
        var ms = new MemoryStream();
        await _minio.GetObjectAsync(new GetObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey)
            .WithCallbackStream(stream => stream.CopyTo(ms)), ct);
        ms.Position = 0;
        return ms;
    }

    public Task<string> GetPresignedUrlAsync(string bucket, string objectKey, int expirySeconds = 3600) =>
        _minio.PresignedGetObjectAsync(new PresignedGetObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey)
            .WithExpiry(expirySeconds));

    public Task DeleteAsync(string bucket, string objectKey, CancellationToken ct = default) =>
        _minio.RemoveObjectAsync(new RemoveObjectArgs().WithBucket(bucket).WithObject(objectKey), ct);

    public async Task<IEnumerable<FileMetadata>> ListAsync(string bucket, string prefix = "", CancellationToken ct = default)
    {
        var list = new List<FileMetadata>();
        var args = new ListObjectsArgs().WithBucket(bucket).WithPrefix(prefix).WithRecursive(true);
        await foreach (var item in _minio.ListObjectsEnumAsync(args, ct))
        {
            list.Add(new FileMetadata(
                Guid.Empty, bucket, item.Key, null, null, (long)item.Size, "",
                item.LastModifiedDateTime?.ToUniversalTime() ?? DateTime.UtcNow));
        }
        return list;
    }
}
