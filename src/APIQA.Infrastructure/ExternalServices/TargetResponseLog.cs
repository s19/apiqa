namespace APIQA.Infrastructure.ExternalServices;

static class TargetResponseLog
{
    public static async Task<string> ReadAsync(HttpResponseMessage resp, string method, string url, CancellationToken ct)
    {
        string body;
        try
        {
            body = await resp.Content.ReadAsStringAsync(ct);
        }
        catch (Exception ex)
        {
            body = ex.Message;
        }
        return Format(method, url, $"HTTP {(int)resp.StatusCode}", body);
    }

    public static string Format(string method, string url, string status, string? body)
    {
        if (body is { Length: > 2000 })
            body = body[..2000] + "\n…";
        return string.IsNullOrWhiteSpace(body)
            ? $"{method} {url}\n{status}"
            : $"{method} {url}\n{status}\n{body}";
    }
}
