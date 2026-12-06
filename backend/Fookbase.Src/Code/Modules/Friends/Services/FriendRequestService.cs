using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Mappers;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Messages.Services;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class FriendRequestService(
    FriendRequestRepository friendRequestRepository,
    FriendshipRepository friendshipRepository,
    UserBlockService userBlockService,
    UserFollowService userFollowService,
    ConversationsService conversationsService,
    NotificationService notificationService,
    UserPrivacySettingsRepository userPrivacySettingsRepository,
    UserProfileRepository userProfileRepository)
{
    public async Task<FriendRequestResponse> SendRequestAsync(
        Guid actorUserId,
        Guid receiverUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == receiverUserId)
        {
            throw new BusinessException(ErrorCode.SELF_FRIEND_REQUEST_NOT_ALLOWED);
        }

        var pair = UserPair.Create(actorUserId, receiverUserId);

        await userBlockService.EnsureNotBlockedAsync(
            actorUserId,
            receiverUserId,
            cancellationToken);

        if (!await CanSendFriendRequestAsync(actorUserId, receiverUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.FRIEND_REQUEST_RESTRICTED);
        }

        if (await friendshipRepository.AnyAsync(UserPair.MatchesFriendship(pair), cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALREADY_FRIENDS);
        }

        var hasPendingRequest = await friendRequestRepository.AnyAsync(
            UserPair.MatchesPendingFriendRequest(pair),
            cancellationToken);

        if (hasPendingRequest)
        {
            throw new BusinessException(ErrorCode.PENDING_REQUEST_EXISTS);
        }

        var request = new FriendRequest(
            actorUserId,
            receiverUserId,
            DateTimeOffset.UtcNow);

        await friendRequestRepository.InsertAsync(
            request,
            cancellationToken: cancellationToken);

        await notificationService.SaveAndSendAsync(
            receiverUserId,
            actorUserId,
            NotificationType.FRIEND_REQUEST_RECEIVED,
            NotificationEntityType.FRIEND_REQUEST,
            request.Id,
            cancellationToken);

        return FriendRequestMapper.ToRequestResponse(request);
    }

    public async Task<FriendResponse> AcceptRequestAsync(
        Guid actorUserId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var request = await friendRequestRepository.FindAsync(
            item => item.Id == requestId,
            includeDetails: false,
            cancellationToken: cancellationToken)
        ?? throw new BusinessException(ErrorCode.REQUEST_NOT_FOUND);

        if (actorUserId != request.ReceiverUserId)
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        if (request.Status != FriendRequestStatus.PENDING)
        {
            throw new BusinessException(ErrorCode.REQUEST_NOT_PENDING);
        }

        await userBlockService.EnsureNotBlockedAsync(
            request.SenderUserId,
            request.ReceiverUserId,
            cancellationToken);

        var pair = UserPair.Create(request.UserId1, request.UserId2);

        if (await friendshipRepository.AnyAsync(UserPair.MatchesFriendship(pair), cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALREADY_FRIENDS);
        }

        var now = DateTimeOffset.UtcNow;

        request.Accept(actorUserId, now);

        var friendship = new Friendship(
            pair.UserId1,
            pair.UserId2,
            now);

        await friendshipRepository.InsertAsync(
            friendship,
            cancellationToken: cancellationToken);

        await userFollowService.AddMissingMutualFollowsAsync(
            request.SenderUserId,
            request.ReceiverUserId,
            cancellationToken);

        var notification = await notificationService.QueueAsync(
            request.SenderUserId,
            actorUserId,
            NotificationType.FRIEND_REQUEST_ACCEPTED,
            NotificationEntityType.FRIEND_REQUEST,
            request.Id,
            cancellationToken);

        var (conversation, created) = await conversationsService.SaveDirectConversationAsync(
            actorUserId, request.SenderUserId, cancellationToken);

        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        if (created)
        {
            await conversationsService.PublishNewDirectConversationAsync(conversation, cancellationToken);
        }

        return FriendshipMapper.ToFriendResponse(
            friendship,
            friendship.OtherUserId(actorUserId));
    }

    public Task DeclineRequestAsync(
        Guid actorUserId,
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        ResolvePendingRequestAsync(actorUserId, requestId, decline: true, cancellationToken);

    public Task CancelRequestAsync(
        Guid actorUserId,
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        ResolvePendingRequestAsync(actorUserId, requestId, decline: false, cancellationToken);

    public Task<PagedResponse<FriendRequestResponse>> GetIncomingRequestsAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        GetRequestsAsync(
            incoming: true,
            actorUserId,
            offset,
            limit,
            cancellationToken);

    public Task<PagedResponse<FriendRequestResponse>> GetOutgoingRequestsAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        GetRequestsAsync(
            incoming: false,
            actorUserId,
            offset,
            limit,
            cancellationToken);

    private async Task ResolvePendingRequestAsync(
        Guid actorUserId,
        Guid requestId,
        bool decline,
        CancellationToken cancellationToken)
    {
        var request = await friendRequestRepository.FindAsync(
            item => item.Id == requestId,
            includeDetails: false,
            cancellationToken: cancellationToken)
            ?? throw new BusinessException(ErrorCode.REQUEST_NOT_FOUND);

        var authorizedUserId = decline ? request.ReceiverUserId : request.SenderUserId;

        if (actorUserId != authorizedUserId)
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        if (request.Status != FriendRequestStatus.PENDING)
        {
            throw new BusinessException(ErrorCode.REQUEST_NOT_PENDING);
        }

        if (decline)
        {
            await friendRequestRepository.DeleteAsync(
                request,
                autoSave: true,
                cancellationToken: cancellationToken);
        }
        else
        {
            request.Cancel(actorUserId, DateTimeOffset.UtcNow);
            await friendRequestRepository.UpdateAsync(
                request,
                autoSave: true,
                cancellationToken: cancellationToken);
        }
    }

    private async Task<PagedResponse<FriendRequestResponse>> GetRequestsAsync(
        bool incoming,
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var (requests, total) = await friendRequestRepository.LoadRequestPageAsync(
            incoming,
            userId,
            offset,
            limit,
            cancellationToken);

        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync(
            requests.Select(request => incoming ? request.SenderUserId : request.ReceiverUserId),
            cancellationToken,
            viewerUserId: userId);

        var items = requests.Select(request => incoming
            ? FriendRequestMapper.ToRequestResponse(request, senderProfile: profiles.GetValueOrDefault(request.SenderUserId))
            : FriendRequestMapper.ToRequestResponse(request, receiverProfile: profiles.GetValueOrDefault(request.ReceiverUserId)))
            .ToList();
        return new PagedResponse<FriendRequestResponse>(items, offset, limit, total);
    }

    private async Task<bool> CanSendFriendRequestAsync(
        Guid senderUserId,
        Guid receiverUserId,
        CancellationToken cancellationToken)
    {
        var policy = await userPrivacySettingsRepository.FindFriendRequestPolicyAsync(
            receiverUserId,
            cancellationToken)
            ?? FriendRequestPolicy.EVERYONE;

        return policy != FriendRequestPolicy.FRIENDS_OF_FRIENDS ||
               await friendshipRepository.QueryFriendIds(senderUserId)
                   .Intersect(friendshipRepository.QueryFriendIds(receiverUserId))
                   .AnyAsync(cancellationToken);
    }
}
