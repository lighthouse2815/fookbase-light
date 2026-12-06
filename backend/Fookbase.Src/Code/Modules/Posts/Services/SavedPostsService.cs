using Fookbase.Api.Modules.Posts.Common;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class SavedPostsService(
    SavedPostsRepository repository,
    PostsRepository postsRepository,
    PostAccessService postAccess,
    PostResponseLoader postResponses,
    FookbaseUnitOfWork unitOfWork,
    IDataProtectionProvider protectionProvider,
    TimeProvider timeProvider)
{
    public const int DefaultPageSize = 20;
    private const int MaximumPageSize = 50;

    public async Task SavePostAsync(
        Guid actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var viewer = await postAccess.CreateViewerContextAsync(actorUserId, cancellationToken);
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewNonEventPostAsync(post, viewer, cancellationToken))
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        var alreadySaved = await repository.IsPostSavedAsync(actorUserId, postId, cancellationToken);
        if (alreadySaved)
        {
            return;
        }

        await repository.InsertAsync(
            new PostSave(actorUserId, postId, timeProvider.GetUtcNow()), cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveSavedPostAsync(
        Guid actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var save = await repository.FindPostSaveForUpdateAsync(actorUserId, postId, cancellationToken);
        if (save is not null)
        {
            await repository.DeleteAsync(save, cancellationToken: cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<SavedPostsPageResponse> GetSavedPostsAsync(
        Guid actorUserId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > MaximumPageSize)
        {
            throw new BusinessException(ErrorCode.INVALID_SAVED_LIMIT with
            {
                Message = $"Số bài viết mỗi trang phải từ 1 đến {MaximumPageSize}."
            });
        }

        SavedCursor? cursor;
        try
        {
            cursor = SocialInteractionsCursor.Decode<SavedCursor>(protectionProvider, cursorValue, actorUserId, "saved");
        }
        catch (FormatException)
        {
            throw new BusinessException(ErrorCode.INVALID_SAVED_CURSOR);
        }

        var viewer = await postAccess.CreateViewerContextAsync(actorUserId, cancellationToken);
        var visible = new List<PostSave>(limit + 1);
        var scanCursor = cursor;
        while (visible.Count <= limit)
        {
            var query = repository.QuerySavedPosts(actorUserId);
            if (scanCursor is not null)
            {
                query = query.Where(item => item.SavedAtUtc < scanCursor.SavedAtUtc ||
                    item.SavedAtUtc == scanCursor.SavedAtUtc && item.PostId.CompareTo(scanCursor.PostId) < 0);
            }

            var candidates = await query
                .OrderByDescending(item => item.SavedAtUtc)
                .ThenByDescending(item => item.PostId)
                .Take(MaximumPageSize * 2)
                .ToListAsync(cancellationToken);
            if (candidates.Count == 0)
            {
                break;
            }

            foreach (var candidate in candidates)
            {
                scanCursor = new SavedCursor(candidate.SavedAtUtc, candidate.PostId);
                if (await postAccess.CanViewNonEventPostAsync(candidate.Post, viewer, cancellationToken))
                {
                    visible.Add(candidate);
                    if (visible.Count > limit)
                    {
                        break;
                    }
                }
            }

            if (visible.Count > limit || candidates.Count < MaximumPageSize * 2)
            {
                break;
            }
        }

        var items = visible.Take(limit).ToList();
        var nextCursor = visible.Count > limit
            ? SocialInteractionsCursor.Encode(
                protectionProvider,
                new SavedCursor(items[^1].SavedAtUtc, items[^1].PostId),
                actorUserId,
                "saved")
            : null;
        return new(
            await postResponses.LoadResponsesAsync(items.Select(save => save.Post).ToArray(), actorUserId, cancellationToken),
            nextCursor);
    }

    private sealed record SavedCursor(DateTimeOffset SavedAtUtc, Guid PostId);
}
