using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using APIQA.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace APIQA.Application.Services;

/// <summary>
/// Расчёт Quality Score по ISO 25010 / ISO 25023 (ТЗ §2.3).
/// Веса характеристик берутся из настройки проекта: внешняя или внутренняя сеть.
/// </summary>
public class QualityScoreService : IQualityScoreService
{
    private readonly ILogger<QualityScoreService> _log;

    public QualityScoreService(ILogger<QualityScoreService> log) => _log = log;

    public record PerfMetrics(
        double? ErrorRate, double? P95Ms, double SlaP95Ms, double? P50Ms,
        double SlaP50Ms, double? ActualRps, double TargetRps, double? TtfbMs,
        double? P99Ms = null);

    public record RelMetrics(
        double? Availability, double? ErrorRate, double? FaultTolerance,
        double? DataIntegrity, double? MttrMinutes, double? RunReliability = null);

    public record ScalMetrics(
        double? ThroughputScaling, double? LatencyDegradation, double? CpuUsage, double? MemoryUsage);

    public record FuncMetrics(
        double? Completeness, double? Correctness, double? ContractConformance,
        double? HttpCompliance, double? Idempotency = 0.0);

    public record SecMetrics(
        int CountHigh, int CountMedium, int CountLow, int CountInfo,
        bool? AuthEnforcementFailed = false,
        bool? TlsDisabled = false,
        bool? SensitiveDataExposed = false,
        int? HardcodedSecretsCount = null,
        int? TotalChecks = null,
        bool? AuthDeclared = null,
        bool? SecretsCheckFailed = null,
        bool? ZapFailed = null);

    public record CompMetrics(
        double? Interoperability, double? BackwardCompatibility,
        double? OpenApiCompliance, double? ContentNegotiation);

    public record DocMetrics(
        double? OpenApiCoverage, double? SchemaCompleteness,
        double? ErrorCodesCoverage, double? ChangelogPresence, double? ReadmePresence);

    public record PortMetrics(
        double? Adaptability, double? Installability, double? Replaceability);

    public static PerfMetrics BuildPerfMetrics(
        double? errorRate, double? p95Ms, double? p50Ms, double? actualRps, double? ttfbMs,
        QualityGateConfig? config = null, double? p99Ms = null) =>
        new(errorRate, p95Ms, config?.SlaP95Ms ?? QualityGateConfig.DefaultSlaP95Ms,
            p50Ms, config?.SlaP50Ms ?? QualityGateConfig.DefaultSlaP50Ms,
            actualRps, config?.TargetRps ?? QualityGateConfig.DefaultTargetRps, ttfbMs, p99Ms);

    public static double? ComputePerf(PerfMetrics m)
    {
        double? latency(double? value, double sla) =>
            value is null || sla <= 0 ? null : 1.0 - Clamp01(value.Value / sla);
        return Weighted(
            (0.25, Unit(m.ErrorRate, v => 1.0 - Clamp01(v))),
            (0.15, latency(m.P99Ms, m.SlaP95Ms)),
            (0.20, latency(m.P95Ms, m.SlaP95Ms)),
            (0.15, latency(m.P50Ms, m.SlaP50Ms)),
            (0.15, m.ActualRps is null || m.TargetRps <= 0 ? null : Clamp01(m.ActualRps.Value / m.TargetRps)),
            (0.10, Unit(m.TtfbMs, v => 1.0 - Clamp01(v / 500.0))));
    }

    public static double? ComputeRel(RelMetrics m)
    {
        var score = Weighted(
            (0.25, Unit(m.Availability, Clamp01)),
            (0.20, Unit(m.RunReliability, Clamp01)),
            (0.15, Unit(m.ErrorRate, v => 1.0 - Clamp01(v))),
            (0.20, Unit(m.FaultTolerance, Clamp01)),
            (0.20, Unit(m.DataIntegrity, Clamp01)));
        if (score is null || m.MttrMinutes is not > 30.0)
            return score;
        return R4(Math.Clamp(score.Value - 10.0, 0.0, 100.0));
    }

    public static double? ComputeScal(ScalMetrics m) => Weighted(
        (0.35, Unit(m.ThroughputScaling, Clamp01)),
        (0.25, Unit(m.LatencyDegradation, v => 1.0 - Clamp01(v))),
        (0.20, Unit(m.CpuUsage, v => 1.0 - Clamp01(v))),
        (0.20, Unit(m.MemoryUsage, v => 1.0 - Clamp01(v))));

    public static double? ComputeFunc(FuncMetrics m) => Weighted(
        (0.25, Unit(m.Completeness, Clamp01)),
        (0.25, Unit(m.Correctness, Clamp01)),
        (0.20, Unit(m.ContractConformance, Clamp01)),
        (0.20, Unit(m.HttpCompliance, Clamp01)),
        (0.10, Unit(m.Idempotency, Clamp01)));

