using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Media.Repositories;

public sealed class MediaRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, MediaAsset>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<MediaAsset?> FindAssetForUpdateAsync(Guid mediaId, CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Id == mediaId, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<MediaAsset?> FindAssetAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.MediaAssets.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == mediaId,
            cancellationToken);

    internal static IQueryable<MediaAsset> ReadyAssets(IQueryable<MediaAsset> assets) =>
        assets.Where(asset => asset.DeletedAtUtc == null &&
            (asset.MediaType == MediaType.IMAGE || asset.DurationMs != null));

    internal Task LockAssetAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"MediaAssets\" WHERE \"Id\" = {mediaId} FOR UPDATE", cancellationToken);

    internal Task LockUploadAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"media-upload:{mediaId:N}"}, 0))", cancellationToken);

    internal Task<MediaAsset?> FindReadyImageAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.MediaAssets.AsNoTracking().SingleOrDefaultAsync(asset => asset.Id == mediaId &&
            asset.MediaType == MediaType.IMAGE && asset.DeletedAtUtc == null,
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
}
