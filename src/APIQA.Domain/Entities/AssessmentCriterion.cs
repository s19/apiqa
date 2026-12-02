namespace APIQA.Domain.Entities;

public class AssessmentCriterion
{
    public static readonly (string Key, double Weight)[] Defaults =
    [
        ("performance", 0.30),
        ("reliability", 0.25),
        ("scalability", 0.15),
        ("functional", 0.10),
        ("security", 0.07),
        ("compatibility", 0.07),
        ("documentation", 0.03),
        ("portability", 0.03)
    ];

    public static readonly string[] KnownKeys = Defaults.Select(x => x.Key).ToArray();

    public static double DefaultWeight(string key) =>
        Defaults.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase)).Weight;

    public string Key { get; set; } = "";
    public bool Visible { get; set; } = true;
    public double Weight { get; set; }
}
