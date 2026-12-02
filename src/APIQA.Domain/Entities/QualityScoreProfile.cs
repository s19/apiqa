namespace APIQA.Domain.Entities;

public class QualityScoreProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public double WeightPerf { get; set; } = QualityGateConfig.DefaultWeightPerf;
    public double WeightRel { get; set; } = QualityGateConfig.DefaultWeightRel;
    public double WeightScal { get; set; } = QualityGateConfig.DefaultWeightScal;
    public double WeightFunc { get; set; } = QualityGateConfig.DefaultWeightFunc;
    public double WeightSec { get; set; } = QualityGateConfig.DefaultWeightSec;
    public double WeightComp { get; set; } = QualityGateConfig.DefaultWeightComp;
    public double WeightDoc { get; set; } = QualityGateConfig.DefaultWeightDoc;
    public double WeightPort { get; set; } = QualityGateConfig.DefaultWeightPort;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
