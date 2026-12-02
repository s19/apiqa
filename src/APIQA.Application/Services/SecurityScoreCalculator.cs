using APIQA.Domain.Enums;
using APIQA.Domain.ValueObjects;

namespace APIQA.Application.Services;

/// <summary>Штрафы ZAP по ТЗ §2.3.5. False Positive (confidence=0) исключаются.</summary>
public class SecurityScoreCalculator
{
    public double Calculate(IEnumerable<ZapAlert> alerts)
    {
        double penalty = 0;
        foreach (var a in alerts)
        {
            if ((int)a.Confidence == 0) continue;
            var w = a.Confidence == ConfidenceLevel.Low ? 0.5 : 1.0;
            penalty += a.RiskLevel switch
            {
                RiskLevel.High => 30.0 * w,
                RiskLevel.Medium => 10.0 * w,
                RiskLevel.Low => 3.0 * w,
                _ => 0.5 * w
            };
        }
        return Math.Clamp(100 - penalty, 0, 100);
    }
}
