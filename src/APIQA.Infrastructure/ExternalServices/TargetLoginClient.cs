using System.Text;
using System.Text.Json;
using APIQA.Application.Interfaces;
using APIQA.Domain.Exceptions;

namespace APIQA.Infrastructure.ExternalServices;

public class TargetLoginClient : ITargetLoginClient
{
    private readonly IHttpClientFactory _http;
    public TargetLoginClient(IHttpClientFactory http) => _http = http;

    public async Task<string?> LoginAsync(
        string loginUrl, string username, string password,
        string usernameField, string passwordField, string tokenField,
        CancellationToken ct = default)
    {
        var client = _http.CreateClient("probe");
        var body = new Dictionary<string, string>
        {
            [usernameField] = username,
            [passwordField] = password
        };
        var json = JsonSerializer.Serialize(body);
        HttpResponseMessage resp;
        try
        {
            resp = await client.PostAsync(loginUrl, new StringContent(json, Encoding.UTF8, "application/json"), ct);
        }
        catch (HttpRequestException ex)
        {
            throw new PipelineException(
                $"целевой API недоступен: {loginUrl}",
                422, "ERROR",
                TargetResponseLog.Format("POST", loginUrl, ex.Message, null));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new PipelineException(
                $"целевой API не отвечает: {loginUrl}",
                422, "ERROR",
                TargetResponseLog.Format("POST", loginUrl, "таймаут 20 с", null));
        }

        using (resp)
        {
            if (!resp.IsSuccessStatusCode)
            {
                var log = await TargetResponseLog.ReadAsync(resp, "POST", loginUrl, ct);
                throw new PipelineException($"логин целевого API вернул {(int)resp.StatusCode}", 422, "ERROR", log);
            }
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return FindToken(doc.RootElement, tokenField);
        }
    }

    private static string? FindToken(JsonElement el, string field)
    {
        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in el.EnumerateObject())
            {
                if (string.Equals(p.Name, field, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                    return p.Value.GetString();
                var nested = FindToken(p.Value, field);
                if (!string.IsNullOrEmpty(nested)) return nested;
            }
        }
        return null;
    }
}
