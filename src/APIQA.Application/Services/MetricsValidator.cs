using System.Reflection;

namespace APIQA.Application.Services;

public static class MetricsValidator
{
    private static readonly HashSet<string> Ratios = new()
    {
        "ErrorRate","Availability","FaultTolerance","DataIntegrity","ThroughputScaling","LatencyDegradation",
        "CpuUsage","MemoryUsage","Completeness","Correctness","ContractConformance","HttpCompliance",
        "Idempotency","Interoperability","BackwardCompatibility","OpenApiCompliance","ContentNegotiation",
        "OpenApiCoverage","SchemaCompleteness","ErrorCodesCoverage","ChangelogPresence","ReadmePresence",
        "Adaptability","Installability","Replaceability"
    };

    public static List<string> Check(object? group, string name)
    {
        var errors = new List<string>();
        if (group is null) { errors.Add($"{name}: группа не передана"); return errors; }
        foreach (var p in group.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var v = p.GetValue(group);
            if (v is null) { errors.Add($"{name}.{ToCamel(p.Name)}: не передано"); continue; }
            if (v is bool) continue;
            var d = Convert.ToDouble(v);
            if (Ratios.Contains(p.Name) && (d < 0 || d > 1))
                errors.Add($"{name}.{ToCamel(p.Name)}: ожидается доля 0..1, получено {d}");
            else if (!Ratios.Contains(p.Name) && d < 0)
                errors.Add($"{name}.{ToCamel(p.Name)}: не может быть отрицательным");
        }
        return errors;
    }

    private static string ToCamel(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
