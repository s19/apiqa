using APIQA.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence;

public sealed record UserNameSeed(
    string Username,
    string? DisplayName,
    string? FullNameRu,
    string? FullNameKz,
    string? ShortNameRu,
    string? ShortNameKz);

public static class UserProfileSeeder
{
    public static async Task EnsureAsync(APIQADbContext db, IEnumerable<UserNameSeed> users, CancellationToken ct = default)
    {
        foreach (var user in users)
        {
            if (string.IsNullOrWhiteSpace(user.Username)) continue;
            var fullRu = First(user.FullNameRu, user.DisplayName, user.Username);
            var fullKz = First(user.FullNameKz, fullRu);
            var shortRu = First(user.ShortNameRu, fullRu);
            var shortKz = First(user.ShortNameKz, shortRu);
            var row = await db.UserProfiles.FirstOrDefaultAsync(x => x.Username == user.Username, ct);
            if (row is null)
            {
                db.UserProfiles.Add(new UserProfile
                {
                    Username = user.Username,
                    FullNameRu = fullRu,
                    FullNameKz = fullKz,
                    ShortNameRu = shortRu,
                    ShortNameKz = shortKz
                });
            }
            else
            {
                row.FullNameRu = fullRu;
                row.FullNameKz = fullKz;
                row.ShortNameRu = shortRu;
                row.ShortNameKz = shortKz;
            }
        }
        await db.SaveChangesAsync(ct);

        var profiles = await db.UserProfiles.ToListAsync(ct);
        var runs = await db.AssessmentRuns.Where(x => x.StartedBy != null).ToListAsync(ct);
        foreach (var run in runs)
        {
            var match = profiles.FirstOrDefault(p => Same(p.Username, run.StartedBy)
                || Same(p.FullNameRu, run.StartedBy)
                || Same(p.FullNameKz, run.StartedBy)
                || Same(p.ShortNameRu, run.StartedBy)
                || Same(p.ShortNameKz, run.StartedBy));
            if (match is not null && !Same(run.StartedBy, match.Username))
                run.StartedBy = match.Username;
        }
        await db.SaveChangesAsync(ct);
    }

    private static string First(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

    private static bool Same(string? left, string? right) =>
        string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
}
