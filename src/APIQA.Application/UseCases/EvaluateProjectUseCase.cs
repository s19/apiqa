using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using APIQA.Domain.Enums;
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
    private readonly IMetricsCollector _prom;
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
        IMetricsCollector prom,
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
        _prom = prom;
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
            try
            {
                spec = await LoadSpec(openApi, baseUrl, creds, ct);
                warnings.AddRange(spec.Warnings);
                await UpsertEndpoints(project, spec.Operations, ct);
                project = await _projects.GetWithEndpointsAsync(project.Id, ct) ?? project;
            }
            catch (DomainException ex) when (ex.Message.Contains("yaml", StringComparison.OrdinalIgnoreCase)
                                             || ex.Message.Contains("не JSON", StringComparison.Ordinal))
            {
                warnings.Add("OpenAPI не JSON, проверка пропущена");
                notMeasured.Add("doc.openApiCoverage");
                notMeasured.Add("doc.schemaCompleteness");
                notMeasured.Add("doc.errorCodesCoverage");
            }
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
        double? cpu = req.CpuUsage ?? sshSample?.Cpu;
        double? mem = req.MemoryUsage ?? sshSample?.Memory;
        if (cpu is null) { warnings.Add("scal.cpuUsage: нет замера стенда"); notMeasured.Add("scal.cpuUsage"); }
        if (mem is null) { warnings.Add("scal.memoryUsage: нет замера стенда"); notMeasured.Add("scal.memoryUsage"); }
        if (project.AllowHttp)
            warnings.Add("sec.tls: тестовый сервер, штраф за отсутствие HTTPS не применяется");

        SourceToolsResult? sourceTools = null;
        var localSource = project.LocalSourcePath?.Trim();
        var remoteSource = project.SourceLocation?.Trim();
        var remoteIsGit = remoteSource is not null
            && (remoteSource.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || remoteSource.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
        var sourcePath = remoteIsGit ? remoteSource : localSource;
        if (req.Metrics is null && !string.IsNullOrWhiteSpace(sourcePath))
        {
            try
            {
                var gitlabPassword = remoteIsGit ? _secrets.Unprotect(project.GitlabPasswordProtected) : null;
                var gitlabUser = remoteIsGit ? project.GitlabUsername : null;
                sourceTools = await _sources.AnalyzeAsync(sourcePath, openApi, gitlabUser, gitlabPassword, ct, remoteIsGit ? localSource : null);
                warnings.AddRange(sourceTools.Warnings);
                if (!sourceTools.SemgrepRan)
                    notMeasured.Add("sec.secrets");
                if (!sourceTools.ConfigChecked)
                    notMeasured.Add("port.replaceability");
                if (!sourceTools.InstallabilityChecked)
                    notMeasured.Add("port.installability");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                warnings.Add("исходники: " + ex.Message);
                sourceTools = null;
            }
        }
        if (req.Metrics is null && sourceTools is null)
        {
            notMeasured.Add("doc.changelogPresence");
            notMeasured.Add("doc.readmePresence");
            notMeasured.Add("port.replaceability");
            notMeasured.Add("sec.secrets");
            notMeasured.Add("port.installability");
        }

        SecIn? measuredSec = null;
        var zapRan = false;
        if (req.Metrics is null && req.IncludeSecurityScan)
        {
            var target = ScanTarget(baseUrl, endpoints);
            HostGuard.EnsureAllowed(target, _opt);
            try
            {
                var scan = await _scanner.RunScanAsync(project.Id.ToString(), target, ct);
                zapRan = true;
                measuredSec = new SecIn(
                    scan.HighRiskCount, scan.MediumRiskCount, scan.LowRiskCount, scan.InformationalCount,
                    false, false, false);
                foreach (var ep in endpoints)
                    await _scans.AddAsync(CopyScan(scan, ep.Id), ct);
                await _uow.SaveChangesAsync(ct);
                warnings.Add($"sec: ZAP {scan.ZapVersion}: high {scan.HighRiskCount}, medium {scan.MediumRiskCount}, low {scan.LowRiskCount}, info {scan.InformationalCount}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                warnings.Add("ZAP: " + ex.Message);
            }
        }
        else if (req.Metrics is null)
            warnings.Add("sec: ZAP не вызывался в этом прогоне — штрафы 0");

        double? installability = req.Metrics is null && sourceTools is { InstallabilityChecked: true }
            ? sourceTools.Installability
            : null;

        (double? P99Ms, double? ErrorRate) prom = (null, null);
        if (req.Metrics is null)
        {
            prom = await _prom.QueryQualityAsync(ct);
            if (prom.P99Ms is null && prom.ErrorRate is null)
                notMeasured.Add("perf.prometheus");
        }

        QualityResultDto? last = null;
        var assessed = new List<ApiEndpoint>();
        var k6Down = false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(15, _opt.MaxRunSeconds)));

        try
        {
            foreach (var ep in endpoints)
            {
                if (timeout.IsCancellationRequested)
                {
                    warnings.Add("замер k6 остановлен по лимиту времени, посчитаны уже опрошенные эндпоинты");
                    break;
                }
                AssessmentOptionsRequest opt;
                if (req.Metrics is not null)
                {
                    opt = new AssessmentOptionsRequest(false, req.IncludeSecurityScan, Metrics: req.Metrics, Warnings: warnings);
                }
                else
                {
                    K6Perf perf;
                    try
                    {
                        perf = await _k6.MeasureAsync(
                            ep.Method, ep.Url, Authorization(creds),
                            _opt.LatencySamples, _opt.DefaultRequests, _opt.DefaultConcurrency, ct);
                    }
                    catch (DomainException ex) when (ex.Message.Contains("k6", StringComparison.OrdinalIgnoreCase))
                    {
                        k6Down = true;
                        warnings.Add("k6: " + ex.Message);
                        break;
                    }
                    var (sample, availability, runReliability) = await RepeatAsync(ep, creds, ct);
                    var bogus = await _probe.ProbeAsync("GET", ep.Url.TrimEnd('/') + "/__apiqa_missing", creds.User, creds.Password, ct, creds.Bearer);
                    var negotiation = await _probe.ProbeAsync(
                        ep.Method, ep.Url, creds.User, creds.Password, ct, creds.Bearer,
                        new Dictionary<string, string> { ["Accept"] = "application/x-unsupported" });
                    var secFlags = await SecurityFlags(ep, spec, sample, project.AllowHttp, ct);
                    if (secFlags.Auth is null) notMeasured.Add("sec.authEnforcement");
                    if (secFlags.Leak is null) notMeasured.Add("sec.sensitiveData");
                    opt = BuildFromProbe(
                        new LatencyReading(perf.P50Ms, perf.P95Ms, perf.TtfbMs, sample), bogus, negotiation,
                        availability, runReliability, perf.P99Ms, Blend(perf.ErrorRate, prom.ErrorRate),
                        perf.Stages, ScaleOf(perf.Stages, activeGate.SlaP95Ms), spec, warnings, notMeasured,
                        cpu, mem, measuredSec, secFlags, perf.Rps, sourceTools, perf.Func, installability, project.AllowHttp);
                }
                last = await _assess.ExecuteAsync(ep.Id, opt, ct);
                assessed.Add(ep);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && last is not null)
        {
            if (ct.IsCancellationRequested)
                throw;
            warnings.Add("замер k6 остановлен по лимиту времени, посчитаны уже опрошенные эндпоинты");
        }

        var scores = new List<double>();
        double sec = 100;
        double sumPerf = 0, sumRel = 0, sumScal = 0, sumFunc = 0, sumSec = 0, sumComp = 0, sumDoc = 0, sumPort = 0;
        var nPerf = 0; var nRel = 0; var nScal = 0; var nFunc = 0; var nSec = 0; var nComp = 0; var nDoc = 0; var nPort = 0;
        foreach (var ep in assessed)
        {
            var latest = await _results.GetLatestAsync(ep.Id, ct);
            if (latest is null) continue;
            scores.Add((double)latest.OverallScore);
            if (WasMeasured(latest.Metrics, "security"))
                sec = Math.Min(sec, (double)latest.SecurityScore);
            Take(latest, "performance", (double)latest.PerformanceScore, ref sumPerf, ref nPerf);
            Take(latest, "reliability", (double)latest.ReliabilityScore, ref sumRel, ref nRel);
            Take(latest, "scalability", (double)latest.ScalabilityScore, ref sumScal, ref nScal);
            Take(latest, "functionality", (double)latest.FunctionalityScore, ref sumFunc, ref nFunc);
            Take(latest, "security", (double)latest.SecurityScore, ref sumSec, ref nSec);
            Take(latest, "compatibility", (double)latest.CompatibilityScore, ref sumComp, ref nComp);
            Take(latest, "documentation", (double)latest.DocumentationScore, ref sumDoc, ref nDoc);
            Take(latest, "portability", (double)latest.PortabilityScore, ref sumPort, ref nPort);
        }

        var overall = scores.Count == 0 ? 0 : Math.Round(scores.Average(), 2);
        SubScores? averaged = scores.Count == 0 ? null : new SubScores(
            Mean(sumPerf, nPerf), Mean(sumRel, nRel), Mean(sumScal, nScal), Mean(sumFunc, nFunc),
            Mean(sumSec, nSec), Mean(sumComp, nComp), Mean(sumDoc, nDoc), Mean(sumPort, nPort));
        var gate = EvaluateGate(overall, sec, activeGate, req.FailOnWarn);
        if (gate.Status == QualityStatus.PASS && notMeasured.Any(item => item.StartsWith("group.")))
            gate = new GateDecision(QualityStatus.WARN, "Warning", false, req.FailOnWarn ? "FAILURE" : "UNSTABLE", "not_measured", gate.PassThreshold, gate.WarnThreshold);
        var toolsDown = ToolsThatDidNotStart(warnings, sourceTools, !string.IsNullOrWhiteSpace(sourcePath), req.IncludeSecurityScan && req.Metrics is null, zapRan, k6Down);
        if (toolsDown.Count > 0)
        {
            warnings.Add("инструмент не запустился: " + string.Join(", ", toolsDown));
            gate = new GateDecision(gate.Status, "incompleted", false, gate.BuildResult, "tool_not_started", gate.PassThreshold, gate.WarnThreshold);
        }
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

    private static List<string> ToolsThatDidNotStart(
        List<string> warnings, SourceToolsResult? source, bool sourceExpected, bool zapExpected, bool zapRan, bool k6Down)
    {
        var down = new List<string>();
        if (k6Down) down.Add("k6");
        if (sourceExpected && source is null) down.Add("source-tools");
        if (source is not null && !source.SpectralRan) down.Add("Spectral");
        if (SemgrepDidNotStart(warnings, source)) down.Add("Semgrep");
        if (zapExpected && !zapRan) down.Add("ZAP");
        if (warnings.Any(w => w.StartsWith("SSH:", StringComparison.Ordinal))) down.Add("SSH");
        return down;
    }

    private static bool SemgrepDidNotStart(List<string> warnings, SourceToolsResult? source)
    {
        if (source is not null && !source.SemgrepRan) return true;
        return warnings.Any(w =>
            w.StartsWith("semgrep:", StringComparison.OrdinalIgnoreCase)
            && !w.Contains("секреты посчитаны по исходникам", StringComparison.Ordinal));
    }

    private static void Take(QualityResult latest, string group, double value, ref double sum, ref int count)
    {
        if (!WasMeasured(latest.Metrics, group)) return;
        sum += value;
        count++;
    }

    private static bool WasMeasured(string? metrics, string group) =>
        metrics is null || !metrics.Contains(group + ": не измерено", StringComparison.Ordinal);

    private static double Mean(double sum, int count) => count == 0 ? 0 : Math.Round(sum / count, 2);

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

    private async Task<(ProbeSample Sample, double Availability, double RunReliability)> RepeatAsync(
        ApiEndpoint ep, (string? User, string? Password, string? Bearer) creds, CancellationToken ct)
    {
        ProbeSample? sample = null;
        var success = 0;
        for (var i = 0; i < 10; i++)
        {
            var probe = await _probe.ProbeAsync(ep.Method, ep.Url, creds.User, creds.Password, ct, creds.Bearer, captureBody: i == 0);
            sample ??= probe;
            if (probe.Success) success++;
        }
        sample ??= new ProbeSample(0, 0, false, null, "нет ответа");
        var rate = success / 10.0;
        return (sample, rate, rate);
    }

    private async Task<(bool? Auth, bool? AuthDeclared, bool? Tls, bool? Leak)> SecurityFlags(
        ApiEndpoint ep, DiscoveredSpec? spec, ProbeSample sample, bool allowHttp, CancellationToken ct)
    {
        bool? tls = null;
        if (Uri.TryCreate(ep.Url, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme == Uri.UriSchemeHttp && !allowHttp) tls = true;
            else if (uri.Scheme == Uri.UriSchemeHttps && sample.Success) tls = false;
        }
        bool? auth = null;
        bool? authDeclared = null;
        var operation = spec?.Operations.FirstOrDefault(o => SameOperation(o, ep));
        var anon = await _probe.ProbeAsync(ep.Method, ep.Url, null, null, ct);
        if (anon.StatusCode is 401 or 403)
        {
            auth = false;
            authDeclared = true;
        }
        else if (anon.StatusCode is >= 200 and < 300)
        {
            auth = operation?.RequiresSecurity == true;
            authDeclared = operation?.RequiresSecurity == true;
        }
        else if (sample.Success && anon.StatusCode > 0)
        {
            auth = false;
            authDeclared = true;
        }
        var leak = sample.Body is null ? (bool?)null : Sensitive(sample.Body);
        return (auth, authDeclared, tls, leak);
    }

    private static bool SameOperation(DiscoveredOperation operation, ApiEndpoint endpoint) =>
        string.Equals(operation.Method, endpoint.Method, StringComparison.OrdinalIgnoreCase)
        && string.Equals(PathOf(operation.Url), PathOf(endpoint.Url), StringComparison.OrdinalIgnoreCase);

    private static string PathOf(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return uri.AbsolutePath.TrimEnd('/');
        var path = url.Trim();
        var query = path.IndexOf('?');
        if (query >= 0) path = path[..query];
        return path.TrimEnd('/');
    }

    private static bool Sensitive(string body) =>
        Regex.IsMatch(body, @"(?i)(""password""|""token""|""secret""|""access_token"")\s*:\s*""[^""]{4,}""")
        || Regex.IsMatch(body, @"\d{12}");

    private static double? Blend(double? left, double? right) =>
        right is null ? left : left is null ? right : (left.Value + right.Value) / 2.0;

    private static (double? Scale, double? Degradation, int? Saturation) ScaleOf(K6Stages? stages, int slaMs)
    {
        if (stages is null) return (null, null, null);
        var low = stages.Low;
        var high = FirstMeasured(stages.High, stages.Mid);
        double? scale = null;
        double? degradation = null;
        if (StageMeasured(low) && high is not null)
        {
            var vuRatio = high.Vus / (double)low.Vus;
            var linear = low.Rps > 0 && vuRatio > 0 ? (high.Rps / low.Rps) / vuRatio : 0;
            var ceiling = low.P95Ms > 0 ? 1000.0 / low.P95Ms : 0;
            var latencyBound = ceiling > 0 && low.Rps >= ceiling * 0.7;
            var lowEfficiency = Efficiency(low);
            var highEfficiency = Efficiency(high);
            scale = Math.Clamp(latencyBound && lowEfficiency > 0 ? highEfficiency / lowEfficiency : linear, 0, 1);
            var baseline = Math.Max(low.P95Ms, slaMs);
            degradation = baseline > 0 ? Math.Clamp((high.P95Ms - low.P95Ms) / baseline, 0, 1) : null;
        }
        int? saturation = null;
        var steps = new[] { stages.Low, stages.Mid, stages.High };
        double? previous = null;
        for (var i = 0; i < steps.Length; i++)
        {
            if (!StageMeasured(steps[i])) continue;
            var gain = steps[i].Vus <= 0 ? 0 : steps[i].Rps / steps[i].Vus;
            if (steps[i].P95Ms > slaMs || (previous is not null && gain < previous.Value * 0.5))
            {
                saturation = i + 1;
                break;
            }
            previous = gain;
        }
        return (scale, degradation, saturation);
    }

    private static K6Stage? FirstMeasured(params K6Stage[] stages)
    {
        foreach (var stage in stages)
        {
            if (StageMeasured(stage)) return stage;
        }
        return null;
    }

    private static bool StageMeasured(K6Stage stage)
    {
        if (stage.Vus <= 0 || stage.Rps <= 0 || stage.P95Ms <= 0) return false;
        var ceiling = stage.Vus * 1000.0 / stage.P95Ms;
        return stage.Rps >= ceiling * 0.2;
    }

    private static double Efficiency(K6Stage stage)
    {
        if (stage.Vus <= 0 || stage.P95Ms <= 0) return 0;
        return Math.Min(1, stage.Rps * stage.P95Ms / (stage.Vus * 1000.0));
    }

    private static AssessmentOptionsRequest BuildFromProbe(
        LatencyReading latency, ProbeSample missing, ProbeSample negotiation,
        double availability, double runReliability, double? p99, double? errorRate,
        K6Stages? stages, (double? Scale, double? Degradation, int? Saturation) scale,
        DiscoveredSpec? spec, List<string> warnings, List<string> notMeasured,
        double? cpu, double? mem, SecIn? sec, (bool? Auth, bool? AuthDeclared, bool? Tls, bool? Leak) flags,
        double rps, SourceToolsResult? source, K6Func? func, double? installability, bool testServer)
    {
        var sample = latency.Sample;
        var ok = sample.Success ? 1.0 : 0.0;
        var err = errorRate is null ? (double?)null : Math.Clamp(errorRate.Value, 0, 1);
        var httpOk = missing.StatusCode is 404 or 405 or 401 or 403 ? 1.0 : 0.0;
        var json = string.Equals(sample.ContentType, "application/json", StringComparison.OrdinalIgnoreCase) ? 1.0 : ok;
        var negotiated = negotiation.StatusCode is 406 or 415 ? 1.0 : 0.0;
        warnings.Add("perf: p50, p95, p99, TTFB и RPS измерены k6");
        if (func is { Completeness: not null } or { Correctness: not null } or { ContractConformance: not null } or { HttpCompliance: not null } or { Idempotency: not null })
            warnings.Add("func: полнота, правильность, контракт, HTTP и идемпотентность измерены k6");
        if (stages is null)
        {
            warnings.Add("scal: ступени нагрузки не измерены");
            notMeasured.Add("scal.throughputScaling");
            notMeasured.Add("scal.latencyDegradation");
        }
        if (source is null)
            warnings.Add("port: репозиторий целевого API недоступен, внешняя конфигурация и секреты не измерены");
        var doc = spec?.Documentation ?? new DocIn(null, null, null, null, null);
        if (source is not null)
            doc = doc with { ChangelogPresence = source.Changelog, ReadmePresence = source.Readme };
        double? compliance = source is { SpectralRan: true } ? source.OpenApiCompliance : null;
        double? backward = source is { OasdiffRan: true } ? source.BackwardCompatibility : null;
        if (compliance is null) notMeasured.Add("comp.openApiCompliance");
        if (backward is null) notMeasured.Add("comp.backwardCompatibility");
        int? secrets = source is { SemgrepRan: true } ? source.SecretCount : null;
        int? files = source is { SemgrepRan: true } ? source.FilesChecked : null;
        double? replaceability = source is { ConfigChecked: true } ? source.Replaceability : null;
        double? adaptability = source is { AdaptabilityChecked: true } ? source.Adaptability : null;
        if (adaptability is null) notMeasured.Add("port.adaptability");
        var metrics = new AssessmentMetrics(
            new PerfIn(err, latency.P95Ms, latency.P50Ms, rps, latency.TtfbMs, p99),
            new RelIn(availability, err, httpOk, availability, null, runReliability),
            new ScalIn(scale.Scale, scale.Degradation, cpu, mem),
            new FuncIn(
                func?.Completeness ?? ok,
                func?.Correctness ?? ok,
                func?.ContractConformance ?? json,
                func?.HttpCompliance ?? httpOk,
                func?.Idempotency ?? ok),
            new SecIn(sec?.CountHigh ?? 0, sec?.CountMedium ?? 0, sec?.CountLow ?? 0, sec?.CountInfo ?? 0, flags.Auth, flags.Tls, flags.Leak, secrets, files, flags.AuthDeclared),
            new CompIn(json, backward, compliance, negotiated),
            doc,
            new PortIn(adaptability, installability, replaceability, null, null));
        NoteGroup(notMeasured, "group.performance", err, latency.P95Ms, latency.P50Ms, rps, latency.TtfbMs, p99);
        NoteGroup(notMeasured, "group.reliability", availability, err, httpOk, runReliability);
        NoteGroup(notMeasured, "group.scalability", scale.Scale, scale.Degradation, cpu, mem);
        NoteGroup(notMeasured, "group.documentation", doc.OpenApiCoverage, doc.SchemaCompleteness, doc.ErrorCodesCoverage, doc.ChangelogPresence, doc.ReadmePresence);
        NoteGroup(notMeasured, "group.portability", adaptability, installability, replaceability);
        return new AssessmentOptionsRequest(false, false, Metrics: metrics, Warnings: warnings, Extras: ExtrasOf(source, stages, scale.Saturation, testServer));
    }

    private static void NoteGroup(List<string> notMeasured, string name, params object?[] parts)
    {
        if (parts.All(part => part is null))
            notMeasured.Add(name);
    }

    private static JsonElement ExtrasOf(SourceToolsResult? source, K6Stages? stages, int? saturation, bool testServer)
    {
        var extras = new Dictionary<string, object?>();
        if (testServer) extras["testServer"] = true;
        if (source?.SpectralRan == true)
            extras["spectral"] = new { errors = source.SpectralErrors, warnings = source.SpectralWarnings };
        if (source?.OasdiffRan == true)
            extras["oasdiff"] = new { breaking = source.BreakingChanges, changes = source.Changes };
        if (source?.SemgrepRan == true)
            extras["secrets"] = source.Secrets;
        if (source?.AdaptabilityChecked == true && source.Images is { Count: > 0 })
            extras["images"] = source.Images;
        if (source?.ReplaceabilityChecks is { Count: > 0 })
            extras["replaceability"] = source.ReplaceabilityChecks;
        if (stages is not null)
            extras["stages"] = new
            {
                low = new { rps = stages.Low.Rps, p95Ms = stages.Low.P95Ms },
                mid = new { rps = stages.Mid.Rps, p95Ms = stages.Mid.P95Ms },
                high = new { rps = stages.High.Rps, p95Ms = stages.High.P95Ms },
                saturation
            };
        if (extras.Count == 0) return default;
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