    public static double ComputeSec(SecMetrics m)
    {
        // ZAP был включён, но не завершился: проверка получает 0, прогон — INCOMPLETE.
        if (m.ZapFailed == true)
            return 0;
        var penalty =
            m.CountHigh   * 30.0
          + m.CountMedium * 10.0
          + m.CountLow    *  3.0
          + m.CountInfo   *  0.5000
          + (m.AuthEnforcementFailed == true ? 25.0 : 0.0)
          + (m.TlsDisabled == true           ? 30.0 : 0.0)
          + (m.SensitiveDataExposed == true  ? 20.0 : 0.0)
          + SecretPenalty(m);
        return R4(Math.Max(0.0, 100.0 - penalty));
    }

    public static double? ComputeComp(CompMetrics m) => Weighted(
        (0.30, Unit(m.Interoperability, Clamp01)),
        (0.25, Unit(m.BackwardCompatibility, Clamp01)),
        (0.25, Unit(m.OpenApiCompliance, Clamp01)),
        (0.20, Unit(m.ContentNegotiation, Clamp01)));

    public static double? ComputeDoc(DocMetrics m) => Weighted(
        (0.40, Unit(m.OpenApiCoverage, Clamp01)),
        (0.30, Unit(m.SchemaCompleteness, Clamp01)),
        (0.20, Unit(m.ErrorCodesCoverage, Clamp01)),
        (0.05, Unit(m.ChangelogPresence, Clamp01)),
        (0.05, Unit(m.ReadmePresence, Clamp01)));

    public static double? ComputePort(PortMetrics m) => Weighted(
        (0.375, Unit(m.Adaptability, Clamp01)),
        (0.375, Unit(m.Installability, Clamp01)),
        (0.25, Unit(m.Replaceability, Clamp01)));

    private static double SecretPenalty(SecMetrics m)
    {
        if (m.SecretsCheckFailed == true)
            return 20.0;
        if (m.HardcodedSecretsCount is null && m.TotalChecks is null)
            return 0;
        return (m.HardcodedSecretsCount ?? 0) > 0 ? 20.0 : 0.0;
    }

    public static double ComputeQ(
        double? perf, double? rel, double? scal, double? func,
        double? sec, double? comp, double? doc, double? port,
        QualityGateConfig? config = null)
    {
        var w = config ?? QualityGateConfig.Defaults(Guid.Empty);
        return Weighted(
            (w.WeightPerf, perf is null ? null : perf / 100.0),
            (w.WeightRel, rel is null ? null : rel / 100.0),
            (w.WeightScal, scal is null ? null : scal / 100.0),
            (w.WeightFunc, func is null ? null : func / 100.0),
            (w.WeightSec, sec is null ? null : sec / 100.0),
            (w.WeightComp, comp is null ? null : comp / 100.0),
            (w.WeightDoc, doc is null ? null : doc / 100.0),
            (w.WeightPort, port is null ? null : port / 100.0)) ?? 0;
    }

    public readonly record struct GateDecision(
        QualityStatus Status,
        string Verdict,
        bool Passed,
        string BuildResult,
        string GateReason,
        double PassThreshold,
        double WarnThreshold);

    /// <summary>
    /// ТЗ §2.5.3: Q ≥ порога → PASS (Success), WarnThreshold ≤ Q &lt; порога → WARN,
    /// ниже → FAIL. Sec &lt; WarnThreshold или &lt; 50 → FAIL; Sec &lt; MinSecurityScore понижает PASS до WARN.
    /// </summary>
    public static GateDecision EvaluateGate(
        double score, double secScore, QualityGateConfig? config = null, bool failOnWarn = true)
    {
        var passTh = config?.PassThreshold ?? QualityGateConfig.DefaultPass;
        var warnTh = config?.WarnThreshold ?? QualityGateConfig.DefaultWarnFor(passTh);
        var minSec = config?.MinSecurityScore ?? QualityGateConfig.DefaultMinSec;
        var q = Math.Round(score, 1);
        var sec = Math.Round(secScore, 1);

        var status = q >= passTh ? QualityStatus.PASS
            : q >= warnTh ? QualityStatus.WARN
            : QualityStatus.FAIL;
        var reason = "score";

        if (sec < QualityGateConfig.AbsoluteMinSec || sec < warnTh)
        {
            status = QualityStatus.FAIL;
            reason = "security_floor";
        }
        else if (sec < minSec && status == QualityStatus.PASS)
        {
            status = QualityStatus.WARN;
            reason = "security_floor";
        }

        var verdict = status switch
        {
            QualityStatus.PASS => "Success",
            QualityStatus.WARN => "Warning",
            QualityStatus.FAIL => "Block",
            _ => "N/A"
        };
        var build = status switch
        {
            QualityStatus.PASS => "SUCCESS",
            QualityStatus.WARN => failOnWarn ? "FAILURE" : "UNSTABLE",
            QualityStatus.FAIL => "FAILURE",
            _ => "ERROR"
        };
        return new GateDecision(status, verdict, build == "SUCCESS", build, reason, passTh, warnTh);
    }

