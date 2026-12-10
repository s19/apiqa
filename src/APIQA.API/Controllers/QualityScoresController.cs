using APIQA.Application.DTOs;
using APIQA.Domain.Entities;
using APIQA.Domain.Exceptions;
using APIQA.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace APIQA.API.Controllers;

[ApiController]
[Authorize]
[Route("api/quality-scores")]
public class QualityScoresController : ControllerBase
{
    private readonly APIQADbContext _db;
    public QualityScoresController(APIQADbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        await QualityScoreSeeder.EnsureAsync(_db, ct);
        var rows = await _db.QualityScoreProfiles.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
        return Ok(rows.Select(ToDto));
    }

    [Authorize(Policy = "Write")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] QualityScoreRequest req, CancellationToken ct)
    {
        var row = new QualityScoreProfile();
        await ApplyRequest(row, req, null, ct);
        _db.QualityScoreProfiles.Add(row);
        await _db.SaveChangesAsync(ct);
        return Created($"/api/quality-scores/{row.Id}", ToDto(row));
    }

    [Authorize(Policy = "Write")]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] QualityScoreRequest req, CancellationToken ct)
    {
        var row = await _db.QualityScoreProfiles.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException("набор весов не найден");
        await ApplyRequest(row, req, id, ct);
        var projects = await _db.Projects.Include(p => p.GateConfig)
            .Where(p => p.QualityScoreId == id).ToListAsync(ct);
        foreach (var project in projects)
            CopyWeights(project, row);
        await _db.SaveChangesAsync(ct);
        return Ok(ToDto(row));
    }

    [Authorize(Policy = "Write")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var row = await _db.QualityScoreProfiles.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException("набор весов не найден");
        var projects = await _db.Projects.Include(p => p.GateConfig)
            .Where(p => p.QualityScoreId == id).ToListAsync(ct);
        foreach (var project in projects)
        {
            project.QualityScoreId = null;
            var gate = project.GateConfig ?? QualityGateConfig.Defaults(project.Id);
            QualityGateConfig.ApplyDefaultWeights(gate, project.Environment);
            gate.EnsureValid();
            project.GateConfig ??= gate;
        }
        _db.QualityScoreProfiles.Remove(row);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [Authorize(Policy = "Write")]
    [HttpPut("/api/projects/{projectId:guid}/quality-score")]
    public async Task<IActionResult> Assign(Guid projectId, [FromBody] AssignQualityScoreRequest req, CancellationToken ct)
    {
        var project = await _db.Projects.Include(p => p.GateConfig).FirstOrDefaultAsync(p => p.Id == projectId, ct)
            ?? throw new DomainException("проект не найден");
        if (req.QualityScoreId is null)
        {
            project.QualityScoreId = null;
            var gate = project.GateConfig ?? QualityGateConfig.Defaults(project.Id);
            QualityGateConfig.ApplyDefaultWeights(gate, project.Environment);
            gate.EnsureValid();
            project.GateConfig ??= gate;
        }
        else
        {
            var row = await _db.QualityScoreProfiles.FirstOrDefaultAsync(x => x.Id == req.QualityScoreId, ct)
                ?? throw new DomainException("набор весов не найден");
            project.QualityScoreId = row.Id;
            CopyWeights(project, row);
        }
        project.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Ok(new { projectId = project.Id, qualityScoreId = project.QualityScoreId });
    }

    private async Task ApplyRequest(QualityScoreProfile row, QualityScoreRequest req, Guid? currentId, CancellationToken ct)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > 255)
            throw new ValidationException("Укажите название набора весов.");
        var taken = await _db.QualityScoreProfiles.AnyAsync(
            x => x.Name == name && (currentId == null || x.Id != currentId), ct);
        if (taken)
            throw new ValidationException("Название набора весов должно быть уникальным.");
        if (req.Weights is null)
            throw new ValidationException("Укажите веса характеристик.");
        var probe = QualityGateConfig.Defaults(Guid.Empty);
        req.Weights.ApplyTo(probe);
        probe.EnsureValid();
        row.Name = name;
        row.WeightPerf = req.Weights.Performance;
        row.WeightRel = req.Weights.Reliability;
        row.WeightScal = req.Weights.Scalability;
        row.WeightFunc = req.Weights.Functional;
        row.WeightSec = req.Weights.Security;
        row.WeightComp = req.Weights.Compatibility;
        row.WeightDoc = req.Weights.Documentation;
        row.WeightPort = req.Weights.Portability;
        row.UpdatedAt = DateTime.UtcNow;
    }

    private static void CopyWeights(Project project, QualityScoreProfile source) =>
        CopyWeights(project, source.WeightPerf, source.WeightRel, source.WeightScal, source.WeightFunc,
            source.WeightSec, source.WeightComp, source.WeightDoc, source.WeightPort);

    private static void CopyWeights(Project project, QualityGateConfig source) =>
        CopyWeights(project, source.WeightPerf, source.WeightRel, source.WeightScal, source.WeightFunc,
            source.WeightSec, source.WeightComp, source.WeightDoc, source.WeightPort);

    private static void CopyWeights(Project project, double perf, double rel, double scal, double func,
        double sec, double comp, double doc, double port)
    {
        var gate = project.GateConfig ?? QualityGateConfig.Defaults(project.Id);
        gate.WeightPerf = perf;
        gate.WeightRel = rel;
        gate.WeightScal = scal;
        gate.WeightFunc = func;
        gate.WeightSec = sec;
        gate.WeightComp = comp;
        gate.WeightDoc = doc;
        gate.WeightPort = port;
        gate.UpdatedAt = DateTime.UtcNow;
        gate.EnsureValid();
        project.GateConfig ??= gate;
    }

    private static QualityScoreDto ToDto(QualityScoreProfile row) => new(
        row.Id, row.Name,
        new ScoreWeightsDto(row.WeightPerf, row.WeightRel, row.WeightScal, row.WeightFunc,
            row.WeightSec, row.WeightComp, row.WeightDoc, row.WeightPort),
        row.UpdatedAt);
}

