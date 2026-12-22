using APIQA.API.Auth;
using APIQA.Application.DTOs;
using APIQA.Application.Services;
using APIQA.Application.UseCases;
using APIQA.Domain.Exceptions;
using APIQA.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace APIQA.API.Controllers;

[ApiController]
[Authorize]
public class ProjectsController : ControllerBase
{
    private readonly ProjectService _svc;
    private readonly CreateProjectUseCase _create;
    private readonly EvaluateProjectUseCase _evaluate;
    private readonly AssessmentRunService _runs;
    private readonly APIQADbContext _db;
    public ProjectsController(ProjectService svc, CreateProjectUseCase create, EvaluateProjectUseCase evaluate, AssessmentRunService runs, APIQADbContext db)
    { _svc = svc; _create = create; _evaluate = evaluate; _runs = runs; _db = db; }

    [HttpGet("/api/projects")]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await _svc.ListAsync(ct));

    [HttpGet("/api/projects/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) => Ok(await _svc.GetAsync(id, ct));

    [Authorize(Policy = "Write")]
    [HttpPost("/api/projects")]
    public async Task<IActionResult> Create([FromBody] CreateProjectRequest req, CancellationToken ct)
    {
        var dto = await _create.ExecuteAsync(req, ct);
        await QualityThresholdSeeder.AssignForNewProjectAsync(_db, dto.Id, req.Environment, req.QualityThresholdId, ct);
        await QualityScoreSeeder.AssignForNewProjectAsync(_db, dto.Id, req.Environment, ct);
        return Created($"/api/projects/{dto.Id}", dto);
    }

    [Authorize(Policy = "Admin")]
    [HttpPut("/api/projects/{id:guid}/ssh-commands")]
    public async Task<IActionResult> UpdateSshCommands(Guid id, [FromBody] SshCommandsRequest req, CancellationToken ct) =>
        Ok(await _svc.UpdateSshCommandsAsync(id, req, ct));

    [Authorize(Policy = "Write")]
    [HttpPut("/api/projects/{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateProjectRequest req, CancellationToken ct) =>
        Ok(await _svc.UpdateAsync(id, req, ct));

    [Authorize(Policy = "Write")]
    [HttpDelete("/api/projects/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await _svc.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("/api/projects/{id:guid}/gate-config")]
    public async Task<IActionResult> GetGate(Guid id, CancellationToken ct) => Ok(await _svc.GetGateAsync(id, ct));

    [Authorize(Policy = "Write")]
    [HttpPut("/api/projects/{id:guid}/gate-config")]
    public async Task<IActionResult> PutGate(Guid id, [FromBody] GateConfigRequest req, CancellationToken ct) =>
        Ok(await _svc.UpsertGateAsync(id, req, ct));

    [Authorize(Policy = "Write")]
    [HttpDelete("/api/projects/{id:guid}/gate-config")]
    public async Task<IActionResult> DeleteGate(Guid id, CancellationToken ct)
    {
        await _svc.DeleteGateAsync(id, ct);
        return NoContent();
    }

    [HttpGet("/api/projects/{id:guid}/quality")]
    public async Task<IActionResult> Quality(Guid id, CancellationToken ct) =>
        Ok(await _svc.GetQualitySummaryAsync(id, ct));

    [Authorize(Policy = "Write")]
    [HttpPost("/api/projects/{id:guid}/discover")]
    [HttpPost("/api/projects/{id:guid}/scan")]
    public async Task<IActionResult> Discover(Guid id, [FromBody] DiscoverApisRequest? req, CancellationToken ct) =>
        Ok(await _evaluate.DiscoverAsync(id, req ?? new DiscoverApisRequest(null, null, null, null), ct));

    [Authorize(Policy = "Write")]
    [HttpPost("/api/projects/{id:guid}/evaluate")]
    public async Task<IActionResult> Evaluate(Guid id, [FromBody] EvaluateProjectRequest? req, CancellationToken ct) =>
        Ok(await _evaluate.ExecuteAsync(
            (req ?? new EvaluateProjectRequest(null, null, null, null, null, null, null))
            with { ProjectId = id }, ct));

    [HttpGet("/api/projects/{id:guid}/target-auth")]
    public async Task<IActionResult> GetAuth(Guid id, CancellationToken ct) =>
        Ok(await _runs.GetAuthAsync(id, ct));

    [Authorize(Policy = "Write")]
    [HttpPut("/api/projects/{id:guid}/target-auth")]
    public async Task<IActionResult> PutAuth(Guid id, [FromBody] TargetAuthRequest req, CancellationToken ct) =>
        Ok(await _runs.UpsertAuthAsync(id, req, ct));

    [Authorize(Policy = "Write")]
    [HttpDelete("/api/projects/{id:guid}/target-auth")]
    public async Task<IActionResult> DeleteAuth(Guid id, CancellationToken ct)
    {
        await _runs.DeleteAuthAsync(id, ct);
        return NoContent();
    }

    [Authorize(Policy = "Write")]
    [HttpPost("/api/projects/{id:guid}/runs")]
    public async Task<IActionResult> StartRun(Guid id, [FromBody] StartRunRequest? req, CancellationToken ct)
    {
        try
        {
            var dto = await _runs.StartAsync(id, req ?? new StartRunRequest(), "manually", ct, User.ActorName());
            return Accepted($"/api/runs/{dto.RunId}", dto);
        }
        catch (PipelineException ex) when (ex.StatusCode == 409)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    [HttpGet("/api/projects/{id:guid}/runs")]
    public async Task<IActionResult> ListRuns(Guid id, [FromQuery] int? limit, CancellationToken ct) =>
        Ok(await _runs.ListAsync(id, ct, limit));

    [HttpGet("/api/projects/{id:guid}/response-logs")]
    public async Task<IActionResult> ResponseLogs(Guid id, CancellationToken ct) =>
        Ok(await _runs.ListLogsAsync(id, ct));

    [Authorize(Policy = "Write")]
    [HttpDelete("/api/projects/{id:guid}/response-logs/{logId:guid}")]
    public async Task<IActionResult> DeleteResponseLog(Guid id, Guid logId, CancellationToken ct)
    {
        await _runs.DeleteLogAsync(id, logId, ct);
        return NoContent();
    }
}
