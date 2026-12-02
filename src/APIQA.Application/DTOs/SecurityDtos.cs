namespace APIQA.Application.DTOs;

public record ScanOptionsRequest(string ScanType = "full");

public record SecurityScanResultDto(
    Guid Id,
    Guid EndpointId,
    Guid ProjectId,
    string TargetUrl,
    decimal SecurityScore,
    int CountHigh,
    int CountMedium,
    int CountLow,
    int CountInfo,
    string? ZapVersion,
    long ScanDurationMs,
    string? ReportUrl,
    DateTime ScanDate);

public record ZapAlertDto(
    string AlertId,
    string Name,
    string Url,
    string Risk,
    int RiskCode,
    string Confidence,
    string Description,
    string Solution,
    int? CweId,
    int? WascId);
