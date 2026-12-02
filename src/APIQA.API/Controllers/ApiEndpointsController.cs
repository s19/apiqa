using APIQA.Application.DTOs;
using APIQA.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace APIQA.API.Controllers;

[ApiController]
[Authorize]
public class ApiEndpointsController : ControllerBase
{
    private readonly EndpointService _svc;
    public ApiEndpointsController(EndpointService svc) => _svc = svc;

    [HttpGet("/api/projects/{projectId:guid}/endpoints")]
    public async Task<IActionResult> List(Guid projectId, CancellationToken ct) =>
        Ok(await _svc.ListAsync(projectId, ct));

    [Authorize(Policy = "Write")]
    [HttpPost("/api/projects/{projectId:guid}/endpoints")]
    public async Task<IActionResult> Create(Guid projectId, [FromBody] CreateEndpointRequest req, CancellationToken ct)
    {
        var dto = await _svc.CreateAsync(projectId, req, ct);
        return Created($"/api/endpoints/{dto.Id}", dto);
    }

    [HttpGet("/api/endpoints/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) => Ok(await _svc.GetAsync(id, ct));

    [Authorize(Policy = "Write")]
    [HttpPut("/api/endpoints/{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEndpointRequest req, CancellationToken ct) =>
        Ok(await _svc.UpdateAsync(id, req, ct));

    [Authorize(Policy = "Write")]
    [HttpDelete("/api/endpoints/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await _svc.DeleteAsync(id, ct);
        return NoContent();
    }
}