    /// <summary>
    /// Инструмент не включён или не завершился: прогон INCOMPLETE при любом Q,
    /// сборка останавливается всегда, в том числе при failOnWarn=false.
    /// </summary>
    public static GateDecision Incomplete(GateDecision gate) => gate with
    {
        Verdict = "incompleted",
        Passed = false,
        BuildResult = "FAILURE",
        GateReason = "tool_not_started"
    };

    public static (QualityStatus Status, string Verdict, bool Passed) CompareToRecommended(double score, double recommended)
    {
        var cfg = new QualityGateConfig
        {
            PassThreshold = recommended,
            WarnThreshold = QualityGateConfig.DefaultWarnFor(recommended)
        };
        var d = EvaluateGate(score, 100, cfg, failOnWarn: true);
        return (d.Status, d.Verdict, d.Passed);
    }

    public QualityStatus DetermineGate(double score, double secScore, QualityGateConfig? config = null)
    {
        var d = EvaluateGate(score, secScore, config);
        _log.LogInformation("[Gate] Q={Q:F1} Sec={S:F1} → {V} ({R})", score, secScore, d.Verdict, d.GateReason);
        return d.Status;
    }

    public QualityScoreBreakdown Compute(
        PerfMetrics perf, RelMetrics rel, ScalMetrics scal, FuncMetrics func,
        SecMetrics sec, CompMetrics comp, DocMetrics doc, PortMetrics port,
        QualityGateConfig? config = null)
    {
        var perfScore = ComputePerf(perf);
        var relScore  = ComputeRel(rel);
        var scalScore = ComputeScal(scal);
        var funcScore = ComputeFunc(func);
        var secScore  = ComputeSec(sec);
        var compScore = ComputeComp(comp);
        var docScore  = ComputeDoc(doc);
        var portScore = ComputePort(port);
        var unmeasured = new List<string>();
        double Store(string name, double? score)
        {
            if (score is null)
            {
                unmeasured.Add(name);
                return 0;
            }
            return score.Value;
        }
        var storedPerf = Store("performance", perfScore);
        var storedRel = Store("reliability", relScore);
        var storedScal = Store("scalability", scalScore);
        var storedFunc = Store("functionality", funcScore);
        var storedComp = Store("compatibility", compScore);
        var storedDoc = Store("documentation", docScore);
        var storedPort = Store("portability", portScore);
        var q = ComputeQ(perfScore, relScore, scalScore, funcScore, secScore, compScore, docScore, portScore, config);
        var decision = EvaluateGate(q, secScore, config);
        if (unmeasured.Count > 0 && decision.Status == QualityStatus.PASS)
            decision = decision with
            {
                Status = QualityStatus.WARN,
                Verdict = "Warning",
                Passed = false,
                BuildResult = "FAILURE",
                GateReason = "not_measured"
            };
        var gate = decision.Status;

        _log.LogInformation(
            "[Quality] Q={Q:F4} Gate={Gate} | Perf={Perf} Rel={Rel} Scal={Scal} Func={Func} Sec={Sec} Comp={Comp} Doc={Doc} Port={Port}",
            q, gate, perfScore, relScore, scalScore, funcScore, secScore, compScore, docScore, portScore);

        return new QualityScoreBreakdown(
            storedPerf, storedRel, storedScal, storedFunc, secScore, storedComp, storedDoc, storedPort, q, gate, unmeasured);
    }

    public static IReadOnlyDictionary<string, double> GetWeights(QualityGateConfig? config = null)
    {
        var w = config ?? QualityGateConfig.Defaults(Guid.Empty);
        return new Dictionary<string, double>
        {
            ["Performance"] = w.WeightPerf, ["Reliability"] = w.WeightRel, ["Scalability"] = w.WeightScal,
            ["Functionality"] = w.WeightFunc, ["Security"] = w.WeightSec, ["Compatibility"] = w.WeightComp,
            ["Documentation"] = w.WeightDoc, ["Portability"] = w.WeightPort
        };
    }

    private static double? Unit(double? value, Func<double, double> map) =>
        value is null ? null : map(value.Value);

    private static double? Weighted(params (double Weight, double? Unit)[] parts)
    {
        var known = parts.Where(p => p.Unit is not null).ToArray();
        if (known.Length == 0) return null;
        var sum = known.Sum(p => p.Weight);
        if (sum <= 0) return null;
        var raw = known.Sum(p => (p.Weight / sum) * Clamp01(p.Unit!.Value));
        return R4(raw * 100.0);
    }

    private static double Clamp01(double v) => Math.Clamp(v, 0.0, 1.0);
    private static double R4(double v) => Math.Round(v, 4);
}
