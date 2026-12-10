namespace APIQA.Domain.Entities;

public class AssessmentCriterion
{
    public static readonly (string Key, double Weight)[] Defaults =
    [
        ("performance", QualityGateConfig.DefaultWeightPerf),
        ("reliability", QualityGateConfig.DefaultWeightRel),
        ("scalability", QualityGateConfig.DefaultWeightScal),
        ("functional", QualityGateConfig.DefaultWeightFunc),
        ("security", QualityGateConfig.DefaultWeightSec),
        ("compatibility", QualityGateConfig.DefaultWeightComp),
        ("documentation", QualityGateConfig.DefaultWeightDoc),
        ("portability", QualityGateConfig.DefaultWeightPort)
    ];

    public static readonly string[] KnownKeys = Defaults.Select(x => x.Key).ToArray();

    public static double DefaultWeight(string key) =>
        Defaults.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase)).Weight;

    public string Key { get; set; } = "";
    public bool Visible { get; set; } = true;
    public double Weight { get; set; }
}
