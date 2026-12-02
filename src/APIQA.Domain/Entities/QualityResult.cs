using APIQA.Domain.Enums;

namespace APIQA.Domain.Entities;

public class QualityResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ApiEndpointId { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public decimal OverallScore { get; set; }
    public decimal PerformanceScore { get; set; }
    public decimal ReliabilityScore { get; set; }
    public decimal ScalabilityScore { get; set; }
    public decimal FunctionalityScore { get; set; }
    public decimal SecurityScore { get; set; }
    public decimal CompatibilityScore { get; set; }
    public decimal DocumentationScore { get; set; }
    public decimal PortabilityScore { get; set; }
    public QualityStatus Status { get; set; } = QualityStatus.FAIL;
    public string? Metrics { get; set; }
    public string? Notes { get; set; }

    public ApiEndpoint? ApiEndpoint { get; set; }
}
