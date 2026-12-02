namespace APIQA.Application.Interfaces;

public record K6Perf(double P50Ms, double P95Ms, double TtfbMs, double Rps, double ErrorRate);

public interface ILoadTester
{
    Task<bool> IsAvailableAsync(CancellationToken ct = default);

    Task<K6Perf> MeasureAsync(
        string method, string url, string? authorization,
        int latencySamples, int iterations, int vus,
        CancellationToken ct = default);
}
