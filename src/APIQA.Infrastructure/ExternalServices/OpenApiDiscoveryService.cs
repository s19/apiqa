using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Domain.Exceptions;

namespace APIQA.Infrastructure.ExternalServices;

public class OpenApiDiscoveryService : IOpenApiDiscovery
{
    private static readonly string[] Methods = ["get", "put", "post", "delete", "patch", "head", "options"];
    private readonly IHttpClientFactory _http;

    public OpenApiDiscoveryService(IHttpClientFactory http) => _http = http;

    public async Task<DiscoveredSpec> DiscoverAsync(string openApiUrl, string? username, string? password, string? baseUrl, CancellationToken ct = default, string? bearerToken = null)
    {
        var client = _http.CreateClient("probe");
        ApplyAuth(client, username, password, bearerToken);
        HttpResponseMessage resp;
        try
        {
            resp = await client.GetAsync(openApiUrl, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new DomainException(
                $"OpenAPI недоступен: {openApiUrl}",
                TargetResponseLog.Format("GET", openApiUrl, ex.Message, null));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new DomainException(
                $"OpenAPI не отвечает: {openApiUrl}",
                TargetResponseLog.Format("GET", openApiUrl, "таймаут 20 с", null));
        }

        string text;
        using (resp)
        {
            if (!resp.IsSuccessStatusCode)
            {
                var log = await TargetResponseLog.ReadAsync(resp, "GET", openApiUrl, ct);
                throw new DomainException($"OpenAPI недоступен: {(int)resp.StatusCode} {openApiUrl}", log);
            }
            text = await resp.Content.ReadAsStringAsync(ct);
        }
        if (string.IsNullOrWhiteSpace(text))
            throw new DomainException("OpenAPI-ответ пуст");
        if (text.TrimStart().StartsWith("---") || Regex.IsMatch(text, @"^\s*\w+:", RegexOptions.Multiline) && !text.TrimStart().StartsWith('{'))
            throw new DomainException("Нужна OpenAPI в JSON (yaml не разбирается). Укажите swagger.json / openapi.json");

        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        var warnings = new List<string>();
        var server = ResolveServer(root, openApiUrl, baseUrl, warnings);
        if (!root.TryGetProperty("paths", out var paths) || paths.ValueKind != JsonValueKind.Object)
            throw new DomainException("В OpenAPI нет paths");

        var ops = new List<DiscoveredOperation>();
        foreach (var path in paths.EnumerateObject())
        {
            if (path.Value.ValueKind != JsonValueKind.Object) continue;
            foreach (var m in Methods)
            {
                if (!path.Value.TryGetProperty(m, out var op) || op.ValueKind != JsonValueKind.Object) continue;
                var summary = Str(op, "summary") ?? Str(op, "operationId") ?? $"{m.ToUpperInvariant()} {path.Name}";
                var desc = Str(op, "description") ?? "";
                var url = Combine(server, ExpandPath(path.Name));
                var responses = op.TryGetProperty("responses", out var rs) ? rs : default;
                var documented = !string.IsNullOrWhiteSpace(Str(op, "summary")) &&
                                 !string.IsNullOrWhiteSpace(Str(op, "description")) &&
                                 responses.ValueKind == JsonValueKind.Object;
                var has2xx = HasCode(responses, c => c.StartsWith('2') || c == "default");
                var hasErr = HasCode(responses, c => c.StartsWith('4') || c.StartsWith('5') || c == "default");
                ops.Add(new DiscoveredOperation(summary.Trim(), m.ToUpperInvariant(), url, desc, documented, has2xx, hasErr, RequiresSecurity(root, op)));
            }
        }

        if (ops.Count == 0)
            throw new DomainException("В OpenAPI нет операций");

        var n = ops.Count;
        var docIn = new DocIn(
            Math.Round(ops.Count(o => o.Documented) / (double)n, 4),
            Math.Round(ops.Count(o => o.Has2xxSchema) / (double)n, 4),
            Math.Round(ops.Count(o => o.HasErrorResponses) / (double)n, 4),
            null,
            null);
        return new DiscoveredSpec(ops.Take(80).ToList(), docIn, warnings);
    }

    private static string ResolveServer(JsonElement root, string openApiUrl, string? baseUrl, List<string> warnings)
    {
        if (!string.IsNullOrWhiteSpace(baseUrl)) return baseUrl.TrimEnd('/');
        if (root.TryGetProperty("servers", out var servers) && servers.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in servers.EnumerateArray())
            {
                var u = Str(s, "url");
                if (string.IsNullOrWhiteSpace(u)) continue;
                if (u.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return u.TrimEnd('/');
                if (Uri.TryCreate(new Uri(openApiUrl), u, out var abs)) return abs.ToString().TrimEnd('/');
            }
        }
        var host = Str(root, "host");
        var scheme = root.TryGetProperty("schemes", out var schemes) && schemes.ValueKind == JsonValueKind.Array
            ? schemes.EnumerateArray().FirstOrDefault().GetString() ?? "https"
            : "https";
        var basePath = Str(root, "basePath") ?? "";
        if (!string.IsNullOrWhiteSpace(host))
            return $"{scheme}://{host}{basePath}".TrimEnd('/');
        warnings.Add("baseUrl OpenAPI не задан — взят origin спецификации");
        var origin = new Uri(openApiUrl);
        return $"{origin.Scheme}://{origin.Authority}";
    }

    private static bool RequiresSecurity(JsonElement root, JsonElement op)
    {
        if (op.TryGetProperty("security", out var own))
            return own.ValueKind == JsonValueKind.Array && own.GetArrayLength() > 0;
        return root.TryGetProperty("security", out var inherited)
            && inherited.ValueKind == JsonValueKind.Array
            && inherited.GetArrayLength() > 0;
    }

    private static bool HasCode(JsonElement responses, Func<string, bool> pred)
    {
        if (responses.ValueKind != JsonValueKind.Object) return false;
        return responses.EnumerateObject().Any(p => pred(p.Name));
    }

    private static string ExpandPath(string path) =>
        Regex.Replace(path, @"\{[^}]+\}", "1");

    private static string Combine(string server, string path) =>
        $"{server.TrimEnd('/')}/{path.TrimStart('/')}";

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    internal static void ApplyAuth(HttpClient client, string? username, string? password, string? bearer = null)
    {
        client.DefaultRequestHeaders.Authorization = null;
        if (!string.IsNullOrWhiteSpace(bearer))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? bearer["Bearer ".Length..].Trim() : bearer);
            return;
        }
        if (string.IsNullOrWhiteSpace(username)) return;
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password ?? ""}"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
    }
}

