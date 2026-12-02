using Fookbase.Api.Modules.Posts.Common;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Shared.Common;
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

    public async Task<ApplicationResult> SavePostAsync(
        Guid actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var viewer = await postAccess.CreateViewerContextAsync(actorUserId, cancellationToken);
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewNonEventPostAsync(post, viewer, cancellationToken))
        {
            return ApplicationResult.Failure(new ApplicationError(
                "post_not_found", "The post was not found.", ApplicationErrorType.NOT_FOUND));
        }

        var alreadySaved = await repository.IsPostSavedAsync(actorUserId, postId, cancellationToken);
        if (alreadySaved)
        {
            return ApplicationResult.Success();
        }

        await repository.InsertAsync(
            new PostSave(actorUserId, postId, timeProvider.GetUtcNow()), cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult> RemoveSavedPostAsync(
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

        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult<SavedPostsPageResponse>> GetSavedPostsAsync(
        Guid actorUserId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > MaximumPageSize)
        {
            return Validation(
                "invalid_saved_limit", $"Limit must be between 1 and {MaximumPageSize}.");
        }

        SavedCursor? cursor;
        try
        {
            cursor = SocialInteractionsCursor.Decode<SavedCursor>(protectionProvider, cursorValue, actorUserId, "saved");
        }
        catch (FormatException)
        {
            return Validation("invalid_saved_cursor", "The saved cursor is invalid.");
        }

        var viewer = await postAccess.CreateViewerContextAsync(actorUserId, cancellationToken);
        var visible = new List<PostSave>(limit + 1);
        var scanCursor = cursor;
        while (visible.Count <= limit)
        {
            var query = await repository.QuerySavedPostsAsync(actorUserId);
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
        return ApplicationResult<SavedPostsPageResponse>.Success(new(
            await postResponses.LoadResponsesAsync(items.Select(save => save.Post).ToArray(), actorUserId, cancellationToken),
            nextCursor));
    }

    private static ApplicationResult<SavedPostsPageResponse> Validation(string code, string message) =>
        ApplicationResult<SavedPostsPageResponse>.Failure(new ApplicationError(code, message, ApplicationErrorType.VALIDATION));

    private sealed record SavedCursor(DateTimeOffset SavedAtUtc, Guid PostId);
}
