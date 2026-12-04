using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using APIQA.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace APIQA.Application.Services;

/// <summary>
/// Расчёт Quality Score по ISO 25010 / ISO 25023 (ТЗ §2.3).
/// Q = 0.3000·Perf + 0.2500·Rel + 0.1500·Scal + 0.1000·Func
///   + 0.0700·Sec  + 0.0700·Comp + 0.0300·Doc  + 0.0300·Port
/// </summary>
public class QualityScoreService : IQualityScoreService
{
    private readonly ILogger<QualityScoreService> _log;

    public QualityScoreService(ILogger<QualityScoreService> log) => _log = log;

    public record PerfMetrics(
        double ErrorRate, double P95Ms, double SlaP95Ms, double P50Ms,
        double SlaP50Ms, double ActualRps, double TargetRps, double TtfbMs);

    public record RelMetrics(
        double Availability, double ErrorRate, double FaultTolerance,
        double DataIntegrity, double MttrMinutes);

    public record ScalMetrics(
        double ThroughputScaling, double LatencyDegradation, double CpuUsage, double MemoryUsage);

    public record FuncMetrics(
        double Completeness, double Correctness, double ContractConformance,
        double HttpCompliance, double Idempotency = 0.0);

    public record SecMetrics(
        int CountHigh, int CountMedium, int CountLow, int CountInfo,
        bool AuthEnforcementFailed = false,
        bool TlsDisabled = false,
        bool SensitiveDataExposed = false);

    public record CompMetrics(
        double Interoperability, double BackwardCompatibility,
        double OpenApiCompliance, double ContentNegotiation);

    public record DocMetrics(
        double OpenApiCoverage, double SchemaCompleteness,
        double ErrorCodesCoverage, double ChangelogPresence, double ReadmePresence);

    public record PortMetrics(
        double Adaptability, double Installability, double Replaceability,
        int HardcodedSecretsCount, int TotalChecks);

    public static PerfMetrics BuildPerfMetrics(
        double errorRate, double p95Ms, double p50Ms, double actualRps, double ttfbMs,
        QualityGateConfig? config = null) =>
        new(errorRate, p95Ms, config?.SlaP95Ms ?? QualityGateConfig.DefaultSlaP95Ms,
            p50Ms, config?.SlaP50Ms ?? QualityGateConfig.DefaultSlaP50Ms,
            actualRps, config?.TargetRps ?? QualityGateConfig.DefaultTargetRps, ttfbMs);

    public static double ComputePerf(PerfMetrics m)
    {
        var p95Ratio  = m.SlaP95Ms  > 0 ? m.P95Ms  / m.SlaP95Ms  : 1.0;
        var p50Ratio  = m.SlaP50Ms  > 0 ? m.P50Ms  / m.SlaP50Ms  : 1.0;
        var rpsRatio  = m.TargetRps > 0 ? m.ActualRps / m.TargetRps : 0.0;
        var ttfbRatio = m.TtfbMs / 500.0;
        var raw =
            0.3000 * (1.0 - Clamp01(m.ErrorRate))
          + 0.2500 * (1.0 - Clamp01(p95Ratio))
          + 0.2000 * (1.0 - Clamp01(p50Ratio))
          + 0.1500 * Clamp01(rpsRatio)
          + 0.1000 * (1.0 - Clamp01(ttfbRatio));
        return R4(raw * 100.0);
    }

    public static double ComputeRel(RelMetrics m)
    {
        var raw =
            0.4000 * Clamp01(m.Availability)
          + 0.2000 * (1.0 - Clamp01(m.ErrorRate))
          + 0.2000 * Clamp01(m.FaultTolerance)
          + 0.2000 * Clamp01(m.DataIntegrity);
        var score = raw * 100.0;
        if (m.MttrMinutes > 30.0)
            score -= 10.0;
        return R4(Math.Clamp(score, 0.0, 100.0));
    }

