using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Media.Repositories;

public sealed class MediaRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, MediaAsset>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<List<ObjectDeletion>> LoadPendingDeletionsAsync(
        DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        dbContext.ObjectDeletions
            .Where(job => job.ProcessedAtUtc == null && job.FailedAtUtc == null && job.NextAttemptAtUtc <= now)
            .OrderBy(job => job.NextAttemptAtUtc).ThenBy(job => job.CreatedAtUtc)
            .Take(limit).ToListAsync(cancellationToken);

    internal Task<List<MediaAsset>> LoadExpiredUploadsAsync(
        DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        dbContext.MediaAssets
            .Where(asset => asset.Status == MediaStatus.PENDING_UPLOAD &&
                asset.UploadExpiresAtUtc != null && asset.UploadExpiresAtUtc <= now)
            .OrderBy(asset => asset.UploadExpiresAtUtc)
            .Take(limit).ToListAsync(cancellationToken);

    internal void AddObjectDeletion(ObjectDeletion item) =>
        dbContext.ObjectDeletions.Add(item);

    internal Task<Guid?> FindClaimableVideoJobIdAsync(
        DateTimeOffset now, DateTimeOffset staleBefore, CancellationToken cancellationToken) =>
        QueryClaimableVideoJobs(now, staleBefore).AsNoTracking()
            .OrderBy(job => job.NextAttemptAtUtc)
            .ThenBy(job => job.CreatedAtUtc)
            .Select(job => (Guid?)job.Id)
            .FirstOrDefaultAsync(cancellationToken);

    internal Task<int> TryClaimVideoJobAsync(
        Guid jobId, DateTimeOffset now, DateTimeOffset staleBefore, CancellationToken cancellationToken) =>
        QueryClaimableVideoJobs(now, staleBefore)
            .Where(job => job.Id == jobId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.Status, MediaProcessingJobStatus.PROCESSING)
                .SetProperty(job => job.AttemptCount, job => job.AttemptCount + 1)
                .SetProperty(job => job.StartedAtUtc, now)
                .SetProperty(job => job.LastError, (string?)null), cancellationToken);

    internal Task<MediaProcessingJob> GetVideoJobForUpdateAsync(Guid jobId, CancellationToken cancellationToken) =>
        dbContext.MediaProcessingJobs.SingleAsync(job => job.Id == jobId, cancellationToken);

    private IQueryable<MediaProcessingJob> QueryClaimableVideoJobs(DateTimeOffset now, DateTimeOffset staleBefore) =>
        dbContext.MediaProcessingJobs.Where(job =>
            (job.Status == MediaProcessingJobStatus.PENDING && job.NextAttemptAtUtc <= now) ||
            (job.Status == MediaProcessingJobStatus.PROCESSING &&
             job.StartedAtUtc != null && job.StartedAtUtc < staleBefore));

    internal Task<MediaAsset?> FindAssetForUpdateAsync(Guid mediaId, CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Id == mediaId, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<MediaAsset?> FindAssetAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.MediaAssets.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == mediaId,
            cancellationToken);

    internal Task LockAssetAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"MediaAssets\" WHERE \"Id\" = {mediaId} FOR UPDATE", cancellationToken);

    internal Task<MediaAsset?> FindReadyImageAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.MediaAssets.AsNoTracking().SingleOrDefaultAsync(asset => asset.Id == mediaId &&
            asset.MediaType == MediaType.IMAGE && asset.Status == MediaStatus.READY && asset.DeletedAtUtc == null,
            cancellationToken);

    internal async Task<bool> HasAdMediaReferenceAsync(Guid mediaId, CancellationToken cancellationToken) =>
        await dbContext.AdBanners.AnyAsync(banner => banner.MediaId == mediaId, cancellationToken) ||
        await dbContext.AdProposals.AnyAsync(proposal => proposal.MediaId == mediaId, cancellationToken);

    internal Task<bool> HasPostAttachmentAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.PostMedia.AsNoTracking()
            .AnyAsync(reference => reference.MediaId == mediaId, cancellationToken);

    internal Task<bool> HasProfileMediaReferenceAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.UserProfiles.AsNoTracking()
            .AnyAsync(profile =>
                profile.AvatarMediaId == mediaId || profile.CoverMediaId == mediaId,
                cancellationToken);

    internal Task<bool> HasActiveGroupReferenceAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.Groups.AsNoTracking()
            .AnyAsync(group => group.CoverMediaId == mediaId && group.DeletedAtUtc == null, cancellationToken);

    internal Task<bool> HasActivePageReferenceAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking()
            .AnyAsync(page => (page.AvatarMediaId == mediaId || page.CoverMediaId == mediaId) && page.DeletedAtUtc == null,
                cancellationToken);

    internal Task<bool> HasMessageAttachmentAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.MessageAttachments.AsNoTracking()
            .AnyAsync(reference => reference.MediaId == mediaId, cancellationToken);

    internal Task<bool> HasConversationPhotoReferenceAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.Conversations.AsNoTracking()
            .AnyAsync(conversation => conversation.PhotoMediaId == mediaId, cancellationToken);

    internal Task<bool> HasActiveStoryReferenceAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.Stories.AsNoTracking()
            .AnyAsync(story => story.MediaId == mediaId && story.DeletedAtUtc == null, cancellationToken);

    internal Task<bool> HasActiveEventReferenceAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.Events.AsNoTracking()
            .AnyAsync(item => item.CoverMediaId == mediaId && item.DeletedAtUtc == null, cancellationToken);

    internal Task<bool> HasAlbumReferenceAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.AlbumMedia.AsNoTracking()
            .AnyAsync(reference => reference.MediaId == mediaId, cancellationToken);

    internal void AddMediaProcessingJob(MediaProcessingJob item) =>
        dbContext.MediaProcessingJobs.Add(item);
}
