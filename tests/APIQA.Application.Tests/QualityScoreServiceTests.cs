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
    private static PortMetrics PerfectPort() => new(1, 1, 1);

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
    public void Secrets_penalize_security_and_leave_portability()
    {
        var clean = _svc.Compute(PerfectPerf(), PerfectRel(), PerfectScal(), PerfectFunc(),
            PerfectSec(), PerfectComp(), PerfectDoc(), PerfectPort());
        var leaked = _svc.Compute(PerfectPerf(), PerfectRel(), PerfectScal(), PerfectFunc(),
            new SecMetrics(0, 0, 0, 0, false, false, false, 5, 5),
            PerfectComp(), PerfectDoc(), PerfectPort());
        Assert.Equal(80, leaked.Security);
        var oneAmongMany = _svc.Compute(PerfectPerf(), PerfectRel(), PerfectScal(), PerfectFunc(),
            new SecMetrics(0, 0, 0, 0, false, false, false, 1, 2321),
            PerfectComp(), PerfectDoc(), PerfectPort());
        Assert.Equal(80, oneAmongMany.Security);
        Assert.Equal(clean.Portability, leaked.Portability);
        Assert.Equal(100, ComputeSec(new SecMetrics(0, 0, 0, 0)));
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
        Assert.Equal(without!.Value - 10, withPenalty);
    }

    [Fact]
    public void Weights_sum_to_one()
    {
        Assert.Equal(1.0, QualityScoreService.GetWeights().Values.Sum(), 4);
    }

    [Fact]
    public void Custom_gate_warn_threshold_applies()
    {
        var cfg = new QualityGateConfig
        {
            PassThreshold = 90, WarnThreshold = 80, MinSecurityScore = 85,
            WeightPerf = 0.5, WeightRel = 0.5, WeightScal = 0, WeightFunc = 0,
            WeightSec = 0, WeightComp = 0, WeightDoc = 0, WeightPort = 0
        };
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

    [Fact]
    public void Perf_weight_of_p99_is_fifteen_percent()
    {
        var score = ComputePerf(new PerfMetrics(1, 0, 500, 0, 200, 100, 100, 0, 0));
        Assert.Equal(75, score);
    }

    [Fact]
    public void Reliability_weight_of_run_success_is_twenty_percent()
    {
        var score = ComputeRel(new RelMetrics(0, 0, 1, 1, 0, 1));
        Assert.Equal(75, score);
    }

    [Fact]
    public void Null_share_is_neither_zero_nor_one()
    {
        Assert.Equal(100, ComputeDoc(new DocMetrics(1, 1, 1, null, null)));
        Assert.Equal(0, ComputeDoc(new DocMetrics(0, null, null, null, null)));
        Assert.Null(ComputeDoc(new DocMetrics(null, null, null, null, null)));
    }

    [Fact]
    public void Mttr_penalty_applies_only_when_a_value_is_passed()
    {
        var missing = ComputeRel(new RelMetrics(1, 0, 1, 1, null, 1));
        var measured = ComputeRel(new RelMetrics(1, 0, 1, 1, 0, 1));
        Assert.Equal(measured, missing);
        Assert.Equal(measured!.Value - 10, ComputeRel(new RelMetrics(1, 0, 1, 1, 45, 1)));
    }

    [Fact]
    public void Unmeasured_group_cannot_grant_pass()
    {
        var result = _svc.Compute(
            PerfectPerf(), PerfectRel(), PerfectScal(), PerfectFunc(), PerfectSec(),
            PerfectComp(), new DocMetrics(null, null, null, null, null), PerfectPort());
        Assert.NotEqual(QualityStatus.PASS, result.Status);
        Assert.Contains("documentation", result.Unmeasured);
    }

    [Theory]
    [InlineData(98, true)]
    [InlineData(98, false)]
    [InlineData(88, false)]
    public void Incomplete_run_always_stops_the_build(double q, bool failOnWarn)
    {
        var cfg = new QualityGateConfig { PassThreshold = 90, WarnThreshold = 85, MinSecurityScore = 85 };
        var d = Incomplete(EvaluateGate(q, 100, cfg, failOnWarn));
        Assert.Equal("incompleted", d.Verdict);
        Assert.Equal("FAILURE", d.BuildResult);
        Assert.Equal("tool_not_started", d.GateReason);
        Assert.False(d.Passed);
    }

    [Fact]
    public void Failed_security_tools_score_zero()
    {
        Assert.Equal(80, ComputeSec(new SecMetrics(0, 0, 0, 0, SecretsCheckFailed: true)));
        Assert.Equal(0, ComputeSec(new SecMetrics(0, 0, 0, 0, ZapFailed: true)));
    }
}
