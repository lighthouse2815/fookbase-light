using Fookbase.Api.Modules.Ai.Config;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Ai.Services;

public sealed class AiImageIndexWorker(
    IServiceScopeFactory scopeFactory,
    AiChatOptions options,
    ILogger<AiImageIndexWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled || !options.ImageSearch.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                // Drain the backlog instead of waiting another 30 seconds after every five images.
                while (await IndexBatchAsync(stoppingToken))
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Image indexing batch failed; will retry later.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<bool> IndexBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FookbaseDbContext>();
        var embeddingService = scope.ServiceProvider.GetRequiredService<AiImageEmbeddingService>();
        var key = options.ImageSearch.IndexKey;
        var now = DateTimeOffset.UtcNow;
        var assets = await db.MediaAssets.AsNoTracking()
            .Where(asset => asset.DeletedAtUtc == null && asset.MediaType == MediaType.IMAGE &&
                (asset.ImageEmbedding == null || asset.ImageEmbeddingModel != key) &&
                (asset.ImageEmbeddingRetryAtUtc == null || asset.ImageEmbeddingRetryAtUtc <= now) &&
                db.PostMedia.Any(reference => reference.MediaId == asset.Id &&
                    reference.Post.DeletedAtUtc == null && reference.Post.PostType == PostType.STANDARD))
            .OrderBy(asset => asset.CreatedAtUtc).ThenBy(asset => asset.Id)
            .Take(5).ToListAsync(cancellationToken);

        foreach (var asset in assets)
        {
            // A short database lease prevents multiple API instances indexing the same image together.
            now = DateTimeOffset.UtcNow;
            var leaseUntil = now.AddMinutes(5);
            var claimed = await db.MediaAssets.Where(item => item.Id == asset.Id && item.DeletedAtUtc == null &&
                    (item.ImageEmbedding == null || item.ImageEmbeddingModel != key) &&
                    (item.ImageEmbeddingRetryAtUtc == null || item.ImageEmbeddingRetryAtUtc <= now))
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.ImageEmbeddingRetryAtUtc, leaseUntil), cancellationToken);
            if (claimed == 0) continue;

            try
            {
                var embedding = await embeddingService.CreateAsync(asset, cancellationToken);
                await db.MediaAssets.Where(item => item.Id == asset.Id && item.DeletedAtUtc == null &&
                        item.ImageEmbeddingRetryAtUtc == leaseUntil)
                    .ExecuteUpdateAsync(update => update
                        .SetProperty(item => item.ImageEmbedding, embedding)
                        .SetProperty(item => item.ImageEmbeddingModel, key)
                        .SetProperty(item => item.ImageEmbeddingRetryAtUtc, (DateTimeOffset?)null), cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Could not index image {MediaId}; will retry later.", asset.Id);
                var retryAt = DateTimeOffset.UtcNow.AddMinutes(15);
                await db.MediaAssets.Where(item => item.Id == asset.Id && item.ImageEmbeddingRetryAtUtc == leaseUntil)
                    .ExecuteUpdateAsync(update => update.SetProperty(item => item.ImageEmbeddingRetryAtUtc, retryAt), cancellationToken);
                // Provider outages or quota limits should not generate a burst of failed calls.
                return false;
            }
        }

        return assets.Count == 5;
    }
}
