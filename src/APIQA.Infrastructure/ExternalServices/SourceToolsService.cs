using System.Net.Http.Json;
using System.Text.Json;
using APIQA.Application.Interfaces;
using APIQA.Domain.Exceptions;
using Microsoft.Extensions.Configuration;

namespace APIQA.Infrastructure.ExternalServices;

public class SourceToolsService : ISourceAnalyzer
{
    private readonly HttpClient _http;
    private readonly string _base;

    public SourceToolsService(IHttpClientFactory factory, IConfiguration cfg)
    {
        _http = factory.CreateClient("source-tools");
        _base = (cfg["SourceTools:BaseUrl"] ?? "http://source-tools:6570").TrimEnd('/');
    }

    public async Task<SourceToolsResult> AnalyzeAsync(string source, string? openApiUrl, string? username, string? password, CancellationToken ct = default, string? localSource = null)
    {
        using var resp = await _http.PostAsJsonAsync($"{_base}/analyze", new { source, openApiUrl, username, password, localSource }, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new DomainException(Error(text) ?? $"проверка исходников не выполнена: {(int)resp.StatusCode}");
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        var spectral = Child(root, "spectral");
        var diff = Child(root, "oasdiff");
        var semgrep = Child(root, "semgrep");
        var adaptability = Child(root, "adaptability");
        var warnings = new List<string>();
        if (root.TryGetProperty("warnings", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                var line = item.GetString();
                if (!string.IsNullOrWhiteSpace(line)) warnings.Add(line);
            }
        }
        return new SourceToolsResult(
            spectral is not null,
            Num(spectral, "compliance"),
            (int)Num(spectral, "errors"),
            (int)Num(spectral, "warnings"),
            diff is not null,
            Num(diff, "compatibility", 1),
            (int)Num(diff, "breaking"),
            Changes(diff),
            semgrep is not null,
            (int)Num(semgrep, "count"),
            Math.Max(1, (int)Num(semgrep, "files", 1)),
            Secrets(semgrep),
            Num(root, "changelog"),
            Num(root, "readme"),
            warnings,
            root.TryGetProperty("replaceability", out var replaceability) && replaceability.TryGetDouble(out _),
            Num(root, "replaceability"),
            root.TryGetProperty("installability", out var installability) && installability.TryGetDouble(out _),
            Num(root, "installability"),
            adaptability is not null,
            Num(adaptability, "score"),
            Images(adaptability),
            Flags(root, "replaceabilityChecks"),
            root.TryGetProperty("oasdiffFailed", out var oasdiffFailed) && oasdiffFailed.ValueKind == JsonValueKind.True);
    }

    private static JsonElement? Child(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined
            ? value
            : null;

    private static double Num(JsonElement? element, string name, double fallback = 0) =>
        element is JsonElement value && value.TryGetProperty(name, out var item) && item.TryGetDouble(out var number)
            ? number
            : fallback;

    private static double Num(JsonElement element, string name) =>
        element.TryGetProperty(name, out var item) && item.TryGetDouble(out var number) ? number : 0;

    private static IReadOnlyList<SourceChange> Changes(JsonElement? diff)
    {
        if (diff is not JsonElement value || !value.TryGetProperty("changes", out var list) || list.ValueKind != JsonValueKind.Array)
            return [];
        return list.EnumerateArray().Select(item => new SourceChange(Str(item, "method"), Str(item, "path"), Str(item, "text"))).ToList();
    }

    private static IReadOnlyList<SourceSecret> Secrets(JsonElement? semgrep)
    {
        if (semgrep is not JsonElement value || !value.TryGetProperty("findings", out var list) || list.ValueKind != JsonValueKind.Array)
            return [];
        return list.EnumerateArray().Select(item => new SourceSecret(
            Str(item, "file"),
            item.TryGetProperty("line", out var line) && line.TryGetInt32(out var number) ? number : null)).ToList();
    }

    private static IReadOnlyDictionary<string, bool>? Flags(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
            return null;
        var map = new Dictionary<string, bool>();
        foreach (var prop in value.EnumerateObject())
        {
            if (prop.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                map[prop.Name] = prop.Value.GetBoolean();
        }
        return map.Count == 0 ? null : map;
    }

    private static IReadOnlyList<ImagePin> Images(JsonElement? adaptability)
    {
        if (adaptability is not JsonElement value || !value.TryGetProperty("images", out var list) || list.ValueKind != JsonValueKind.Array)
            return [];
        return list.EnumerateArray().Select(item => new ImagePin(
            Str(item, "name"),
            item.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)).ToList();
    }

    private static string? Str(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? Error(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.TryGetProperty("error", out var error) ? error.GetString() : null;
        }
        catch
        {
            return null;
        }
    }
}
