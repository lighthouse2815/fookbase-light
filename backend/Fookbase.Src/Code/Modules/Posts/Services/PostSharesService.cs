using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Shared.Common;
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
    public async Task<ApplicationResult<PostShareResponse>> SharePostAsync(
        Guid actorUserId,
        Guid originalPostId,
        string? destinationTypeValue,
        Guid destinationId,
        string? caption,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<PostShareDestinationType>(destinationTypeValue, true, out var destinationType) ||
            !Enum.IsDefined(destinationType) || destinationId == Guid.Empty)
        {
            return Validation(
                "invalid_share_destination", "A valid profile, group, or page destination is required.");
        }

        if (caption?.Trim().Length > 10_000)
        {
            return Validation(
                "invalid_share_caption", "Share caption cannot exceed 10000 characters.");
        }

        var viewer = await postAccess.CreateViewerContextAsync(actorUserId, cancellationToken);
        var original = await postsRepository.FindActivePostAsync(originalPostId, cancellationToken);
        if (original is null || !await postAccess.CanViewNonEventPostAsync(original, viewer, cancellationToken))
        {
            return ApplicationResult<PostShareResponse>.Failure(new ApplicationError(
                "post_not_found", "The post was not found.", ApplicationErrorType.NOT_FOUND));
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
            return ApplicationResult<PostShareResponse>.Failure(new ApplicationError(
                "share_destination_forbidden",
                "You are not allowed to share to this destination.",
                ApplicationErrorType.FORBIDDEN));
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
        return ApplicationResult<PostShareResponse>.Success(PostsMapper.ToShareResponse(share, originalResponse));
    }

    private static ApplicationResult<PostShareResponse> Validation(string code, string message) =>
        ApplicationResult<PostShareResponse>.Failure(new ApplicationError(code, message, ApplicationErrorType.VALIDATION));
}
