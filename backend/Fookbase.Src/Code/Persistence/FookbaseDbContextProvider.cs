using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Persistence;

public sealed class FookbaseDbContextProvider(FookbaseDbContext dbContext)
    : IDbContextProvider<FookbaseDbContext>
{
    // Query composition and ABP persistence use the same scoped context.
    internal FookbaseDbContext Context { get; } = dbContext;

    [Obsolete("Use GetDbContextAsync instead.")]
    public FookbaseDbContext GetDbContext() => Context;

    public Task<FookbaseDbContext> GetDbContextAsync() => Task.FromResult(Context);
}
