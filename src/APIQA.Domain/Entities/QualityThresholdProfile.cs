namespace APIQA.Domain.Entities;

public class QualityThresholdProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public double PassThreshold { get; set; } = QualityGateConfig.DefaultPass;
    public double WarnThreshold { get; set; } = QualityGateConfig.DefaultWarn;
    public double MinSecurityScore { get; set; } = QualityGateConfig.DefaultMinSec;
    public int SlaP95Ms { get; set; } = QualityGateConfig.DefaultSlaP95Ms;
    public int SlaP50Ms { get; set; } = QualityGateConfig.DefaultSlaP50Ms;
    public int TargetRps { get; set; } = QualityGateConfig.DefaultTargetRps;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
