using APIQA.Application.Services;
using APIQA.Domain.Entities;
using APIQA.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static APIQA.Application.Services.QualityScoreService;

namespace APIQA.Application.Tests;

public class QualityScoreServiceTests
{
    private readonly QualityScoreService _svc = new(NullLogger<QualityScoreService>.Instance);

    private static PerfMetrics PerfectPerf() => new(0, 100, 500, 50, 200, 100, 100, 50);
    private static RelMetrics PerfectRel() => new(1, 0, 1, 1, 5);
    private static ScalMetrics PerfectScal() => new(1, 0, 0.2, 0.2);
    private static FuncMetrics PerfectFunc() => new(1, 1, 1, 1, 1);
    private static SecMetrics PerfectSec() => new(0, 0, 0, 0);
    private static CompMetrics PerfectComp() => new(1, 1, 1, 1);
    private static DocMetrics PerfectDoc() => new(1, 1, 1, 1, 1);
    private static PortMetrics PerfectPort() => new(1, 1, 1, 0, 10);

    [Fact]
    public void Perfect_metrics_yield_high_score_and_pass()
    {
        var r = _svc.Compute(PerfectPerf(), PerfectRel(), PerfectScal(), PerfectFunc(),
            PerfectSec(), PerfectComp(), PerfectDoc(), PerfectPort());
        Assert.True(r.Overall >= 90);
        Assert.Equal(QualityStatus.PASS, r.Status);
        Assert.Equal(100, r.Security);
    }

    [Fact]
    public void High_vuln_drops_security_and_fails_gate()
    {
        var r = _svc.Compute(PerfectPerf(), PerfectRel(), PerfectScal(), PerfectFunc(),
            new SecMetrics(3, 0, 0, 0), PerfectComp(), PerfectDoc(), PerfectPort());
        Assert.Equal(10, r.Security);
        Assert.Equal(QualityStatus.FAIL, r.Status);
    }

    [Fact]
    public void Mttr_over_30_penalizes_reliability()
    {
        var withPenalty = ComputeRel(new RelMetrics(1, 0, 1, 1, 45));
        var without = ComputeRel(new RelMetrics(1, 0, 1, 1, 10));
        Assert.Equal(without - 10, withPenalty);
    }

    [Fact]
    public void Weights_sum_to_one()
    {
        Assert.Equal(1.0, QualityScoreService.GetWeights().Values.Sum(), 4);
    }

    [Fact]
    public void Custom_gate_warn_threshold_applies()
    {
        var cfg = new QualityGateConfig { PassThreshold = 90, WarnThreshold = 80, MinSecurityScore = 85 };
        var r = _svc.Compute(
            new PerfMetrics(0.2, 400, 500, 180, 200, 50, 100, 200),
            PerfectRel(), PerfectScal(), PerfectFunc(), PerfectSec(),
            PerfectComp(), PerfectDoc(), PerfectPort(), cfg);
        Assert.True(r.Overall < 90);
        Assert.NotEqual(QualityStatus.PASS, r.Status);
    }

    [Fact]
    public void Recommended_compare_below_equal_above()
    {
        Assert.Equal(QualityStatus.WARN, CompareToRecommended(84.9, 85).Status);
        Assert.False(CompareToRecommended(84.9, 85).Passed);
        Assert.Equal("Warning", CompareToRecommended(84.9, 85).Verdict);
        Assert.Equal(QualityStatus.PASS, CompareToRecommended(85, 85).Status);
        Assert.True(CompareToRecommended(85, 85).Passed);
        Assert.Equal("Success", CompareToRecommended(85, 85).Verdict);
        Assert.Equal(QualityStatus.PASS, CompareToRecommended(85.1, 85).Status);
        Assert.True(CompareToRecommended(85.1, 85).Passed);
        Assert.Equal("Success", CompareToRecommended(85.1, 85).Verdict);
    }

    [Fact]
    public void Security_floor_demotes_pass_to_warn()
    {
        var cfg = new QualityGateConfig { PassThreshold = 85, WarnThreshold = 70, MinSecurityScore = 85 };
        var d = EvaluateGate(90, 80, cfg);
        Assert.Equal(QualityStatus.WARN, d.Status);
        Assert.Equal("security_floor", d.GateReason);
    }

    [Fact]
    public void Score_below_warn_is_fail()
    {
        var cfg = new QualityGateConfig { PassThreshold = 85, WarnThreshold = 70, MinSecurityScore = 85 };
        var d = EvaluateGate(60, 90, cfg);
        Assert.Equal(QualityStatus.FAIL, d.Status);
        Assert.Equal("FAILURE", d.BuildResult);
    }

    [Fact]
    public void Project_weights_change_overall()
    {
        var onlyPerf = new QualityGateConfig
        {
            WeightPerf = 1, WeightRel = 0, WeightScal = 0, WeightFunc = 0,
            WeightSec = 0, WeightComp = 0, WeightDoc = 0, WeightPort = 0
        };
        var r = _svc.Compute(
            new PerfMetrics(0.5, 1000, 500, 400, 200, 10, 100, 800),
            PerfectRel(), PerfectScal(), PerfectFunc(), PerfectSec(),
            PerfectComp(), PerfectDoc(), PerfectPort(), onlyPerf);
        Assert.Equal(r.Performance, r.Overall, 3);
        Assert.True(r.Overall < 80);
    }

    [Fact]
    public void Weights_must_sum_to_one()
    {
        var cfg = QualityGateConfig.Defaults(Guid.NewGuid());
        cfg.WeightPerf = 0.5;
        var errors = cfg.Validate();
        Assert.Contains(errors, e => e.Contains("сумма весов"));
    }
}
