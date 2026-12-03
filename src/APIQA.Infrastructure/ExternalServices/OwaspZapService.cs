using System.Text.Json;
using APIQA.Application.Interfaces;
using APIQA.Application.Services;
using APIQA.Domain.Entities;
using APIQA.Domain.Enums;
using APIQA.Domain.Exceptions;
using APIQA.Domain.ValueObjects;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace APIQA.Infrastructure.ExternalServices;

/// <summary>OWASP ZAP REST API: spider → active scan → alerts (ТЗ §8.1).</summary>
public class OwaspZapService : ISecurityScanner
{
    private readonly HttpClient _http;
    private readonly ILogger<OwaspZapService> _log;
    private readonly SecurityScoreCalculator _calculator;
    private readonly IReportStorageService _reports;
    private readonly string _zapBase;

    public OwaspZapService(
        IHttpClientFactory factory,
        IConfiguration cfg,
        ILogger<OwaspZapService> log,
        SecurityScoreCalculator calculator,
        IReportStorageService reports)
    {
        _http = factory.CreateClient("zap");
        _log = log;
        _calculator = calculator;
        _reports = reports;
        _zapBase = cfg["Zap:BaseUrl"] ?? "http://localhost:8090";
    }

    public async Task<SecurityScanResult> RunScanAsync(string apiName, string targetUrl, CancellationToken ct = default)
    {
        var started = DateTime.UtcNow;
        try
        {
            _log.LogInformation("[ZAP] scan {Api} → {Url}", apiName, targetUrl);
            var version = await ZapGetValueAsync("/JSON/core/view/version/", "version", ct);
            await RunSpiderAsync(targetUrl, ct);
            await RunActiveScanAsync(targetUrl, ct);
            var alerts = await GetAlertsAsync(targetUrl, ct);

            var result = new SecurityScanResult
            {
                ScanDate = started,
                ZapVersion = version,
                Alerts = alerts,
                HighRiskCount = alerts.Count(a => a.RiskLevel == RiskLevel.High),
                MediumRiskCount = alerts.Count(a => a.RiskLevel == RiskLevel.Medium),
                LowRiskCount = alerts.Count(a => a.RiskLevel == RiskLevel.Low),
                InformationalCount = alerts.Count(a => a.RiskLevel == RiskLevel.Informational),
                SecurityScore = (decimal)_calculator.Calculate(alerts),
                ScanDurationMs = (long)(DateTime.UtcNow - started).TotalMilliseconds
            };

            try
            {
                var html = await _http.GetStringAsync($"{_zapBase}/OTHER/core/other/htmlreport/", ct);
                var key = $"projects/{apiName}/{started:yyyy-MM-dd}_{apiName}_zap.html";
                result.ReportObjectKey = await _reports.UploadHtmlAsync("security-reports", key, html, ct);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "[ZAP] не удалось сохранить HTML-отчёт в MinIO");
            }

            return result;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "[ZAP] scan failed for {Api}", apiName);
            throw new DomainException("ZAP-сканирование не удалось (проверьте Zap:BaseUrl / Zap:ApiKey)");
        }
    }

    private async Task RunSpiderAsync(string targetUrl, CancellationToken ct)
    {
        var scanId = await ZapGetValueAsync(
            $"/JSON/spider/action/scan/?url={Uri.EscapeDataString(targetUrl)}&maxChildren=10", "scan", ct);
        var deadline = DateTime.UtcNow.AddMinutes(5);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(3000, ct);
            if (await ZapGetValueAsync($"/JSON/spider/view/status/?scanId={scanId}", "status", ct) == "100")
                break;
        }
    }

    private async Task RunActiveScanAsync(string targetUrl, CancellationToken ct)
    {
        var scanId = await ZapGetValueAsync(
            $"/JSON/ascan/action/scan/?url={Uri.EscapeDataString(targetUrl)}&recurse=true", "scan", ct);
        var deadline = DateTime.UtcNow.AddMinutes(15);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(5000, ct);
            if (await ZapGetValueAsync($"/JSON/ascan/view/status/?scanId={scanId}", "status", ct) == "100")
                break;
        }
    }

    private async Task<List<ZapAlert>> GetAlertsAsync(string baseUrl, CancellationToken ct)
    {
        var json = await _http.GetStringAsync(
            $"{_zapBase}/JSON/alert/view/alerts/?baseurl={Uri.EscapeDataString(baseUrl)}", ct);
        using var doc = JsonDocument.Parse(json);
        var alerts = new List<ZapAlert>();
        if (!doc.RootElement.TryGetProperty("alerts", out var arr))
            return alerts;

        foreach (var elem in arr.EnumerateArray())
        {
            var confCode = LevelCode(elem, "confidence");
            if (confCode == 0) continue;
            var riskCode = LevelCode(elem, "riskcode", "risk");
            alerts.Add(new ZapAlert
            {
                AlertId = Str(elem, "id"),
                Name = Str(elem, "name"),
                Url = Str(elem, "url"),
                RiskLevel = (RiskLevel)Math.Clamp(riskCode, 0, 3),
                Confidence = confCode <= 1 ? ConfidenceLevel.Low : confCode == 2 ? ConfidenceLevel.Medium : ConfidenceLevel.High,
                Description = Str(elem, "description"),
                Solution = Str(elem, "solution"),
                Reference = Str(elem, "reference"),
                CweId = ParseInt(Str(elem, "cweid")),
                WascId = ParseInt(Str(elem, "wascid"))
            });
        }
        return alerts;
    }

    private async Task<string> ZapGetValueAsync(string relPath, string property, CancellationToken ct)
    {
        var json = await _http.GetStringAsync($"{_zapBase}{relPath}", ct);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty(property, out var v) ? v.GetString() ?? "0" : "0";
        return Str(doc.RootElement, property, "0");

    private static string Str(JsonElement el, string prop, string def = "") =>
    private static string Str(JsonElement el, string prop, string def = "")
    {
        if (!el.TryGetProperty(prop, out var v)) return def;
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString() ?? def,
            JsonValueKind.Number => v.GetRawText(),
            _ => def
        };
    }

    private static int LevelCode(JsonElement el, string prop, string? nameProp = null)
    {
        var raw = Str(el, prop);
        if (string.IsNullOrWhiteSpace(raw) && nameProp is not null)
            raw = Str(el, nameProp);
        if (int.TryParse(raw, out var number)) return number;
        return raw.Trim().ToLowerInvariant() switch
        {
            "false positive" => 0,
            "informational" or "info" => 0,
            "low" => 1,
            "medium" => 2,
            "high" => 3,
            "confirmed" => 4,
            _ => 0
        };
    }
    private static int? ParseInt(string s) => int.TryParse(s, out var n) && n > 0 ? n : null;
}
