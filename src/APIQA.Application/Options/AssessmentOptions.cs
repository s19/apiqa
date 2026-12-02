namespace APIQA.Application.Options;

public class AssessmentOptions
{
    public string[] AllowedHosts { get; set; } = [];
    public double AssumedCpuUsage { get; set; } = 0.5;
    public double AssumedMemoryUsage { get; set; } = 0.5;
    public int MaxRunSeconds { get; set; } = 120;
    public int MaxEndpointsPerRun { get; set; } = 80;
    public int DefaultRequests { get; set; } = 40;
    public int LatencySamples { get; set; } = 20;
    public int DefaultConcurrency { get; set; } = 8;
}