public static class QualityScoreSeeder
{
    public static async Task EnsureAsync(APIQADbContext db, CancellationToken ct = default)
    {
        await EnsureProfileAsync(db, QualityGateConfig.ExternalProfileName, internalNetwork: false, ct);
        await EnsureProfileAsync(db, QualityGateConfig.InternalProfileName, internalNetwork: true, ct);
        await db.SaveChangesAsync(ct);
    }

    public static async Task AssignForNewProjectAsync(
        APIQADbContext db, Guid projectId, string? environment, CancellationToken ct)
    {
        await EnsureAsync(db, ct);
        var name = QualityGateConfig.IsInternal(environment)
            ? QualityGateConfig.InternalProfileName
            : QualityGateConfig.ExternalProfileName;
        var profile = await db.QualityScoreProfiles.FirstOrDefaultAsync(x => x.Name == name, ct);
        if (profile is null) return;
        var project = await db.Projects.Include(p => p.GateConfig).FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null) return;
        project.QualityScoreId = profile.Id;
        var gate = project.GateConfig ?? QualityGateConfig.Defaults(project.Id);
        QualityGateConfig.ApplyDefaultWeights(gate, environment);
        gate.EnsureValid();
        project.GateConfig ??= gate;
        project.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static async Task EnsureProfileAsync(APIQADbContext db, string name, bool internalNetwork, CancellationToken ct)
    {
        if (await db.QualityScoreProfiles.AnyAsync(x => x.Name == name, ct)) return;
        var row = new QualityScoreProfile { Name = name };
        var gate = QualityGateConfig.Defaults(Guid.Empty);
        QualityGateConfig.ApplyDefaultWeights(gate, internalNetwork ? "internal" : "external");
        row.WeightPerf = gate.WeightPerf;
        row.WeightRel = gate.WeightRel;
        row.WeightScal = gate.WeightScal;
        row.WeightFunc = gate.WeightFunc;
        row.WeightSec = gate.WeightSec;
        row.WeightComp = gate.WeightComp;
        row.WeightDoc = gate.WeightDoc;
        row.WeightPort = gate.WeightPort;
        db.QualityScoreProfiles.Add(row);
    }
}
