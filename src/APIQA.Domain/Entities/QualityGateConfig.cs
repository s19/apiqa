using APIQA.Domain.Exceptions;

namespace APIQA.Domain.Entities;

/// <summary>Конфигурация Quality Gate проекта (1:1). Null у проекта = глобальные дефолты.</summary>
public class QualityGateConfig
{
    public const double DefaultPass = 85.0;
    public const double DefaultWarn = 70.0;
    public const double DefaultMinSec = 85.0;
    public const double AbsoluteMinSec = 50.0;
    public const int DefaultSlaP95Ms = 500;
    public const int DefaultSlaP50Ms = 200;
    public const int DefaultTargetRps = 100;
    public const double DefaultWeightPerf = 0.30;
    public const double DefaultWeightRel = 0.25;
    public const double DefaultWeightScal = 0.15;
    public const double DefaultWeightFunc = 0.10;
    public const double DefaultWeightSec = 0.07;
    public const double DefaultWeightComp = 0.07;
    public const double DefaultWeightDoc = 0.03;
    public const double DefaultWeightPort = 0.03;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public double PassThreshold { get; set; } = DefaultPass;
    public double WarnThreshold { get; set; } = DefaultWarn;
    public double MinSecurityScore { get; set; } = DefaultMinSec;
    public int SlaP95Ms { get; set; } = DefaultSlaP95Ms;
    public int SlaP50Ms { get; set; } = DefaultSlaP50Ms;
    public int TargetRps { get; set; } = DefaultTargetRps;
    public double WeightPerf { get; set; } = DefaultWeightPerf;
    public double WeightRel { get; set; } = DefaultWeightRel;
    public double WeightScal { get; set; } = DefaultWeightScal;
    public double WeightFunc { get; set; } = DefaultWeightFunc;
    public double WeightSec { get; set; } = DefaultWeightSec;
    public double WeightComp { get; set; } = DefaultWeightComp;
    public double WeightDoc { get; set; } = DefaultWeightDoc;
    public double WeightPort { get; set; } = DefaultWeightPort;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Project? Project { get; set; }

    public static QualityGateConfig Defaults(Guid projectId) => new()
    {
        ProjectId = projectId,
        PassThreshold = DefaultPass,
        WarnThreshold = DefaultWarn,
        MinSecurityScore = DefaultMinSec,
        SlaP95Ms = DefaultSlaP95Ms,
        SlaP50Ms = DefaultSlaP50Ms,
        TargetRps = DefaultTargetRps,
        WeightPerf = DefaultWeightPerf,
        WeightRel = DefaultWeightRel,
        WeightScal = DefaultWeightScal,
        WeightFunc = DefaultWeightFunc,
        WeightSec = DefaultWeightSec,
        WeightComp = DefaultWeightComp,
        WeightDoc = DefaultWeightDoc,
        WeightPort = DefaultWeightPort
    };

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (PassThreshold is < 70.0 or > 100.0)
            errors.Add("PassThreshold должен быть в диапазоне [70, 100].");
        if (WarnThreshold is < 50.0 or > 100.0)
            errors.Add("WarnThreshold должен быть в диапазоне [50, 100].");
        if (WarnThreshold >= PassThreshold)
            errors.Add("WarnThreshold должен быть строго меньше PassThreshold.");
        if (MinSecurityScore < AbsoluteMinSec)
            errors.Add("MinSecurityScore не может быть ниже 50 (ограничение РК).");
        if (SlaP95Ms is < 50 or > 30_000)
            errors.Add("SlaP95Ms должен быть в диапазоне [50, 30 000] мс.");
        if (SlaP50Ms is < 20 or > 30_000)
            errors.Add("SlaP50Ms должен быть в диапазоне [20, 30 000] мс.");
        if (SlaP50Ms >= SlaP95Ms)
            errors.Add("SlaP50Ms должен быть строго меньше SlaP95Ms.");
        if (TargetRps is < 1 or > 100_000)
            errors.Add("TargetRps должен быть в диапазоне [1, 100 000].");
        var weights = new[] { WeightPerf, WeightRel, WeightScal, WeightFunc, WeightSec, WeightComp, WeightDoc, WeightPort };
        if (weights.Any(w => w is < 0 or > 1))
            errors.Add("каждый вес характеристики должен быть в диапазоне [0, 1].");
        if (Math.Abs(weights.Sum() - 1.0) > 0.001)
            errors.Add("сумма весов должна быть равна 1.00.");
        return errors;
    }

    public static double DefaultWarnFor(double passThreshold) =>
        Math.Min(DefaultWarn, Math.Max(50, passThreshold - 1));

    public void EnsureValid()
    {
        var errors = Validate();
        if (errors.Count > 0)
            throw new ValidationException(errors);
    }
}
