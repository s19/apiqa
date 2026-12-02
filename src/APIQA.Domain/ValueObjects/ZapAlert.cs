using APIQA.Domain.Enums;

namespace APIQA.Domain.ValueObjects;

/// <summary>Уязвимость OWASP ZAP. В БД хранится как строка таблицы zap_alerts (ТЗ §3.5, §7.5).</summary>
public class ZapAlert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SecurityScanResultId { get; set; }
    public string AlertId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public RiskLevel RiskLevel { get; set; }
    public ConfidenceLevel Confidence { get; set; }
    public string Description { get; set; } = "";
    public string Solution { get; set; } = "";
    public string Reference { get; set; } = "";
    public int? CweId { get; set; }
    public int? WascId { get; set; }

    public int RiskCode => (int)RiskLevel;
}
