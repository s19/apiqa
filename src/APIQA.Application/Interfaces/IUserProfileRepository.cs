using APIQA.Domain.Entities;

namespace APIQA.Application.Interfaces;

public interface IUserProfileRepository
{
    Task<UserProfile?> FindAsync(string username, CancellationToken ct = default);
    Task<IReadOnlyList<UserProfile>> ListAsync(CancellationToken ct = default);
}