public class EndpointProbeService : IEndpointProbe
{
    private readonly IHttpClientFactory _http;
    public EndpointProbeService(IHttpClientFactory http) => _http = http;

    public async Task<ProbeSample> ProbeAsync(
        string method, string url, string? username, string? password, CancellationToken ct = default,
        string? bearerToken = null, IReadOnlyDictionary<string, string>? headers = null, bool captureBody = false)
    {
        var client = _http.CreateClient("probe");
        OpenApiDiscoveryService.ApplyAuth(client, username, password, bearerToken);
        var (sample, _) = await SendOnceAsync(client, method, url, ct, headers, captureBody);
        return sample;
    }

    public async Task<LatencyReading> MeasureLatencyAsync(string method, string url, string? username, string? password, int samples, CancellationToken ct = default, string? bearerToken = null)
    {
        samples = Math.Clamp(samples, 5, 40);
        var client = _http.CreateClient("probe");
        OpenApiDiscoveryService.ApplyAuth(client, username, password, bearerToken);
        await SendOnceAsync(client, method, url, ct);

        var totals = new List<double>(samples);
        var ttfbs = new List<double>(samples);
        ProbeSample? sample = null;
        for (var i = 0; i < samples; i++)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                var (reading, ttfb) = await SendOnceAsync(client, method, url, ct);
                totals.Add(Math.Max(reading.DurationMs, 1));
                ttfbs.Add(Math.Max(ttfb, 1));
                if (sample is null || reading.Success) sample = reading;
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        if (totals.Count == 0)
            throw new OperationCanceledException(ct);
        sample ??= new ProbeSample(0, totals[^1], false, null, "нет ответа");
        return new LatencyReading(Percentile(totals, 0.50), Percentile(totals, 0.95), Percentile(ttfbs, 0.50), sample);
    }

    public async Task<double> MeasureRpsAsync(string method, string url, string? username, string? password, int requests, int concurrency, CancellationToken ct = default, string? bearerToken = null)
    {
        requests = Math.Clamp(requests, 8, 200);
        concurrency = Math.Clamp(concurrency, 1, Math.Min(32, requests));
        var client = _http.CreateClient("probe");
        OpenApiDiscoveryService.ApplyAuth(client, username, password, bearerToken);
        var completed = 0;
        var next = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var workers = Enumerable.Range(0, concurrency).Select(async _ =>
        {
            while (true)
            {
                var index = Interlocked.Increment(ref next);
                if (index > requests || ct.IsCancellationRequested) return;
                try
                {
                    await SendOnceAsync(client, method, url, ct);
                    Interlocked.Increment(ref completed);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        });
        try
        {
            await Task.WhenAll(workers);
        }
        catch (OperationCanceledException) when (completed > 0)
        {
        }
        sw.Stop();
        if (completed == 0)
            throw new OperationCanceledException(ct);
        return Math.Round(completed / Math.Max(sw.Elapsed.TotalSeconds, 0.001), 2);
    }

    private static async Task<(ProbeSample Sample, double TtfbMs)> SendOnceAsync(
        HttpClient client, string method, string url, CancellationToken ct,
        IReadOnlyDictionary<string, string>? headers = null, bool captureBody = false)
    {
        var safe = method.ToUpperInvariant() is "GET" or "HEAD" or "OPTIONS" or "POST" ? method.ToUpperInvariant() : "GET";
        using var req = new HttpRequestMessage(new HttpMethod(safe), url);
        if (headers is not null)
        {
            foreach (var header in headers)
            {
                if (!req.Headers.TryAddWithoutValidation(header.Key, header.Value))
                    req.Content?.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }
        if (safe == "POST")
            req.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            var ttfb = sw.Elapsed.TotalMilliseconds;
            string? body = null;
            if (captureBody)
            {
                var raw = await resp.Content.ReadAsStringAsync(ct);
                body = raw.Length > 8000 ? raw[..8000] : raw;
            }
            else
                await resp.Content.CopyToAsync(Stream.Null, ct);
            sw.Stop();
            return (new ProbeSample((int)resp.StatusCode, sw.Elapsed.TotalMilliseconds, resp.IsSuccessStatusCode,
                resp.Content.Headers.ContentType?.MediaType, null, body), ttfb);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            var ms = sw.Elapsed.TotalMilliseconds;
            return (new ProbeSample(0, ms, false, null, ex.Message), ms);
        }
    }

    private static double Percentile(IReadOnlyList<double> values, double p)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        var index = (int)Math.Ceiling(p * sorted.Length) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }
}
