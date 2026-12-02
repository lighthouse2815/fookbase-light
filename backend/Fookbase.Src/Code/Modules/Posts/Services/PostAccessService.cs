using Fookbase.Api.Modules.Events.Services;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostAccessService(
    PostsRepository repository,
    RelationshipQueryService relationshipQueries,
    GroupPostAccessService groupPostAccessService,
    PagePostAccessService pagePostAccessService,
    EventAccessService eventPostAccessService)
{
    internal async Task<IQueryable<Post>> VisiblePostsAsync(PostViewerContext? viewer)
    {
        var source = await repository.QueryPostsAsync();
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
            return await eventPostAccessService.ApplyDirectAccess(await repository.QueryPostsAsync(), viewer)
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
        var relationships = await relationshipQueries.GetAccessSnapshotAsync(userId, cancellationToken);
        return new PostViewerContext(userId, relationships.FriendUserIds, relationships.BlockedUserIds);
    }

    internal async Task<PostsServiceError> GetInteractionAccessErrorAsync(
        PostViewerContext actor,
        Post post,
        CancellationToken cancellationToken)
    {
        if (post.ContainerType == PostContainerType.GROUP)
        {
            if (actor.BlockedUserIds.Contains(post.AuthorUserId))
            {
                return PostsServiceError.RELATIONSHIP_BLOCKED;
            }

            return await groupPostAccessService.CanParticipateAsync(post, actor, cancellationToken)
                ? PostsServiceError.NONE
                : PostsServiceError.FORBIDDEN;
        }

        if (post.ContainerType == PostContainerType.PAGE)
        {
            return await pagePostAccessService.CanParticipateAsync(post, actor, cancellationToken)
                ? PostsServiceError.NONE
                : PostsServiceError.FORBIDDEN;
        }

        if (post.ContainerType == PostContainerType.EVENT)
        {
            var item = await repository.FindEventAsync(post.ContainerId, cancellationToken);
            return item is not null && await eventPostAccessService.CanPostAsync(item, actor.UserId, cancellationToken)
                ? PostsServiceError.NONE : PostsServiceError.FORBIDDEN;
        }

        if (actor.UserId == post.AuthorUserId)
        {
            return PostsServiceError.NONE;
        }

        if (actor.BlockedUserIds.Contains(post.AuthorUserId))
        {
            return PostsServiceError.RELATIONSHIP_BLOCKED;
        }

        if (post.Privacy == PostPrivacy.PUBLIC)
        {
            return PostsServiceError.NONE;
        }

        if (post.Privacy == PostPrivacy.FRIENDS &&
            actor.FriendUserIds.Contains(post.AuthorUserId))
        {
            return PostsServiceError.NONE;
        }

        return PostsServiceError.FORBIDDEN;
    }
}

public sealed record PostViewerContext(
    Guid UserId,
    IReadOnlySet<Guid> FriendUserIds,
    IReadOnlySet<Guid> BlockedUserIds);
