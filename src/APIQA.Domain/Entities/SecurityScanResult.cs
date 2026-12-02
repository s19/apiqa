using APIQA.Domain.ValueObjects;

namespace APIQA.Domain.Entities;

public class SecurityScanResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ApiEndpointId { get; set; }
    public DateTime ScanDate { get; set; } = DateTime.UtcNow;
    public decimal SecurityScore { get; set; }
    public int HighRiskCount { get; set; }
    public int MediumRiskCount { get; set; }
    public int LowRiskCount { get; set; }
    public int InformationalCount { get; set; }
    public long ScanDurationMs { get; set; }
    public string? ZapVersion { get; set; }
    public string? ReportObjectKey { get; set; }

    public ApiEndpoint? ApiEndpoint { get; set; }
    public List<ZapAlert> Alerts { get; set; } = new();
}
