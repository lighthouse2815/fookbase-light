using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostSharesService(
    IRepository<PostShare> repository,
    PostsRepository postsRepository,
    PostAccessService postAccess,
    PostResponseLoader postResponses,
    GroupPostAccessService groupPostAccessService,
    PagePostAccessService pagePostAccessService,
    NotificationService notificationService,
    FookbaseUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<PostShareResponse> SharePostAsync(
        Guid actorUserId,
        Guid originalPostId,
        CreatePostShareRequest request,
        CancellationToken cancellationToken = default)
    {
        var destinationTypeValue = request.DestinationType;
        var destinationId = request.DestinationId;
        var caption = request.Caption;

        if (!Enum.TryParse<PostShareDestinationType>(destinationTypeValue, true, out var destinationType) ||
            !Enum.IsDefined(destinationType) || destinationId == Guid.Empty)
        {
            throw new BusinessException(ErrorCode.INVALID_SHARE_DESTINATION);
        }

        if (caption?.Trim().Length > 10_000)
        {
            throw new BusinessException(ErrorCode.INVALID_SHARE_CAPTION);
        }

        var viewer = await postAccess.CreateViewerContextAsync(actorUserId, cancellationToken);
        var original = await postsRepository.FindActivePostAsync(originalPostId, cancellationToken);
        if (original is null || !await postAccess.CanViewNonEventPostAsync(original, viewer, cancellationToken))
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        var destinationAllowed = destinationType switch
        {
            PostShareDestinationType.PROFILE => destinationId == actorUserId,
            PostShareDestinationType.GROUP => await groupPostAccessService.CanCreatePostAsync(
                destinationId, actorUserId, cancellationToken),
            PostShareDestinationType.PAGE => await pagePostAccessService.CanCreatePostAsync(
                destinationId, actorUserId, cancellationToken),
            _ => false
        };
        if (!destinationAllowed)
        {
            throw new BusinessException(ErrorCode.SHARE_DESTINATION_FORBIDDEN);
        }

        var share = new PostShare(
            Guid.NewGuid(),
            originalPostId,
            actorUserId,
            destinationType,
            destinationId,
            caption,
            timeProvider.GetUtcNow());
        await repository.InsertAsync(share, cancellationToken: cancellationToken);
        var notification = await notificationService.QueueAsync(
            original.AuthorUserId,
            actorUserId,
            NotificationType.POST_SHARED,
            NotificationEntityType.POST,
            original.Id,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        var originalResponse = (await postResponses.LoadResponsesAsync([original], actorUserId, cancellationToken))[0];
        return PostsMapper.ToShareResponse(share, originalResponse);
    }
}
