using System.Net.Http;
using System.Text.Json;
using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Application.Options;
using APIQA.Application.Services;
using APIQA.Domain.Entities;
using APIQA.Domain.Exceptions;
using static APIQA.Application.Services.QualityScoreService;

namespace APIQA.Application.UseCases;

public class EvaluateProjectUseCase
{
    private static readonly string[] SpecPaths =
        ["/swagger/v1/swagger.json", "/swagger.json", "/v3/api-docs", "/openapi.json"];
    private static readonly HashSet<string> UnsafeMethods = new(StringComparer.OrdinalIgnoreCase)
        { "POST", "PUT", "PATCH", "DELETE" };

    private readonly IProjectRepository _projects;
    private readonly IApiEndpointRepository _endpoints;
    private readonly IQualityResultRepository _results;
    private readonly IUnitOfWork _uow;
    private readonly IOpenApiDiscovery _discovery;
    private readonly IEndpointProbe _probe;
    private readonly AssessApiQualityUseCase _assess;
    private readonly CreateProjectUseCase _create;
    private readonly ITargetAuthRepository _targetAuth;
    private readonly ISecretProtector _secrets;
    private readonly ITargetLoginClient _login;
    private readonly ISecurityScanner _scanner;
    private readonly ISecurityScanRepository _scans;
    private readonly ILoadTester _k6;
    private readonly ISourceAnalyzer _sources;
    private readonly IResponseLogRepository _logs;
    private readonly IHostResourceProbe _hostProbe;
    private readonly AssessmentOptions _opt;

    public EvaluateProjectUseCase(
        IProjectRepository projects,
        IApiEndpointRepository endpoints,
        IQualityResultRepository results,
        IUnitOfWork uow,
        IOpenApiDiscovery discovery,
        IEndpointProbe probe,
        AssessApiQualityUseCase assess,
        CreateProjectUseCase create,
        ITargetAuthRepository targetAuth,
        ISecretProtector secrets,
        ITargetLoginClient login,
        ISecurityScanner scanner,
        ISecurityScanRepository scans,
        ILoadTester k6,
        ISourceAnalyzer sources,
        IResponseLogRepository logs,
        IHostResourceProbe hostProbe,
        AssessmentOptions opt)
    {
        _projects = projects;
        _endpoints = endpoints;
        _results = results;
        _uow = uow;
        _discovery = discovery;
        _probe = probe;
        _assess = assess;
        _create = create;
        _targetAuth = targetAuth;
        _secrets = secrets;
        _login = login;
        _scanner = scanner;
        _scans = scans;
        _k6 = k6;
        _sources = sources;
        _logs = logs;
        _hostProbe = hostProbe;
        _opt = opt;
    }

    public async Task<IReadOnlyList<DiscoveredOperationDto>> DiscoverAsync(Guid projectId, DiscoverApisRequest req, CancellationToken ct = default)
    {
        var project = await _projects.GetWithEndpointsAsync(projectId, ct)
                      ?? throw new DomainException("проект не найден");
        try
        {
            var creds = await ResolveCreds(projectId, req.TargetUsername, req.TargetPassword, null, null, ct);
            var spec = await LoadSpec(req.OpenApiUrl ?? project.OpenApiUrl, req.BaseUrl ?? project.BaseUrl, creds, ct);
            await UpsertEndpoints(project, spec.Operations, ct);
            return spec.Operations.Select(o => new DiscoveredOperationDto(o.Name, o.Method, o.Url, o.Description)).ToList();
        }
        catch (DomainException ex)
        {
            await _logs.AddAsync(new ResponseLog
            {
                ProjectId = projectId,
                Message = ex.Message,
                Body = string.IsNullOrWhiteSpace(ex.Log) ? null : ex.Log
            }, ct);
            await _uow.SaveChangesAsync(ct);
            throw;
        }
    }

