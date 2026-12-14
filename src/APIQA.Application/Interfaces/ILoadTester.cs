namespace APIQA.Application.Interfaces;

public record K6Func(
    double? Completeness,
    double? Correctness,
    double? ContractConformance,
    double? HttpCompliance,
    double? Idempotency);

public record K6Stage(double Rps, double P95Ms, int Vus);
public record K6Stages(K6Stage Low, K6Stage Mid, K6Stage High);
public record K6Perf(
    double P50Ms, double P95Ms, double TtfbMs, double Rps, double ErrorRate,
    K6Func? Func = null, double? P99Ms = null, K6Stages? Stages = null);

public interface ILoadTester
{
    Task<bool> IsAvailableAsync(CancellationToken ct = default);

    Task<K6Perf> MeasureAsync(
        string method, string url, string? authorization,
        int latencySamples, int iterations, int vus,
        CancellationToken ct = default);
}
