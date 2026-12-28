using System.Text.Json;
using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Application.Services;
using APIQA.Domain.Entities;
using APIQA.Domain.Exceptions;
using static APIQA.Application.Services.QualityScoreService;

namespace APIQA.Application.UseCases;

public class AssessApiQualityUseCase
{
    private readonly IApiEndpointRepository _endpoints;
    private readonly IProjectRepository _projects;
    private readonly IQualityResultRepository _results;
    private readonly ISecurityScanRepository _scans;
    private readonly IQualityScoreService _score;
    private readonly ISecurityScanner _scanner;
    private readonly IUnitOfWork _uow;

    public AssessApiQualityUseCase(
        IApiEndpointRepository endpoints,
        IProjectRepository projects,
        IQualityResultRepository results,
        ISecurityScanRepository scans,
        IQualityScoreService score,
        ISecurityScanner scanner,
        IUnitOfWork uow)
    {
        _endpoints = endpoints;
        _projects = projects;
        _results = results;
        _scans = scans;
        _score = score;
        _scanner = scanner;
        _uow = uow;
    }

    public async Task<QualityResultDto> ExecuteAsync(
        Guid endpointId, AssessmentOptionsRequest? opt, CancellationToken ct = default)
    {
        opt ??= new AssessmentOptionsRequest();
        var ep = await _endpoints.GetByIdAsync(endpointId, ct)
                 ?? throw new DomainException("endpoint не найден");
        var project = await _projects.GetByIdAsync(ep.ProjectId, ct);
        var cfg = project?.GateConfig;
        var m = opt.Metrics ?? new AssessmentMetrics(null, null, null, null, null, null, null, null);

        SecurityScanResult? scan = null;
        var errors = new List<string>();
        var sec = m.Sec;
        var hasCounts = sec is { CountHigh: not null, CountMedium: not null, CountLow: not null, CountInfo: not null };
        if (!hasCounts)
        {
            if (opt.IncludeSecurityScan)
            {
                scan = await _scanner.RunScanAsync($"{ep.ProjectId}-{ep.Id}", ep.Url, ct);
                scan.ApiEndpointId = ep.Id;
                await _scans.AddAsync(scan, ct);
            }
            else
                scan = await _scans.GetLatestAsync(endpointId, ct);

            if (scan is null)
                errors.Add("sec: нет данных безопасности — передайте metrics.sec.countHigh/Medium/Low/Info, includeSecurityScan=true или предварительно выполните POST /api/security/scan/{endpointId}");
        }

        errors.AddRange(MetricsValidator.Check(m.Perf, "perf"));
        errors.AddRange(MetricsValidator.Check(m.Rel, "rel"));
        errors.AddRange(MetricsValidator.Check(m.Scal, "scal"));
        errors.AddRange(MetricsValidator.Check(m.Func, "func"));
        errors.AddRange(MetricsValidator.Check(m.Comp, "comp"));
        errors.AddRange(MetricsValidator.Check(m.Doc, "doc"));
        errors.AddRange(MetricsValidator.Check(m.Port, "port"));
        if (hasCounts)
            errors.AddRange(MetricsValidator.Check(new { sec!.CountHigh, sec.CountMedium, sec.CountLow, sec.CountInfo }, "sec"));
        if (errors.Count > 0)
            throw new ValidationException(errors);

        var p = m.Perf!; var r = m.Rel!; var s = m.Scal!; var f = m.Func!; var c = m.Comp!; var d = m.Doc!; var pt = m.Port!;
        var secretCount = sec?.HardcodedSecretsCount ?? pt.HardcodedSecretsCount;
        var secretFiles = sec?.TotalChecks ?? pt.TotalChecks;
        var secM = hasCounts
            ? new SecMetrics(sec!.CountHigh!.Value, sec.CountMedium!.Value, sec.CountLow!.Value, sec.CountInfo!.Value,
                             sec.AuthEnforcementFailed, sec.TlsDisabled, sec.SensitiveDataExposed, secretCount, secretFiles, sec.AuthDeclared,
                             sec.SecretsCheckFailed, sec.ZapFailed)
            : new SecMetrics(scan!.HighRiskCount, scan.MediumRiskCount, scan.LowRiskCount, scan.InformationalCount,
                             sec?.AuthEnforcementFailed, sec?.TlsDisabled, sec?.SensitiveDataExposed, secretCount, secretFiles, sec?.AuthDeclared,
                             sec?.SecretsCheckFailed, sec?.ZapFailed);

        var breakdown = _score.Compute(
            BuildPerfMetrics(p.ErrorRate, p.P95Ms, p.P50Ms, p.ActualRps, p.TtfbMs, cfg, p.P99Ms),
            new RelMetrics(r.Availability, r.ErrorRate, r.FaultTolerance, r.DataIntegrity, r.MttrMinutes, r.RunReliability),
            new ScalMetrics(s.ThroughputScaling, s.LatencyDegradation, s.CpuUsage, s.MemoryUsage),
            new FuncMetrics(f.Completeness, f.Correctness, f.ContractConformance, f.HttpCompliance, f.Idempotency),
            secM,
            new CompMetrics(c.Interoperability, c.BackwardCompatibility, c.OpenApiCompliance, c.ContentNegotiation),
            new DocMetrics(d.OpenApiCoverage, d.SchemaCompleteness, d.ErrorCodesCoverage, d.ChangelogPresence, d.ReadmePresence),
            new PortMetrics(pt.Adaptability, pt.Installability, pt.Replaceability),
            cfg);

        var details = new Dictionary<string, double>();
        void Put(string key, double? value)
        {
            if (value is double number) details[key] = number;
        }
        Put("p50Ms", p.P50Ms);
        Put("p95Ms", p.P95Ms);
        Put("p99Ms", p.P99Ms);
        Put("rps", p.ActualRps);
        Put("errorRate", p.ErrorRate);
        Put("availability", r.Availability);
        Put("runReliability", r.RunReliability);
        Put("ttfbMs", p.TtfbMs);
        var secIn = new SecIn(secM.CountHigh, secM.CountMedium, secM.CountLow, secM.CountInfo,
            secM.AuthEnforcementFailed, secM.TlsDisabled, secM.SensitiveDataExposed,
            secM.HardcodedSecretsCount, secM.TotalChecks, secM.AuthDeclared,
            secM.SecretsCheckFailed, secM.ZapFailed);
        var portStored = pt with { HardcodedSecretsCount = null, TotalChecks = null };
        var snapshot = new QualityMetricsSnapshot
        {
            Details = details,
            Metrics = new AssessmentMetrics(p, r, s, f, secIn, c, d, portStored),
            Warnings = (opt.Warnings?.ToList() ?? [])
                .Concat(breakdown.Unmeasured.Select(group => group + ": не измерено"))
                .Distinct()
                .ToList(),
            Extras = opt.Extras.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? null
                : JsonSerializer.Deserialize<object>(opt.Extras.GetRawText(), JsonOpts)
        };

        var entity = new QualityResult
        {
            ApiEndpointId = ep.Id,
            Timestamp = DateTime.UtcNow,
            OverallScore = (decimal)breakdown.Overall,
            PerformanceScore = (decimal)breakdown.Performance,
            ReliabilityScore = (decimal)breakdown.Reliability,
            ScalabilityScore = (decimal)breakdown.Scalability,
            FunctionalityScore = (decimal)breakdown.Functionality,
            SecurityScore = (decimal)breakdown.Security,
            CompatibilityScore = (decimal)breakdown.Compatibility,
            DocumentationScore = (decimal)breakdown.Documentation,
            PortabilityScore = (decimal)breakdown.Portability,
            Status = breakdown.Status,
            Metrics = JsonSerializer.Serialize(snapshot, JsonOpts),
            Notes = opt.IncludePerformanceTest
                ? "includePerformanceTest: нагрузочный тест выполняется в CI (k6), backend использует переданные metrics."
                : null
        };
        await _results.AddAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);
        return Map(entity, ep.ProjectId, snapshot);
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static QualityResultDto Map(QualityResult r, Guid projectId, QualityMetricsSnapshot? snapshot = null)
    {
        snapshot ??= ParseSnapshot(r.Metrics);
        return new QualityResultDto(
            r.Id, r.ApiEndpointId, projectId, r.OverallScore, r.Status.ToString(),
            new SubScores(
                (double)r.PerformanceScore, (double)r.ReliabilityScore, (double)r.ScalabilityScore,
                (double)r.FunctionalityScore, (double)r.SecurityScore, (double)r.CompatibilityScore,
                (double)r.DocumentationScore, (double)r.PortabilityScore),
            snapshot.Details, snapshot.Metrics, snapshot.Warnings, snapshot.Extras, r.Notes, r.Timestamp);
    }

    private static QualityMetricsSnapshot ParseSnapshot(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new QualityMetricsSnapshot();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                (root.TryGetProperty("metrics", out _) || root.TryGetProperty("details", out _)))
                return JsonSerializer.Deserialize<QualityMetricsSnapshot>(json, JsonOpts) ?? new();
            return new QualityMetricsSnapshot
            {
                Details = JsonSerializer.Deserialize<Dictionary<string, double>>(json, JsonOpts) ?? new()
            };
        }
        catch (JsonException)
        {
            return new QualityMetricsSnapshot();
        }
    }
}