    public static double ComputeScal(ScalMetrics m)
    {
        var raw =
            0.3500 * Clamp01(m.ThroughputScaling)
          + 0.2500 * (1.0 - Clamp01(m.LatencyDegradation))
          + 0.2000 * (1.0 - Clamp01(m.CpuUsage))
          + 0.2000 * (1.0 - Clamp01(m.MemoryUsage));
        return R4(raw * 100.0);
    }

    public static double ComputeFunc(FuncMetrics m)
    {
        var raw =
            0.2500 * Clamp01(m.Completeness)
          + 0.2500 * Clamp01(m.Correctness)
          + 0.2000 * Clamp01(m.ContractConformance)
          + 0.2000 * Clamp01(m.HttpCompliance)
          + 0.1000 * Clamp01(m.Idempotency);
        return R4(raw * 100.0);
    }

    public static double ComputeSec(SecMetrics m)
    {
        var penalty =
            m.CountHigh   * 30.0
          + m.CountMedium * 10.0
          + m.CountLow    *  3.0
          + m.CountInfo   *  0.5000
          + (m.AuthEnforcementFailed ? 25.0 : 0.0)
          + (m.TlsDisabled           ? 30.0 : 0.0)
          + (m.SensitiveDataExposed  ? 20.0 : 0.0);
        return R4(Math.Max(0.0, 100.0 - penalty));
    }

    public static double ComputeComp(CompMetrics m)
    {
        var raw =
            0.3000 * Clamp01(m.Interoperability)
          + 0.2500 * Clamp01(m.BackwardCompatibility)
          + 0.2500 * Clamp01(m.OpenApiCompliance)
          + 0.2000 * Clamp01(m.ContentNegotiation);
        return R4(raw * 100.0);
    }

    public static double ComputeDoc(DocMetrics m)
    {
        var raw =
            0.4000 * Clamp01(m.OpenApiCoverage)
          + 0.3000 * Clamp01(m.SchemaCompleteness)
          + 0.2000 * Clamp01(m.ErrorCodesCoverage)
          + 0.0500 * Clamp01(m.ChangelogPresence)
          + 0.0500 * Clamp01(m.ReadmePresence);
        return R4(raw * 100.0);
    }

    public static double ComputePort(PortMetrics m)
    {
        var secretsRatio = m.TotalChecks > 0
            ? (double)m.HardcodedSecretsCount / m.TotalChecks
            : (m.HardcodedSecretsCount > 0 ? 1.0 : 0.0);
        var raw =
            0.3000 * Clamp01(m.Adaptability)
          + 0.3000 * Clamp01(m.Installability)
          + 0.2000 * Clamp01(m.Replaceability)
          + 0.2000 * (1.0 - Clamp01(secretsRatio));
        return R4(raw * 100.0);
    }

    public static double ComputeQ(
        double perf, double rel, double scal, double func,
        double sec, double comp, double doc, double port,
        QualityGateConfig? config = null)
    {
        var w = config ?? QualityGateConfig.Defaults(Guid.Empty);
        return R4(w.WeightPerf * perf + w.WeightRel * rel + w.WeightScal * scal + w.WeightFunc * func
             + w.WeightSec * sec + w.WeightComp * comp + w.WeightDoc * doc + w.WeightPort * port);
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
            QualityStatus.FAIL => "Failed",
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
        var q = ComputeQ(perfScore, relScore, scalScore, funcScore, secScore, compScore, docScore, portScore, config);
        var gate = DetermineGate(q, secScore, config);

        _log.LogInformation(
            "[Quality] Q={Q:F4} Gate={Gate} | Perf={Perf:F4} Rel={Rel:F4} Scal={Scal:F4} Func={Func:F4} Sec={Sec:F4} Comp={Comp:F4} Doc={Doc:F4} Port={Port:F4}",
            q, gate, perfScore, relScore, scalScore, funcScore, secScore, compScore, docScore, portScore);

        return new QualityScoreBreakdown(
            perfScore, relScore, scalScore, funcScore, secScore, compScore, docScore, portScore, q, gate);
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

    private static double Clamp01(double v) => Math.Clamp(v, 0.0, 1.0);
    private static double R4(double v) => Math.Round(v, 4);
}
