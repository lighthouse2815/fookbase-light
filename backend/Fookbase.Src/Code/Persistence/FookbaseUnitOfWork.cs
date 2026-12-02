using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Fookbase.Api.Persistence;

// Module repositories and ASP.NET Core Identity use the same scoped context.
public sealed class FookbaseUnitOfWork(FookbaseDbContext dbContext)
{
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        dbContext.Database.BeginTransactionAsync(cancellationToken);

    internal void ClearTracking() => dbContext.ChangeTracker.Clear();
}
