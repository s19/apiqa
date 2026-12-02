using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Domain.Exceptions;

namespace APIQA.Application.UseCases;

public class RunSecurityScanUseCase
{
    private readonly IApiEndpointRepository _endpoints;
    private readonly ISecurityScanRepository _scans;
    private readonly ISecurityScanner _scanner;
    private readonly IReportStorageService _reports;
    private readonly IUnitOfWork _uow;

    public RunSecurityScanUseCase(
        IApiEndpointRepository endpoints,
        ISecurityScanRepository scans,
        ISecurityScanner scanner,
        IReportStorageService reports,
        IUnitOfWork uow)
    {
        _endpoints = endpoints;
        _scans = scans;
        _scanner = scanner;
        _reports = reports;
        _uow = uow;
    }

    public async Task<SecurityScanResultDto> ExecuteAsync(Guid endpointId, CancellationToken ct = default)
    {
        var ep = await _endpoints.GetByIdAsync(endpointId, ct)
                 ?? throw new DomainException("endpoint не найден");

        var scan = await _scanner.RunScanAsync($"{ep.ProjectId}-{ep.Id}", ep.Url, ct);
        scan.ApiEndpointId = ep.Id;
        await _scans.AddAsync(scan, ct);
        await _uow.SaveChangesAsync(ct);

        string? reportUrl = null;
        if (!string.IsNullOrEmpty(scan.ReportObjectKey))
            reportUrl = await _reports.GetPresignedUrlAsync("security-reports", scan.ReportObjectKey, ct);

        return ToDto(scan, ep.ProjectId, ep.Url, reportUrl);
    }

    public static SecurityScanResultDto ToDto(
        Domain.Entities.SecurityScanResult s, Guid projectId, string targetUrl, string? reportUrl) =>
        new(s.Id, s.ApiEndpointId, projectId, targetUrl, s.SecurityScore,
            s.HighRiskCount, s.MediumRiskCount, s.LowRiskCount, s.InformationalCount,
            s.ZapVersion, s.ScanDurationMs, reportUrl, s.ScanDate);
}
