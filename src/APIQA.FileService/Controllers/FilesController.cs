using APIQA.FileService.Services;
using Microsoft.AspNetCore.Mvc;

namespace APIQA.FileService.Controllers;

[ApiController]
[Route("api/files")]
public class FilesController : ControllerBase
{
    private readonly IMinioStorageService _store;
    public FilesController(IMinioStorageService store) => _store = store;

    [HttpPost("upload")]
    public async Task<IActionResult> Upload(IFormFile file, [FromForm] string? bucket, [FromForm] string? objectKey,
        [FromForm] string? projectId, [FromForm] string? reportType, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { error = "file обязателен" });

        var b = string.IsNullOrWhiteSpace(bucket) ? MapBucket(reportType) : bucket;
        var key = string.IsNullOrWhiteSpace(objectKey)
            ? $"projects/{projectId ?? "unknown"}/{DateTime.UtcNow:yyyy-MM-dd}/{file.FileName}"
            : objectKey;
        await using var stream = file.OpenReadStream();
        var result = await _store.UploadAsync(b, key, stream, file.ContentType ?? "application/octet-stream", ct);
        return Ok(result);
    }

    [HttpGet("content")]
    public async Task<IActionResult> Download([FromQuery] string bucket, [FromQuery] string objectKey, CancellationToken ct)
    {
        var stream = await _store.DownloadAsync(bucket, objectKey, ct);
        return File(stream, "application/octet-stream", Path.GetFileName(objectKey));
    }

    [HttpGet("url")]
    public async Task<IActionResult> PresignedUrl([FromQuery] string bucket, [FromQuery] string objectKey)
    {
        var url = await _store.GetPresignedUrlAsync(bucket, objectKey);
        return Ok(new { url });
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string bucket = "quality-reports",
        [FromQuery] string? projectId = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        CancellationToken ct = default)
    {
        var prefix = string.IsNullOrWhiteSpace(projectId) ? "" : $"projects/{projectId}";
        var items = (await _store.ListAsync(bucket, prefix, ct)).AsEnumerable();
        if (from is DateTime f) items = items.Where(x => x.CreatedAt >= f);
        if (to is DateTime t) items = items.Where(x => x.CreatedAt <= t);
        return Ok(items);
    }

    [HttpDelete]
    public async Task<IActionResult> Delete([FromQuery] string bucket, [FromQuery] string objectKey, CancellationToken ct)
    {
        await _store.DeleteAsync(bucket, objectKey, ct);
        return NoContent();
    }

    [HttpGet("{bucket}/{*objectKey}")]
    public async Task<IActionResult> DownloadPath(string bucket, string objectKey, CancellationToken ct)
    {
        if (string.Equals(objectKey, "url", StringComparison.OrdinalIgnoreCase) || objectKey.EndsWith("/url", StringComparison.OrdinalIgnoreCase))
        {
            var key = objectKey.EndsWith("/url", StringComparison.OrdinalIgnoreCase) ? objectKey[..^4] : objectKey;
            var url = await _store.GetPresignedUrlAsync(bucket, key.Trim('/'));
            return Ok(new { url });
        }
        var stream = await _store.DownloadAsync(bucket, objectKey, ct);
        return File(stream, "application/octet-stream", Path.GetFileName(objectKey));
    }

    [HttpDelete("{bucket}/{*objectKey}")]
    public async Task<IActionResult> DeletePath(string bucket, string objectKey, CancellationToken ct)
    {
        await _store.DeleteAsync(bucket, objectKey, ct);
        return NoContent();
    }

    private static string MapBucket(string? reportType) => reportType?.ToLowerInvariant() switch
    {
        "security" => "security-reports",
        "k6" => "k6-reports",
        _ => "quality-reports"
    };
}
