using System.Net.Http.Json;
using System.Text;
using APIQA.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace APIQA.Infrastructure.ExternalServices;

public class FileServiceReportStorage : IReportStorageService
{
    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _cfg;
    private readonly ILogger<FileServiceReportStorage> _log;

    public FileServiceReportStorage(
        IHttpClientFactory http, IConfiguration cfg, ILogger<FileServiceReportStorage> log)
    {
        _http = http;
        _cfg = cfg;
        _log = log;
    }

    public async Task<string?> UploadHtmlAsync(string bucket, string objectKey, string html, CancellationToken ct = default)
    {
        var baseUrl = _cfg["FileService:BaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            return objectKey;

        try
        {
            var client = _http.CreateClient();
            using var content = new MultipartFormDataContent();
            content.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(html))
            {
                Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/html") }
            }, "file", Path.GetFileName(objectKey));
            content.Add(new StringContent(bucket), "bucket");
            content.Add(new StringContent(objectKey), "objectKey");
            content.Add(new StringContent("security"), "reportType");
            var resp = await client.PostAsync($"{baseUrl.TrimEnd('/')}/api/files/upload", content, ct);
            if (!resp.IsSuccessStatusCode)
            {
                _log.LogWarning("FileService upload {Status}", resp.StatusCode);
                return objectKey;
            }
            return objectKey;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "FileService unavailable, report key stored without upload");
            return objectKey;
        }
    }

    public async Task<string?> GetPresignedUrlAsync(string bucket, string objectKey, CancellationToken ct = default)
    {
        var baseUrl = _cfg["FileService:BaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(objectKey))
            return null;
        try
        {
            var client = _http.CreateClient();
            var url = $"{baseUrl.TrimEnd('/')}/api/files/url?bucket={Uri.EscapeDataString(bucket)}&objectKey={Uri.EscapeDataString(objectKey)}";
            var dto = await client.GetFromJsonAsync<UrlDto>(url, ct);
            return dto?.Url;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "presigned URL failed");
            return $"{baseUrl}/api/files/{bucket}/{objectKey}";
        }
    }

    private sealed record UrlDto(string Url);
}
