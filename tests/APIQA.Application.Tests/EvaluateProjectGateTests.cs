using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Application.Options;
using APIQA.Application.Services;
using APIQA.Application.UseCases;
using APIQA.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace APIQA.Application.Tests;

/// <summary>Полный прогон с подставными инструментами: внутренняя сеть, один исправный метод.</summary>
public class EvaluateProjectGateTests
{
    private static SourceToolsResult Healthy() => new(
        true, 1, 0, 0, true, 1, 0, [], true, 0, 100, [], 1, 1, [],
        ConfigChecked: true, Replaceability: 1, InstallabilityChecked: true, Installability: 1,
        AdaptabilityChecked: true, Adaptability: 1);

    private static async Task<EvaluateProjectResult> Run(SourceToolsResult? tools, bool zapFails = false, bool failOnWarn = true)
    {
        const string url = "http://10.0.0.1/items";
        var project = new Project
        {
            Name = "t", Environment = "internal", BaseUrl = "http://10.0.0.1", OpenApiUrl = "http://10.0.0.1/openapi.json",
            LocalSourcePath = "/sources/t", AllowHttp = true, GateConfig = QualityGateConfig.UnsavedFor("internal")
        };
        var ep = new ApiEndpoint { ProjectId = project.Id, Name = "items", Url = url, Method = "GET" };
        project.ApiEndpoints.Add(ep);

        var projects = new Mock<IProjectRepository>();
        projects.Setup(x => x.GetWithEndpointsAsync(project.Id, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        projects.Setup(x => x.GetByIdAsync(project.Id, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        var endpoints = new Mock<IApiEndpointRepository>();
        endpoints.Setup(x => x.GetByIdAsync(ep.Id, It.IsAny<CancellationToken>())).ReturnsAsync(ep);
        QualityResult? saved = null;
        var results = new Mock<IQualityResultRepository>();
        results.Setup(x => x.AddAsync(It.IsAny<QualityResult>(), It.IsAny<CancellationToken>()))
            .Callback<QualityResult, CancellationToken>((r, _) => saved = r).Returns(Task.CompletedTask);
        results.Setup(x => x.GetLatestAsync(ep.Id, It.IsAny<CancellationToken>())).ReturnsAsync(() => saved);
        var uow = new Mock<IUnitOfWork>();
        var discovery = new Mock<IOpenApiDiscovery>();
        discovery.Setup(x => x.DiscoverAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync(new DiscoveredSpec([new DiscoveredOperation("items", "GET", url, "", true, true, true)], new DocIn(1, 1, 1, null, null), []));
        var probe = new Mock<IEndpointProbe>();
        probe.Setup(x => x.ProbeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<bool>()))
            .ReturnsAsync((string _, string u, string? _, string? _, CancellationToken _, string? _, IReadOnlyDictionary<string, string>? h, bool _) =>
                u.EndsWith("__apiqa_missing") ? new ProbeSample(404, 5, false, null, null)
                : h is not null ? new ProbeSample(406, 5, false, null, null)
                : new ProbeSample(200, 5, true, "application/json", null, "{}"));
        var scans = new Mock<ISecurityScanRepository>();
        var scanner = new Mock<ISecurityScanner>();
        var scan = scanner.Setup(x => x.RunScanAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()));
        if (zapFails) scan.ThrowsAsync(new InvalidOperationException("ZAP недоступен"));
        else scan.ReturnsAsync(new SecurityScanResult());
        var k6 = new Mock<ILoadTester>();
        k6.Setup(x => x.MeasureAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new K6Perf(5, 5, 5, 500, 0, new K6Func(1, 1, 1, 1, 1), 5, new K6Stages(new(100, 10, 1), new(400, 10, 4), new(800, 10, 8))));
        var sources = new Mock<ISourceAnalyzer>();
        var analyze = sources.Setup(x => x.AnalyzeAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()));
        if (tools is null) analyze.ThrowsAsync(new InvalidOperationException("source-tools недоступен"));
        else analyze.ReturnsAsync(tools);

        var assess = new AssessApiQualityUseCase(endpoints.Object, projects.Object, results.Object, scans.Object,
            new QualityScoreService(NullLogger<QualityScoreService>.Instance), scanner.Object, uow.Object);
        var evaluate = new EvaluateProjectUseCase(projects.Object, endpoints.Object, results.Object, uow.Object, discovery.Object,
            probe.Object, assess, null!, Mock.Of<ITargetAuthRepository>(), Mock.Of<ISecretProtector>(), Mock.Of<ITargetLoginClient>(),
            scanner.Object, scans.Object, k6.Object, sources.Object, Mock.Of<IResponseLogRepository>(), Mock.Of<IHostResourceProbe>(),
            Mock.Of<IMetricsCollector>(), new AssessmentOptions());
        return await evaluate.ExecuteAsync(new EvaluateProjectRequest(project.Id, null, null, null, null, null, null,
            IncludeSecurityScan: true, FailOnWarn: failOnWarn));
    }

    [Fact]
    public async Task Healthy_run_passes()
    {
        var r = await Run(Healthy());
        Assert.True(r.OverallScore >= 90);
        Assert.Equal("Success", r.Verdict);
        Assert.Equal("SUCCESS", r.BuildResult);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Failed_oasdiff_stops_the_build_although_q_is_above_90(bool failOnWarn)
    {
        var r = await Run(Healthy() with { OasdiffRan = false, OasdiffFailed = true }, failOnWarn: failOnWarn);
        Assert.True(r.OverallScore >= 90);
        Assert.Equal(75, r.Scores!.Compatibility);
        Assert.Equal("incompleted", r.Verdict);
        Assert.Equal("FAILURE", r.BuildResult);
        Assert.False(r.Passed);
    }

    [Fact]
    public async Task Missing_previous_specification_is_not_a_failure()
    {
        var r = await Run(Healthy() with { OasdiffRan = false });
        Assert.Equal(100, r.Scores!.Compatibility);
        Assert.Equal("Success", r.Verdict);
    }

    [Fact]
    public async Task Failed_semgrep_and_failed_zap_lower_security()
    {
        var semgrep = await Run(Healthy() with { SemgrepRan = false });
        Assert.Equal(80, semgrep.Scores!.Security);
        Assert.Equal("incompleted", semgrep.Verdict);
        var zap = await Run(Healthy(), zapFails: true);
        Assert.Equal(0, zap.Scores!.Security);
        Assert.Equal("incompleted", zap.Verdict);
        Assert.Equal("FAILURE", zap.BuildResult);
    }

    [Fact]
    public async Task Unavailable_source_tools_make_the_run_incomplete()
    {
        var r = await Run(null);
        Assert.Equal(0, r.Scores!.Portability);
        Assert.Equal("incompleted", r.Verdict);
        Assert.Equal("FAILURE", r.BuildResult);
    }
}
