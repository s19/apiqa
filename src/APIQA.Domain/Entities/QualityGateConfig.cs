using APIQA.Domain.Exceptions;

namespace APIQA.Domain.Entities;

/// <summary>Конфигурация Quality Gate проекта (1:1). Null у проекта = глобальные дефолты.</summary>
public class QualityGateConfig
{
    public const double DefaultPass = 85.0;
    public const double DefaultWarn = 70.0;
    public const double InternalPass = 90.0;
    public const double InternalWarn = 85.0;
    public const string InternalProfileName = "Внутренняя сеть";
    public const double DefaultMinSec = 85.0;
    public const double AbsoluteMinSec = 50.0;
    public const int DefaultSlaP95Ms = 500;
    public const int DefaultSlaP50Ms = 200;
    public const int DefaultTargetRps = 100;
    public const string ExternalProfileName = "Внешняя сеть";
    public const double DefaultWeightPerf = 0.12;
    public const double DefaultWeightRel = 0.24;
    public const double DefaultWeightScal = 0.09;
    public const double DefaultWeightFunc = 0.17;
    public const double DefaultWeightSec = 0.25;
    public const double DefaultWeightComp = 0.05;
    public const double DefaultWeightDoc = 0.04;
    public const double DefaultWeightPort = 0.04;
    public const double InternalWeightPerf = 0.14;
    public const double InternalWeightRel = 0.25;
    public const double InternalWeightScal = 0.07;
    public const double InternalWeightFunc = 0.29;
    public const double InternalWeightSec = 0.07;
    public const double InternalWeightComp = 0.08;
    public const double InternalWeightDoc = 0.05;
    public const double InternalWeightPort = 0.05;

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

    public static bool IsInternal(string? environment) =>
        string.Equals(environment?.Trim(), "internal", StringComparison.OrdinalIgnoreCase);

    /// <summary>Порог проекта без сохранённой настройки: внутренняя сеть — 90/85, иначе стандарт 85/70.</summary>
    public static QualityGateConfig UnsavedFor(string? environment)
    {
        var cfg = Defaults(Guid.Empty);
        ApplyDefaultWeights(cfg, environment);
        if (!IsInternal(environment)) return cfg;
        cfg.PassThreshold = InternalPass;
        cfg.WarnThreshold = InternalWarn;
        return cfg;
    }

    public static void ApplyDefaultWeights(QualityGateConfig gate, string? environment)
    {
        if (IsInternal(environment))
        {
            gate.WeightPerf = InternalWeightPerf;
            gate.WeightRel = InternalWeightRel;
            gate.WeightScal = InternalWeightScal;
            gate.WeightFunc = InternalWeightFunc;
            gate.WeightSec = InternalWeightSec;
            gate.WeightComp = InternalWeightComp;
            gate.WeightDoc = InternalWeightDoc;
            gate.WeightPort = InternalWeightPort;
            return;
        }
        gate.WeightPerf = DefaultWeightPerf;
        gate.WeightRel = DefaultWeightRel;
        gate.WeightScal = DefaultWeightScal;
        gate.WeightFunc = DefaultWeightFunc;
        gate.WeightSec = DefaultWeightSec;
        gate.WeightComp = DefaultWeightComp;
        gate.WeightDoc = DefaultWeightDoc;
        gate.WeightPort = DefaultWeightPort;
    }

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
