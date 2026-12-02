using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Media.Config;
using Fookbase.Api.Modules.Media.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Media.Background;

internal sealed class PendingUploadCleanupWorker(
    IServiceScopeFactory scopeFactory, MediaOptions options, TimeProvider timeProvider,
    ILogger<PendingUploadCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var repository = scope.ServiceProvider.GetRequiredService<MediaRepository>();
                var unitOfWork = scope.ServiceProvider.GetRequiredService<FookbaseUnitOfWork>();
                var now = timeProvider.GetUtcNow();
                var assets = await repository.LoadExpiredUploadsAsync(now, options.CleanupBatchSize, stoppingToken);
                foreach (var asset in assets)
                {
                    if (asset.MarkFailed())
                        repository.AddObjectDeletion(new ObjectDeletion(Guid.NewGuid(), asset.Id, asset.ObjectKey, now));
                }
                if (assets.Count > 0) await unitOfWork.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Expired upload cleanup failed; it will retry.");
            }
            await Task.Delay(TimeSpan.FromSeconds(options.CleanupIntervalSeconds), timeProvider, stoppingToken);
        }
    }
}
