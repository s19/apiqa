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
[Route("api/quality-thresholds")]
public class QualityThresholdsController : ControllerBase
{
    private readonly APIQADbContext _db;
    public QualityThresholdsController(APIQADbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        await QualityThresholdSeeder.EnsureAsync(_db, ct);
        var rows = await _db.QualityThresholdProfiles.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
        return Ok(rows.Select(ToDto));
    }

    [Authorize(Policy = "Write")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] QualityThresholdRequest req, CancellationToken ct)
    {
        var row = new QualityThresholdProfile();
        await ApplyRequest(row, req, null, ct);
        _db.QualityThresholdProfiles.Add(row);
        await _db.SaveChangesAsync(ct);
        return Created($"/api/quality-thresholds/{row.Id}", ToDto(row));
    }

    [Authorize(Policy = "Write")]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] QualityThresholdRequest req, CancellationToken ct)
    {
        var row = await _db.QualityThresholdProfiles.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException("порог качества не найден");
        await ApplyRequest(row, req, id, ct);
        var projects = await _db.Projects.Include(p => p.GateConfig)
            .Where(p => p.QualityThresholdId == id).ToListAsync(ct);
        foreach (var project in projects)
            Copy(project, row);
        await _db.SaveChangesAsync(ct);
        return Ok(ToDto(row));
    }

    [Authorize(Policy = "Write")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var row = await _db.QualityThresholdProfiles.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException("порог качества не найден");
        var projects = await _db.Projects.Include(p => p.GateConfig)
            .Where(p => p.QualityThresholdId == id).ToListAsync(ct);
        foreach (var project in projects)
        {
            project.QualityThresholdId = null;
            if (project.GateConfig is not null)
                Copy(project, QualityGateConfig.Defaults(Guid.Empty));
        }
        _db.QualityThresholdProfiles.Remove(row);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [Authorize(Policy = "Write")]
    [HttpPut("/api/projects/{projectId:guid}/quality-threshold")]
    public async Task<IActionResult> Assign(Guid projectId, [FromBody] AssignQualityThresholdRequest req, CancellationToken ct)
    {
        await QualityThresholdStore.AssignAsync(_db, projectId, req.QualityThresholdId, ct);
        return Ok(new { projectId, qualityThresholdId = req.QualityThresholdId });
    }

    private async Task ApplyRequest(QualityThresholdProfile row, QualityThresholdRequest req, Guid? currentId, CancellationToken ct)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > 255)
            throw new ValidationException("Укажите название порога качества.");
        var taken = await _db.QualityThresholdProfiles.AnyAsync(
            x => x.Name == name && (currentId == null || x.Id != currentId), ct);
        if (taken)
            throw new ValidationException("Название порога качества должно быть уникальным.");
        row.Name = name;
        row.PassThreshold = req.PassThreshold ?? row.PassThreshold;
        row.WarnThreshold = req.WarnThreshold ?? QualityGateConfig.DefaultWarnFor(row.PassThreshold);
        row.MinSecurityScore = req.MinSecurityScore ?? row.MinSecurityScore;
        row.SlaP95Ms = req.SlaP95Ms ?? row.SlaP95Ms;
        row.SlaP50Ms = req.SlaP50Ms ?? row.SlaP50Ms;
        row.TargetRps = req.TargetRps ?? row.TargetRps;
        row.UpdatedAt = DateTime.UtcNow;
        var probe = QualityGateConfig.Defaults(Guid.Empty);
        Copy(probe, row);
        probe.EnsureValid();
    }

    internal static void Copy(Project project, QualityThresholdProfile source)
    {
        var gate = project.GateConfig ?? QualityGateConfig.Defaults(project.Id);
        Copy(gate, source);
        project.GateConfig ??= gate;
    }

    internal static void Copy(Project project, QualityGateConfig source)
    {
        var gate = project.GateConfig ?? QualityGateConfig.Defaults(project.Id);
        gate.PassThreshold = source.PassThreshold;
        gate.WarnThreshold = source.WarnThreshold;
        gate.MinSecurityScore = source.MinSecurityScore;
        gate.SlaP95Ms = source.SlaP95Ms;
        gate.SlaP50Ms = source.SlaP50Ms;
        gate.TargetRps = source.TargetRps;
        gate.UpdatedAt = DateTime.UtcNow;
        gate.EnsureValid();
        project.GateConfig ??= gate;
    }

    private static void Copy(QualityGateConfig gate, QualityThresholdProfile source)
    {
        gate.PassThreshold = source.PassThreshold;
        gate.WarnThreshold = source.WarnThreshold;
        gate.MinSecurityScore = source.MinSecurityScore;
        gate.SlaP95Ms = source.SlaP95Ms;
        gate.SlaP50Ms = source.SlaP50Ms;
        gate.TargetRps = source.TargetRps;
        gate.UpdatedAt = DateTime.UtcNow;
    }

    private static QualityThresholdDto ToDto(QualityThresholdProfile row) => new(
        row.Id, row.Name, row.PassThreshold, row.WarnThreshold, row.MinSecurityScore,
        row.SlaP95Ms, row.SlaP50Ms, row.TargetRps, row.UpdatedAt);
}

