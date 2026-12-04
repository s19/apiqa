namespace APIQA.Application.Interfaces;

public interface IHostResourceProbe
{
    Task<(double Cpu, double Memory)> MeasureAsync(
        string host, int port, string username, string password,
        string? linuxCommand = null, string? windowsCommand = null, CancellationToken ct = default);
}
