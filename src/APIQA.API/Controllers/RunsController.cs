using APIQA.API.Auth;
using APIQA.Application.DTOs;
using APIQA.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace APIQA.API.Controllers;

[ApiController]
[Authorize]
public class RunsController : ControllerBase
{
    private readonly AssessmentRunService _runs;
    public RunsController(AssessmentRunService runs) => _runs = runs;

    [HttpGet("/api/overview")]
    public async Task<IActionResult> Overview(CancellationToken ct) =>
        Ok(await _runs.OverviewAsync(ct));

    [HttpGet("/api/runs/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        Ok(await _runs.GetAsync(id, ct));

    [Authorize(Policy = "Write")]
    [HttpPost("/api/runs/{id:guid}/stop")]
    public async Task<IActionResult> Stop(Guid id, CancellationToken ct) =>
        Ok(await _runs.CancelAsync(id, ct));

    [Authorize(Policy = "Ci")]
    [HttpPost("/api/pipeline/assess")]
    public async Task<IActionResult> PipelineAssess([FromBody] PipelineAssessRequest req, CancellationToken ct)
    {
        try
        {
            var (eval, run) = await _runs.PipelineAssessAsync(req, ct, User.ActorName());
            return Ok(new
            {
                runId = run.RunId,
                projectId = eval.ProjectId,
                score = eval.OverallScore,
                threshold = eval.RecommendedScore,
                thresholdSource = eval.ThresholdSource,
                status = eval.Status,
                verdict = eval.Status,
                uiVerdict = eval.Verdict,
                gateReason = eval.GateReason,
                buildResult = eval.BuildResult,
                passed = eval.Passed,
                subScores = eval.Scores,
                endpointsChecked = eval.EndpointCount,
                endpointsSkipped = eval.EndpointsSkipped,
                endpoints = eval.Endpoints,
                warnings = eval.Warnings,
                notMeasured = eval.NotMeasured
            });
        }
        catch (Domain.Exceptions.PipelineException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, buildResult = ex.BuildResult, passed = false });
        }
        catch (Domain.Exceptions.ValidationException ex)
        {
            return UnprocessableEntity(new { error = ex.Message, buildResult = "ERROR", passed = false });
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { error = ex.Message, buildResult = "ERROR", passed = false });
        }
    }
}
