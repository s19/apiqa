using System.Text;
using System.Text.Json;
using APIQA.Application.Interfaces;
using APIQA.Domain.Exceptions;
using Microsoft.Extensions.Configuration;

namespace APIQA.Infrastructure.ExternalServices;

public class GrafanaK6Service : ILoadTester
{
    private readonly HttpClient _http;
    private readonly string _base;

    public GrafanaK6Service(IHttpClientFactory factory, IConfiguration cfg)
    {
        _http = factory.CreateClient("k6");
        _base = (cfg["K6:BaseUrl"] ?? "http://k6:6565").TrimEnd('/');
    }

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"{_base}/health", ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<K6Perf> MeasureAsync(
        string method, string url, string? authorization,
        int latencySamples, int iterations, int vus,
        CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new
        {
            url,
            method,
            authorization,
            latencySamples,
            iterations,
            vus
        });
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync($"{_base}/run", content, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new DomainException($"k6 недоступен: {(int)resp.StatusCode} {Trim(text)}");
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        return new K6Perf(
            Num(root, "p50Ms"),
            Num(root, "p95Ms"),
            Num(root, "ttfbMs"),
            Num(root, "rps"),
            Num(root, "errorRate"),
            new K6Func(
                FuncNum(root, "completeness"),
                FuncNum(root, "correctness"),
                FuncNum(root, "contractConformance"),
                FuncNum(root, "httpCompliance"),
                FuncNum(root, "idempotency")),
            Optional(root, "p99Ms"),
            Stages(root));
    }

    private static K6Stages? Stages(JsonElement root)
    {
        if (!root.TryGetProperty("stages", out var stages) || stages.ValueKind != JsonValueKind.Object)
            return null;
        var low = Stage(stages, "low");
        var mid = Stage(stages, "mid");
        var high = Stage(stages, "high");
        return low is null || mid is null || high is null ? null : new K6Stages(low, mid, high);
    }

    private static K6Stage? Stage(JsonElement stages, string name)
    {
        if (!stages.TryGetProperty(name, out var stage) || stage.ValueKind != JsonValueKind.Object)
            return null;
        if (!stage.TryGetProperty("rps", out var rps) || !rps.TryGetDouble(out var rpsValue))
            return null;
        if (!stage.TryGetProperty("p95Ms", out var p95) || !p95.TryGetDouble(out var p95Value))
            return null;
        var vus = stage.TryGetProperty("vus", out var vu) && vu.TryGetInt32(out var vuValue) ? vuValue : 0;
        return new K6Stage(Math.Max(rpsValue, 0), Math.Max(p95Value, 0), vus);
    }

    private static double? Optional(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null && value.TryGetDouble(out var number)
            ? Math.Max(number, 0)
            : null;

    private static double? FuncNum(JsonElement root, string name)
    {
        if (!root.TryGetProperty("func", out var func) || func.ValueKind != JsonValueKind.Object)
            return null;
        if (!func.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        return value.TryGetDouble(out var number) ? Math.Clamp(number, 0, 1) : null;
    }

    private static double Num(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.TryGetDouble(out var number)
            ? Math.Max(number, 0)
            : 0;

    private static string Trim(string text) =>
        text.Length <= 300 ? text : text[..300];
}
