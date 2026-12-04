using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace APIQA.Infrastructure.Persistence.Repositories;

public class UserProfileRepository : IUserProfileRepository
{
    private readonly APIQADbContext _db;
    public UserProfileRepository(APIQADbContext db) => _db = db;

    public Task<UserProfile?> FindAsync(string username, CancellationToken ct = default) =>
        _db.UserProfiles.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Username.ToLower() == username.ToLower(), ct);

    public async Task<IReadOnlyList<UserProfile>> ListAsync(CancellationToken ct = default) =>
        await _db.UserProfiles.AsNoTracking().ToListAsync(ct);
}
