using APIQA.Application.Interfaces;
using APIQA.Application.UseCases;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace APIQA.API.Controllers;

[ApiController]
[Authorize]
public class SecurityController : ControllerBase
{
    private readonly RunSecurityScanUseCase _scan;
    private readonly ISecurityScanRepository _scans;
    private readonly IApiEndpointRepository _endpoints;
    private readonly IMapper _mapper;

    public SecurityController(
        RunSecurityScanUseCase scan,
        ISecurityScanRepository scans,
        IApiEndpointRepository endpoints,
        IMapper mapper)
    {
        _scan = scan;
        _scans = scans;
        _endpoints = endpoints;
        _mapper = mapper;
    }

    [Authorize(Policy = "SecurityWrite")]
    [HttpPost("/api/security/scan/{endpointId:guid}")]
    public async Task<IActionResult> Scan(Guid endpointId, CancellationToken ct) =>
        Ok(await _scan.ExecuteAsync(endpointId, ct));

    [HttpGet("/api/security/results/{endpointId:guid}")]
    public async Task<IActionResult> History(Guid endpointId, CancellationToken ct)
    {
        var ep = await _endpoints.GetByIdAsync(endpointId, ct);
        if (ep is null) return NotFound();
        var list = await _scans.ListByEndpointAsync(endpointId, ct);
        return Ok(list.Select(s => RunSecurityScanUseCase.ToDto(s, ep.ProjectId, ep.Url, null)));
    }

    [HttpGet("/api/security/result/{resultId:guid}")]
    public async Task<IActionResult> One(Guid resultId, CancellationToken ct)
    {
        var s = await _scans.GetWithAlertsAsync(resultId, ct);
        if (s is null) return NotFound();
        var ep = await _endpoints.GetByIdAsync(s.ApiEndpointId, ct);
        return Ok(RunSecurityScanUseCase.ToDto(s, ep?.ProjectId ?? Guid.Empty, ep?.Url ?? "", null));
    }

    [HttpGet("/api/security/alerts/{resultId:guid}")]
    public async Task<IActionResult> Alerts(Guid resultId, CancellationToken ct)
    {
        var s = await _scans.GetWithAlertsAsync(resultId, ct);
        return s is null ? NotFound() : Ok(_mapper.Map<IReadOnlyList<Application.DTOs.ZapAlertDto>>(s.Alerts));
    }
}
