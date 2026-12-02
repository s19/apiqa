using APIQA.Application.Interfaces;

namespace APIQA.Infrastructure.Persistence;

public class UnitOfWork : IUnitOfWork
{
    private readonly APIQADbContext _db;
    public UnitOfWork(APIQADbContext db) => _db = db;
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);
}
