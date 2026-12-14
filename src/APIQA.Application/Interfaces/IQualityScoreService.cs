using APIQA.Application.Services;
using APIQA.Domain.Entities;
using APIQA.Domain.Enums;

namespace APIQA.Application.Interfaces;

public interface IQualityScoreService
{
    QualityScoreBreakdown Compute(
        QualityScoreService.PerfMetrics perf,
        QualityScoreService.RelMetrics rel,
        QualityScoreService.ScalMetrics scal,
        QualityScoreService.FuncMetrics func,
        QualityScoreService.SecMetrics sec,
        QualityScoreService.CompMetrics comp,
        QualityScoreService.DocMetrics doc,
        QualityScoreService.PortMetrics port,
        QualityGateConfig? config = null);
}

public record QualityScoreBreakdown(
    double Performance,
    double Reliability,
    double Scalability,
    double Functionality,
    double Security,
    double Compatibility,
    double Documentation,
    double Portability,
    double Overall,
    QualityStatus Status,
    IReadOnlyList<string> Unmeasured);
