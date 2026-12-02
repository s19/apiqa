using APIQA.Application.DTOs;
using APIQA.Domain.Entities;
using APIQA.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace APIQA.API.Controllers;

[ApiController]
[Authorize]
[Route("api/criteria")]
public class CriteriaController : ControllerBase
{
    private readonly APIQADbContext _db;
    public CriteriaController(APIQADbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        await AssessmentCriterionSeeder.EnsureAsync(_db, ct);
        var rows = await _db.AssessmentCriteria.AsNoTracking().ToListAsync(ct);
        var byKey = rows.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        return Ok(AssessmentCriterion.Defaults.Select(d =>
        {
            byKey.TryGetValue(d.Key, out var row);
            return new CriterionDto(d.Key, row?.Visible ?? true, row is { Weight: > 0 } ? row.Weight : d.Weight);
        }));
    }

    [Authorize(Policy = "Admin")]
    [HttpPut("{key}")]
    public async Task<IActionResult> SetVisible(string key, [FromBody] UpdateCriterionRequest req, CancellationToken ct)
    {
        if (!AssessmentCriterion.KnownKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
            return NotFound(new { error = "unknown_criterion" });

        await AssessmentCriterionSeeder.EnsureAsync(_db, ct);
        var row = await _db.AssessmentCriteria.FirstOrDefaultAsync(x => x.Key == key, ct);
        if (row is null)
        {
            row = new AssessmentCriterion { Key = key, Visible = req.Visible, Weight = AssessmentCriterion.DefaultWeight(key) };
            _db.AssessmentCriteria.Add(row);
        }
        else
        {
            row.Visible = req.Visible;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new CriterionDto(row.Key, row.Visible, row.Weight > 0 ? row.Weight : AssessmentCriterion.DefaultWeight(row.Key)));
    }
}

public static class AssessmentCriterionSeeder
{
    public static async Task EnsureAsync(APIQADbContext db, CancellationToken ct = default)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS assessment_criteria (
                key varchar(64) PRIMARY KEY,
                visible boolean NOT NULL DEFAULT TRUE,
                weight double precision NOT NULL DEFAULT 0
            );
            ALTER TABLE assessment_criteria ADD COLUMN IF NOT EXISTS weight double precision NOT NULL DEFAULT 0;
            """, ct);

        var existing = await db.AssessmentCriteria.ToListAsync(ct);
        foreach (var (key, weight) in AssessmentCriterion.Defaults)
        {
            var row = existing.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
            if (row is null)
            {
                db.AssessmentCriteria.Add(new AssessmentCriterion { Key = key, Visible = true, Weight = weight });
                continue;
            }
            row.Weight = weight;
        }

        if (db.ChangeTracker.HasChanges())
            await db.SaveChangesAsync(ct);
    }
}