    public async Task<EvaluateProjectResult> ExecuteAsync(EvaluateProjectRequest req, CancellationToken ct = default)
    {
        var warnings = new List<string>();
        var notMeasured = new List<string>();
        var project = await ResolveProject(req, ct);
        var creds = await ResolveCreds(project.Id, req.TargetUsername, req.TargetPassword, req.BearerToken, req.LoginPath, ct);
        DiscoveredSpec? spec = null;
        var openApi = First(req.OpenApiUrl, project.OpenApiUrl);
        var baseUrl = First(req.BaseUrl, project.BaseUrl);
        if (!string.IsNullOrWhiteSpace(openApi) || !string.IsNullOrWhiteSpace(baseUrl))
        {
            spec = await LoadSpec(openApi, baseUrl, creds, ct);
            warnings.AddRange(spec.Warnings);
            await UpsertEndpoints(project, spec.Operations, ct);
            project = await _projects.GetWithEndpointsAsync(project.Id, ct) ?? project;
        }

        var allActive = (project.ApiEndpoints ?? []).Where(e => e.IsActive).ToList();
        var candidates = req.AllowUnsafeMethods
            ? allActive
            : allActive.Where(e => !UnsafeMethods.Contains(e.Method)).ToList();
        var skipped = allActive.Count - candidates.Count;
        if (candidates.Count > _opt.MaxEndpointsPerRun)
        {
            warnings.Add($"ограничение MaxEndpointsPerRun={_opt.MaxEndpointsPerRun}");
            skipped += candidates.Count - _opt.MaxEndpointsPerRun;
            candidates = candidates.Take(_opt.MaxEndpointsPerRun).ToList();
        }
        var endpoints = candidates;
        if (endpoints.Count == 0)
            throw new ValidationException("нет API для проверки: укажите OpenAPI URL или добавьте эндпоинты");

        var hasProjectGate = project.GateConfig is not null;
        var activeGate = project.GateConfig ?? QualityGateConfig.UnsavedFor(project.Environment);
        var recommended = activeGate.PassThreshold;
        var sshSample = req.CpuUsage is null || req.MemoryUsage is null
            ? await ReadSshResourcesAsync(project, warnings, ct)
            : null;
        var cpu = req.CpuUsage ?? sshSample?.Cpu ?? _opt.AssumedCpuUsage;
        var mem = req.MemoryUsage ?? sshSample?.Memory ?? _opt.AssumedMemoryUsage;
        if (req.CpuUsage is null && sshSample is null) { warnings.Add("scal.cpuUsage: нет замера стенда"); notMeasured.Add("scal.cpuUsage"); }
        if (req.MemoryUsage is null && sshSample is null) { warnings.Add("scal.memoryUsage: нет замера стенда"); notMeasured.Add("scal.memoryUsage"); }
        notMeasured.AddRange(["port.adaptability", "port.installability", "doc.changelogPresence", "doc.readmePresence", "rel.mttr"]);

        SourceToolsResult? sourceTools = null;
        if (req.Metrics is null && !string.IsNullOrWhiteSpace(project.SourceLocation))
        {
            try
            {
                sourceTools = await _sources.AnalyzeAsync(project.SourceLocation, openApi, ct);
                warnings.AddRange(sourceTools.Warnings);
                notMeasured.Remove("doc.changelogPresence");
                notMeasured.Remove("doc.readmePresence");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                warnings.Add("исходники: " + ex.Message);
            }
        }

        SecIn? measuredSec = null;
        if (req.Metrics is null && req.IncludeSecurityScan)
        {
            var target = ScanTarget(baseUrl, endpoints);
            HostGuard.EnsureAllowed(target, _opt);
            var scan = await _scanner.RunScanAsync(project.Id.ToString(), target, ct);
            measuredSec = new SecIn(
                scan.HighRiskCount, scan.MediumRiskCount, scan.LowRiskCount, scan.InformationalCount,
                false, false, false);
            foreach (var ep in endpoints)
                await _scans.AddAsync(CopyScan(scan, ep.Id), ct);
            await _uow.SaveChangesAsync(ct);
            warnings.Add($"sec: ZAP {scan.ZapVersion}: high {scan.HighRiskCount}, medium {scan.MediumRiskCount}, low {scan.LowRiskCount}, info {scan.InformationalCount}");
        }
        else if (req.Metrics is null)
            warnings.Add("sec: ZAP не вызывался в этом прогоне — штрафы 0");

        QualityResultDto? last = null;
        var assessed = new List<ApiEndpoint>();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(15, _opt.MaxRunSeconds)));

        try
        {
            foreach (var ep in endpoints)
            {
                AssessmentOptionsRequest opt;
                if (req.Metrics is not null)
                {
                    opt = new AssessmentOptionsRequest(false, req.IncludeSecurityScan, Metrics: req.Metrics, Warnings: warnings);
                }
                else
                {
                    var perf = await _k6.MeasureAsync(
                        ep.Method, ep.Url, Authorization(creds),
                        _opt.LatencySamples, _opt.DefaultRequests, _opt.DefaultConcurrency, timeout.Token);
                    var sample = await _probe.ProbeAsync(ep.Method, ep.Url, creds.User, creds.Password, timeout.Token, creds.Bearer);
                    var bogus = await _probe.ProbeAsync("GET", ep.Url.TrimEnd('/') + "/__apiqa_missing", creds.User, creds.Password, timeout.Token, creds.Bearer);
                    opt = BuildFromProbe(new LatencyReading(perf.P50Ms, perf.P95Ms, perf.TtfbMs, sample), bogus, spec, warnings, cpu, mem, measuredSec, perf.Rps, perf.ErrorRate, sourceTools, perf.Func);
                }
                last = await _assess.ExecuteAsync(ep.Id, opt, timeout.Token);
                assessed.Add(ep);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && last is not null)
        {
            warnings.Add("замер k6 остановлен по лимиту времени, посчитаны уже опрошенные эндпоинты");
        }

        var scores = new List<double>();
        double sec = 100;
        double sumPerf = 0, sumRel = 0, sumScal = 0, sumFunc = 0, sumSec = 0, sumComp = 0, sumDoc = 0, sumPort = 0;
        foreach (var ep in assessed)
        {
            var latest = await _results.GetLatestAsync(ep.Id, ct);
            if (latest is null) continue;
            scores.Add((double)latest.OverallScore);
            sec = Math.Min(sec, (double)latest.SecurityScore);
            sumPerf += (double)latest.PerformanceScore;
            sumRel += (double)latest.ReliabilityScore;
            sumScal += (double)latest.ScalabilityScore;
            sumFunc += (double)latest.FunctionalityScore;
            sumSec += (double)latest.SecurityScore;
            sumComp += (double)latest.CompatibilityScore;
            sumDoc += (double)latest.DocumentationScore;
            sumPort += (double)latest.PortabilityScore;
        }

        var overall = scores.Count == 0 ? 0 : Math.Round(scores.Average(), 2);
        var n = scores.Count;
        SubScores? averaged = n == 0 ? null : new SubScores(
            Math.Round(sumPerf / n, 2), Math.Round(sumRel / n, 2), Math.Round(sumScal / n, 2), Math.Round(sumFunc / n, 2),
            Math.Round(sumSec / n, 2), Math.Round(sumComp / n, 2), Math.Round(sumDoc / n, 2), Math.Round(sumPort / n, 2));
        var gate = EvaluateGate(overall, sec, activeGate, req.FailOnWarn);
        return new EvaluateProjectResult(
            project.Id, overall, recommended, gate.Verdict, gate.Passed,
            assessed.Count, scores.Count, averaged, warnings.Distinct().ToList(),
            assessed.Select(e => new DiscoveredOperationDto(e.Name, e.Method, e.Url, e.Description)).ToList(),
            hasProjectGate ? "project" : "default",
            gate.GateReason, gate.BuildResult, gate.Status.ToString(),
            notMeasured.Distinct().ToList(), skipped);
    }

    private async Task<Project> ResolveProject(EvaluateProjectRequest req, CancellationToken ct)
    {
        if (req.ProjectId is Guid id)
            return await _projects.GetWithEndpointsAsync(id, ct) ?? throw new DomainException("проект не найден");

        var name = string.IsNullOrWhiteSpace(req.ProjectName)
            ? HostName(req.BaseUrl, req.OpenApiUrl)
            : req.ProjectName.Trim();
        var existing = await _projects.GetByNameAsync(name, ct);
        if (existing is not null)
            return await _projects.GetWithEndpointsAsync(existing.Id, ct) ?? existing;

        var created = await _create.ExecuteAsync(new CreateProjectRequest(
            name, req.BaseUrl ?? req.OpenApiUrl, "test", "pipeline", req.BaseUrl, req.OpenApiUrl, null), ct);
        return await _projects.GetWithEndpointsAsync(created.Id, ct)
               ?? throw new DomainException("не удалось создать проект");
    }

    private async Task<(string? User, string? Password, string? Bearer)> ResolveCreds(
        Guid projectId, string? user, string? pass, string? bearer, string? loginPath, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(bearer)) return (user, pass, bearer);

        var stored = await _targetAuth.GetByProjectAsync(projectId, ct);
        var token = stored is null ? null : _secrets.Unprotect(stored.StaticTokenProtected);
        var password = pass ?? (stored is null ? null : _secrets.Unprotect(stored.PasswordProtected));
        var username = user ?? stored?.Username;
        var path = First(loginPath, stored?.LoginPath);
        if (!string.IsNullOrWhiteSpace(token)) return (username, password, token);

        if (!string.IsNullOrWhiteSpace(path) && !string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password))
        {
            var project = await _projects.GetByIdAsync(projectId, ct);
            var root = First(project?.BaseUrl, null);
            var loginUrl = path.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? path
                : $"{(root ?? "").TrimEnd('/')}{path}";
            if (string.IsNullOrWhiteSpace(loginUrl))
                throw new PipelineException("не задан URL логина целевого API", 422, "ERROR");
            HostGuard.EnsureAllowed(loginUrl, _opt);
            token = await _login.LoginAsync(loginUrl, username, password,
                stored?.UsernameField ?? "username", stored?.PasswordField ?? "password",
                stored?.TokenField ?? "token", ct);
            if (string.IsNullOrWhiteSpace(token))
                throw new PipelineException("не удалось получить токен целевого API", 422, "ERROR");
            return (username, password, token);
        }

        return (username, password, bearer);
    }

    private async Task<DiscoveredSpec> LoadSpec(string? openApiUrl, string? baseUrl, (string? User, string? Password, string? Bearer) creds, CancellationToken ct)
    {
        var (explicitSpec, apiRoot) = ClassifySpecInputs(openApiUrl, baseUrl);
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitSpec))
            candidates.Add(explicitSpec);
        else if (!string.IsNullOrWhiteSpace(apiRoot))
            candidates.AddRange(SpecPaths.Select(p => $"{apiRoot.TrimEnd('/')}{p}"));

        DomainException? last = null;
        foreach (var url in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            HostGuard.EnsureAllowed(url, _opt);
            try
            {
                return await _discovery.DiscoverAsync(url, creds.User, creds.Password, apiRoot, ct, creds.Bearer);
            }
            catch (Exception ex) when (ex is DomainException or HttpRequestException)
            {
                last = ex as DomainException ?? new DomainException(ex.Message);
                if (!string.IsNullOrWhiteSpace(explicitSpec)) throw last;
            }
        }
        throw last ?? new ValidationException("укажите openApiUrl или baseUrl");
    }

    private static (string? ExplicitSpec, string? ApiRoot) ClassifySpecInputs(string? openApiUrl, string? baseUrl)
    {
        string? explicitSpec = null;
        string? apiRoot = null;
        string? relative = null;
        foreach (var raw in new[] { openApiUrl, baseUrl })
        {
            var value = string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
            if (value is null) continue;
            if (!value.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                relative ??= value;
                continue;
            }
            if (IsSpecDocument(value))
                explicitSpec ??= value;
            else
                apiRoot ??= value.TrimEnd('/');
        }
        if (explicitSpec is null && relative is not null && apiRoot is not null)
            explicitSpec = $"{apiRoot}/{relative.TrimStart('/')}";
        return (explicitSpec, apiRoot);
    }

    private static bool IsSpecDocument(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        var path = uri.AbsolutePath;
        return path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/api-docs", StringComparison.OrdinalIgnoreCase);
    }

    private async Task UpsertEndpoints(Project project, IReadOnlyList<DiscoveredOperation> ops, CancellationToken ct)
    {
        var existing = project.ApiEndpoints ?? [];
        foreach (var op in ops)
        {
            HostGuard.EnsureAllowed(op.Url, _opt);
            var found = existing.FirstOrDefault(e =>
                string.Equals(e.Method, op.Method, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Url, op.Url, StringComparison.OrdinalIgnoreCase));
            if (found is not null) continue;
            var ep = new ApiEndpoint
            {
                ProjectId = project.Id,
                Name = op.Name.Length > 200 ? op.Name[..200] : op.Name,
                Url = op.Url,
                Method = ApiEndpoint.NormalizeMethod(op.Method),
                Description = op.Description ?? "",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            await _endpoints.AddAsync(ep, ct);
        }
        await _uow.SaveChangesAsync(ct);
    }

    private static string ScanTarget(string? baseUrl, IReadOnlyList<ApiEndpoint> endpoints)
    {
        if (!string.IsNullOrWhiteSpace(baseUrl) &&
            Uri.TryCreate(baseUrl, UriKind.Absolute, out var root) &&
            (root.Scheme == Uri.UriSchemeHttp || root.Scheme == Uri.UriSchemeHttps))
        {
            if (IsSpecDocument(baseUrl))
                return $"{root.Scheme}://{root.Authority}";
            return baseUrl.TrimEnd('/');
        }
        var url = endpoints[0].Url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return $"{uri.Scheme}://{uri.Authority}";
        return url;
    }

    private static SecurityScanResult CopyScan(SecurityScanResult src, Guid endpointId) => new()
    {
        ApiEndpointId = endpointId,
        ScanDate = src.ScanDate,
        ZapVersion = src.ZapVersion,
        HighRiskCount = src.HighRiskCount,
        MediumRiskCount = src.MediumRiskCount,
        LowRiskCount = src.LowRiskCount,
        InformationalCount = src.InformationalCount,
        SecurityScore = src.SecurityScore,
        ScanDurationMs = src.ScanDurationMs,
        ReportObjectKey = src.ReportObjectKey,
        Alerts = src.Alerts.Select(a => new Domain.ValueObjects.ZapAlert
        {
            AlertId = a.AlertId,
            Name = a.Name,
            Url = a.Url,
            RiskLevel = a.RiskLevel,
            Confidence = a.Confidence,
            Description = a.Description,
            Solution = a.Solution,
            Reference = a.Reference,
            CweId = a.CweId,
            WascId = a.WascId
        }).ToList()
    };

    private static AssessmentOptionsRequest BuildFromProbe(
        LatencyReading latency, ProbeSample missing, DiscoveredSpec? spec, List<string> warnings, double cpu, double mem, SecIn? sec, double rps, double errorRate, SourceToolsResult? source, K6Func? func = null)
    {
        var sample = latency.Sample;
        var ok = sample.Success ? 1.0 : 0.0;
        var err = Math.Clamp(errorRate, 0, 1);
        var httpOk = missing.StatusCode is 404 or 405 or 401 or 403 ? 1.0 : 0.0;
        var json = string.Equals(sample.ContentType, "application/json", StringComparison.OrdinalIgnoreCase) ? 1.0 : ok;
        warnings.Add("perf: p50, p95, TTFB и RPS измерены k6");
        if (func is { Completeness: not null } or { Correctness: not null } or { ContractConformance: not null } or { HttpCompliance: not null } or { Idempotency: not null })
            warnings.Add("func: полнота, правильность, контракт, HTTP и идемпотентность измерены k6");
        warnings.Add("scal.throughputScaling: одиночный зонд, линейность не измерена");
        if (source is null)
            warnings.Add("port.*: репозиторий целевого API недоступен при проверке с дашборда");
        var doc = spec?.Documentation ?? new DocIn(0, 0, 0, 0, 0);
        if (source is not null)
            doc = doc with { ChangelogPresence = source.Changelog, ReadmePresence = source.Readme };
        var compliance = source is { SpectralRan: true } ? source.OpenApiCompliance : 1;
        var backward = source is { OasdiffRan: true } ? source.BackwardCompatibility : 1;
        var secrets = source is { SemgrepRan: true } ? source.SecretCount : 0;
        var files = source is { SemgrepRan: true } ? source.FilesChecked : 1;
        var metrics = new AssessmentMetrics(
            new PerfIn(err, latency.P95Ms, latency.P50Ms, rps, latency.TtfbMs),
            new RelIn(ok, err, httpOk, ok, 0),
            new ScalIn(1, 0, cpu, mem),
            new FuncIn(
                func?.Completeness ?? ok,
                func?.Correctness ?? ok,
                func?.ContractConformance ?? json,
                func?.HttpCompliance ?? httpOk,
                func?.Idempotency ?? ok),
            sec ?? new SecIn(0, 0, 0, 0, false, false, false),
            new CompIn(json, backward, compliance, httpOk),
            doc,
            new PortIn(0, 0, 0, secrets, files));
        return new AssessmentOptionsRequest(false, false, Metrics: metrics, Warnings: warnings, Extras: ExtrasOf(source));
    }

    private static JsonElement ExtrasOf(SourceToolsResult? source)
    {
        if (source is null) return default;
        var extras = new Dictionary<string, object?>();
        if (source.SpectralRan)
            extras["spectral"] = new { errors = source.SpectralErrors, warnings = source.SpectralWarnings };
        if (source.OasdiffRan)
            extras["oasdiff"] = new { breaking = source.BreakingChanges, changes = source.Changes };
        if (source.SemgrepRan)
            extras["secrets"] = source.Secrets;
        return JsonSerializer.SerializeToElement(extras, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }

    private static string? Authorization((string? User, string? Password, string? Bearer) creds)
    {
        if (!string.IsNullOrWhiteSpace(creds.Bearer))
        {
            var token = creds.Bearer.Trim();
            return token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token : $"Bearer {token}";
        }
        if (string.IsNullOrWhiteSpace(creds.User)) return null;
        var basic = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{creds.User}:{creds.Password ?? ""}"));
        return $"Basic {basic}";
    }

    private static string HostName(string? baseUrl, string? openApiUrl)
    {
        var raw = baseUrl ?? openApiUrl;
        if (Uri.TryCreate(raw, UriKind.Absolute, out var uri))
            return uri.Host;
        throw new ValidationException("укажите projectId, projectName или baseUrl");
    }

    private async Task<(double Cpu, double Memory)?> ReadSshResourcesAsync(Project project, List<string> warnings, CancellationToken ct)
    {
        var user = project.SshUsername?.Trim();
        var password = _secrets.Unprotect(project.SshPasswordProtected);
        var hasUser = !string.IsNullOrWhiteSpace(user);
        var hasPassword = !string.IsNullOrWhiteSpace(password);
        if (!hasUser && !hasPassword) return null;
        if (!hasUser || !hasPassword)
        {
            warnings.Add("SSH: для замера нужны и учётная запись, и пароль");
            return null;
        }

        if (!TryParseSshHost(First(project.SshHost, HostOf(project.BaseUrl)), out var host, out var port))
        {
            warnings.Add("SSH: укажите сервер для замера CPU и памяти");
            return null;
        }
        if (HostGuard.IsBlocked(host))
        {
            warnings.Add($"SSH: хост {host} заблокирован");
            return null;
        }
        var allow = _opt.AllowedHosts ?? [];
        if (allow.Length > 0 && !allow.Any(h => string.Equals(h, host, StringComparison.OrdinalIgnoreCase)))
        {
            warnings.Add($"SSH: хост {host} не в Assessment:AllowedHosts");
            return null;
        }

        try
        {
            var sample = await _hostProbe.MeasureAsync(
                host, port, user!, password, project.SshLinuxCommand, project.SshWindowsCommand, ct);
            warnings.Add($"scal.cpuUsage/memoryUsage: SSH {host}:{port}");
            return sample;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            warnings.Add("SSH: " + ex.Message);
            return null;
        }
    }

    private static string? HostOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : null;

    private static bool TryParseSshHost(string? raw, out string host, out int port)
    {
        host = "";
        port = 22;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var text = raw.Trim();
        if (text.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
                return false;
            host = uri.Host;
            if (uri.Scheme.Equals("ssh", StringComparison.OrdinalIgnoreCase) && uri.Port > 0)
                port = uri.Port;
            return true;
        }
        var colon = text.LastIndexOf(':');
        if (colon > 0 && int.TryParse(text[(colon + 1)..], out var parsed) && parsed is > 0 and <= 65535)
        {
            host = text[..colon];
            port = parsed;
        }
        else
            host = text;
        return !string.IsNullOrWhiteSpace(host) && !host.Contains(' ');
    }

    private static string? First(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) ? a : string.IsNullOrWhiteSpace(b) ? null : b;
}