public static class QualityThresholdStore
{
    public static async Task AssignAsync(APIQADbContext db, Guid projectId, Guid? thresholdId, CancellationToken ct)
    {
        var project = await db.Projects.Include(p => p.GateConfig).FirstOrDefaultAsync(p => p.Id == projectId, ct)
            ?? throw new DomainException("проект не найден");
        if (thresholdId is null)
        {
            project.QualityThresholdId = null;
            QualityThresholdsController.Copy(project, QualityGateConfig.Defaults(Guid.Empty));
        }
        else
        {
            var row = await db.QualityThresholdProfiles.FirstOrDefaultAsync(x => x.Id == thresholdId, ct)
                ?? throw new DomainException("порог качества не найден");
            project.QualityThresholdId = row.Id;
            QualityThresholdsController.Copy(project, row);
        }
        await EnsureGateInsertAsync(db, project, ct);
        project.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static async Task EnsureGateInsertAsync(APIQADbContext db, Project project, CancellationToken ct)
    {
        if (project.GateConfig is null) return;
        var entry = db.Entry(project.GateConfig);
        if (entry.State == EntityState.Added) return;
        if (entry.State == EntityState.Detached)
        {
            db.QualityGateConfigs.Add(project.GateConfig);
            return;
        }
        if (entry.State == EntityState.Modified && await entry.GetDatabaseValuesAsync(ct) is null)
            entry.State = EntityState.Added;
    }
}

public static class QualityThresholdSeeder
{
    public static async Task EnsureAsync(APIQADbContext db, CancellationToken ct = default)
    {
        if (!await db.QualityThresholdProfiles.AnyAsync(x => x.Name == "Стандарт", ct))
        {
            var defaults = QualityGateConfig.Defaults(Guid.Empty);
            db.QualityThresholdProfiles.Add(new QualityThresholdProfile
            {
                Name = "Стандарт",
                PassThreshold = defaults.PassThreshold,
                WarnThreshold = defaults.WarnThreshold,
                MinSecurityScore = defaults.MinSecurityScore,
                SlaP95Ms = defaults.SlaP95Ms,
                SlaP50Ms = defaults.SlaP50Ms,
                TargetRps = defaults.TargetRps
            });
        }
        var defaultsForInternal = QualityGateConfig.Defaults(Guid.Empty);
        var internalProfile = await db.QualityThresholdProfiles
            .FirstOrDefaultAsync(x => x.Name == QualityGateConfig.InternalProfileName, ct);
        if (internalProfile is null)
        {
            internalProfile = new QualityThresholdProfile
            {
                Name = QualityGateConfig.InternalProfileName,
                PassThreshold = QualityGateConfig.InternalPass,
                WarnThreshold = QualityGateConfig.InternalWarn,
                MinSecurityScore = defaultsForInternal.MinSecurityScore,
                SlaP95Ms = defaultsForInternal.SlaP95Ms,
                SlaP50Ms = defaultsForInternal.SlaP50Ms,
                TargetRps = defaultsForInternal.TargetRps
            };
            db.QualityThresholdProfiles.Add(internalProfile);
        }
        else if (internalProfile.PassThreshold != QualityGateConfig.InternalPass
                 || internalProfile.WarnThreshold != QualityGateConfig.InternalWarn)
        {
            internalProfile.PassThreshold = QualityGateConfig.InternalPass;
            internalProfile.WarnThreshold = QualityGateConfig.InternalWarn;
            internalProfile.UpdatedAt = DateTime.UtcNow;
            var assigned = await db.Projects.Include(p => p.GateConfig)
                .Where(p => p.QualityThresholdId == internalProfile.Id)
                .ToListAsync(ct);
            foreach (var project in assigned)
                QualityThresholdsController.Copy(project, internalProfile);
        }
        await db.SaveChangesAsync(ct);
    }

    public static async Task AssignForNewProjectAsync(
        APIQADbContext db, Guid projectId, string? environment, Guid? chosenThresholdId, CancellationToken ct)
    {
        if (chosenThresholdId is Guid chosen)
        {
            await QualityThresholdStore.AssignAsync(db, projectId, chosen, ct);
            return;
        }
        if (!QualityGateConfig.IsInternal(environment)) return;
        await EnsureAsync(db, ct);
        var profileId = await db.QualityThresholdProfiles
            .Where(x => x.Name == QualityGateConfig.InternalProfileName)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(ct);
        if (profileId is Guid id)
            await QualityThresholdStore.AssignAsync(db, projectId, id, ct);
    }
}
