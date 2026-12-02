using APIQA.API.Auth;
using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Application.UseCases;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace APIQA.API.Controllers;

[ApiController]
[Authorize]
public class QualityController : ControllerBase
{
    private readonly AssessApiQualityUseCase _assess;
    private readonly EvaluateProjectUseCase _evaluate;
    private readonly TokenService _tokens;
    private readonly IQualityResultRepository _results;
    private readonly IApiEndpointRepository _endpoints;

    public QualityController(
        AssessApiQualityUseCase assess,
        EvaluateProjectUseCase evaluate,
        TokenService tokens,
        IQualityResultRepository results,
        IApiEndpointRepository endpoints)
    {
        _assess = assess;
        _evaluate = evaluate;
        _tokens = tokens;
        _results = results;
        _endpoints = endpoints;
    }

    /// <summary>
    /// Сценарий CI: логин+пароль тестовой учётки APIQA, разбор API цели, балл и рекомендуемый порог.
    /// Сборка пайплайна ложная только если полученный балл ниже рекомендуемого.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("/api/quality/evaluate")]
    public async Task<IActionResult> PipelineEvaluate([FromBody] PipelineEvaluateRequest req, CancellationToken ct)
    {
        var issued = _tokens.Issue(req.Username ?? "", req.Password ?? "");
        if (issued is null)
            return Unauthorized(new { error = "invalid_credentials" });
        if (issued.Value.Role is not "admin" and not "ci")
            return Forbid();
        var result = await _evaluate.ExecuteAsync(new EvaluateProjectRequest(
            req.ProjectId, req.ProjectName, req.OpenApiUrl, req.BaseUrl,
            req.TargetUsername, req.TargetPassword, req.Metrics, req.IncludeSecurityScan), ct);
        return Ok(result);
    }

    [Authorize(Policy = "SecurityWrite")]
    [HttpPost("/api/quality/assess/{endpointId:guid}")]
    public async Task<IActionResult> Assess(Guid endpointId, [FromBody] AssessmentOptionsRequest? opt, CancellationToken ct) =>
        Ok(await _assess.ExecuteAsync(endpointId, opt, ct));

    [HttpGet("/api/quality/results/{endpointId:guid}")]
    public async Task<IActionResult> History(Guid endpointId, CancellationToken ct)
    {
        var ep = await _endpoints.GetByIdAsync(endpointId, ct);
        if (ep is null) return NotFound();
        var list = await _results.ListByEndpointAsync(endpointId, ct);
        return Ok(list.Select(r => AssessApiQualityUseCase.Map(r, ep.ProjectId)));
    }

    [HttpGet("/api/quality/result/{resultId:guid}")]
    public async Task<IActionResult> One(Guid resultId, CancellationToken ct)
    {
        var r = await _results.GetByIdAsync(resultId, ct);
        if (r is null) return NotFound();
        var ep = await _endpoints.GetByIdAsync(r.ApiEndpointId, ct);
        return Ok(AssessApiQualityUseCase.Map(r, ep?.ProjectId ?? Guid.Empty));
    }

    [HttpGet("/api/quality/latest/{endpointId:guid}")]
    public async Task<IActionResult> Latest(Guid endpointId, CancellationToken ct)
    {
        var ep = await _endpoints.GetByIdAsync(endpointId, ct);
        if (ep is null) return NotFound(new { error = "endpoint не найден" });
        var r = await _results.GetLatestAsync(endpointId, ct);
        return r is null
            ? NotFound(new { error = "оценок ещё нет" })
            : Ok(AssessApiQualityUseCase.Map(r, ep.ProjectId));
    }
}
