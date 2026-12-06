using Fookbase.Api.Modules.Events.Services;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostAccessService(
    PostsRepository repository,
    UserBlockService userBlockService,
    GroupPostAccessService groupPostAccessService,
    PagePostAccessService pagePostAccessService,
    EventAccessService eventPostAccessService)
{
    internal IQueryable<Post> VisiblePosts(PostViewerContext? viewer)
    {
        var source = repository.QueryPosts();
        return VisibleNonEventPosts(source, viewer)
            .Concat(eventPostAccessService.ApplyDirectAccess(source, viewer))
            .Where(post => post.PostType == PostType.STANDARD);
    }

    internal IQueryable<Post> VisibleNonEventPosts(IQueryable<Post> source, PostViewerContext? viewer) =>
        PostVisibility.ApplyDirectAccess(source, viewer)
            .Concat(groupPostAccessService.ApplyDirectAccess(source, viewer))
            .Concat(pagePostAccessService.ApplyPublishedAccess(source));

    public async Task<bool> CanViewPostAsync(
        Post post,
        PostViewerContext? viewer,
        CancellationToken cancellationToken)
    {
        if (post.ContainerType == PostContainerType.EVENT)
        {
            return await eventPostAccessService.ApplyDirectAccess(repository.QueryPosts(), viewer)
                .AnyAsync(item => item.Id == post.Id, cancellationToken);
        }

        return await CanViewNonEventPostAsync(post, viewer, cancellationToken);
    }

    internal Task<bool> CanViewNonEventPostAsync(
        Post post,
        PostViewerContext? viewer,
        CancellationToken cancellationToken) =>
        post.ContainerType switch
        {
            PostContainerType.GROUP => groupPostAccessService.CanAccessPostAsync(post, viewer, cancellationToken),
            PostContainerType.PAGE => pagePostAccessService.CanAccessPostAsync(post, viewer, cancellationToken),
            _ => Task.FromResult(PostVisibility.CanDirectlyAccess(post, viewer))
        };

    internal async Task<PostViewerContext> CreateViewerContextAsync(Guid userId, CancellationToken cancellationToken)
    {
        var relationships = await userBlockService.GetAccessSnapshotAsync(userId, cancellationToken);
        return new PostViewerContext(userId, relationships.FriendUserIds, relationships.BlockedUserIds);
    }

    internal async Task EnsureInteractionAccessAsync(
        PostViewerContext actor,
        Post post,
        CancellationToken cancellationToken)
    {
        if (post.ContainerType == PostContainerType.GROUP)
        {
            if (actor.BlockedUserIds.Contains(post.AuthorUserId))
            {
                throw new BusinessException(ErrorCode.RELATIONSHIP_BLOCKED);
            }

            if (!await groupPostAccessService.CanParticipateAsync(post, actor, cancellationToken))
            {
                throw new BusinessException(ErrorCode.FORBIDDEN);
            }

            return;
        }

        if (post.ContainerType == PostContainerType.PAGE)
        {
            if (!await pagePostAccessService.CanParticipateAsync(post, actor, cancellationToken))
            {
                throw new BusinessException(ErrorCode.FORBIDDEN);
            }

            return;
        }

        if (post.ContainerType == PostContainerType.EVENT)
        {
            var item = await repository.FindEventAsync(post.ContainerId, cancellationToken);
            if (item is null || !await eventPostAccessService.CanPostAsync(item, actor.UserId, cancellationToken))
            {
                throw new BusinessException(ErrorCode.FORBIDDEN);
            }

            return;
        }

        if (actor.UserId == post.AuthorUserId)
        {
            return;
        }

        if (actor.BlockedUserIds.Contains(post.AuthorUserId))
        {
            throw new BusinessException(ErrorCode.RELATIONSHIP_BLOCKED);
        }

        if (post.Privacy == PostPrivacy.PUBLIC ||
            (post.Privacy == PostPrivacy.FRIENDS && actor.FriendUserIds.Contains(post.AuthorUserId)))
        {
            return;
        }

        throw new BusinessException(ErrorCode.FORBIDDEN);
    }
}

public sealed record PostViewerContext(
    Guid UserId,
    IReadOnlySet<Guid> FriendUserIds,
    IReadOnlySet<Guid> BlockedUserIds);
