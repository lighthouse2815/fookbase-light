using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Messages.Hubs;
using Fookbase.Api.Modules.Messages.Mappers;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class ConversationsService(
    ConversationsRepository conversationsRepository,
    ConversationParticipantsRepository conversationParticipantsRepository,
    MessagesRepository messagesRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    IHubContext<MessagesHub> messagesHubContext,
    UserBlockService userBlockService,
    MediaService mediaService,
    UserProfileRepository userProfileRepository,
    ILogger<ConversationsService> logger)
{
    public const int MaximumGroupSize = 50;

    public Task<ConversationResponse> GetOrCreateDirectConversationAsync(
        Guid actorUserId, CreateDirectConversationRequest request, CancellationToken cancellationToken = default) =>
        GetOrCreateDirectConversationAsync(actorUserId, request.UserId, cancellationToken);

    public async Task<ConversationResponse> GetOrCreateDirectConversationAsync(Guid actorUserId, Guid participantUserId, CancellationToken cancellationToken = default)
    {
        if (actorUserId == participantUserId)
            throw new BusinessException(ErrorCode.CANNOT_MESSAGE_SELF);

        await userBlockService.EnsureNotBlockedAsync(actorUserId, participantUserId, cancellationToken, ErrorCode.MESSAGING_BLOCKED);
        if (await conversationParticipantsRepository.CountUsersAsync([participantUserId], cancellationToken) == 0)
            throw new BusinessException(ErrorCode.USER_NOT_FOUND);

        var (conversation, _) = await SaveDirectConversationAsync(actorUserId, participantUserId, cancellationToken);
        var response = await BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
        await messagesHubContext.Clients.User(participantUserId.ToString()).SendAsync("ConversationCreated", response, cancellationToken);
        return response;
    }

    // Persist the conversation and any pending changes from the caller in the same save.
    internal async Task<(Conversation Conversation, bool Created)> SaveDirectConversationAsync(
        Guid actorUserId, Guid participantUserId, CancellationToken cancellationToken)
    {
        var existing = await FindDirectConversationAsync(actorUserId, participantUserId, cancellationToken);
        if (existing is not null)
        {
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            return (existing, false);
        }

        var now = DateTimeOffset.UtcNow;
        var conversation = new Conversation(Guid.NewGuid(), actorUserId, participantUserId, now);
        conversation.Participants.Add(new ConversationParticipant(conversation.Id, actorUserId, ConversationParticipantRole.MEMBER, now));
        conversation.Participants.Add(new ConversationParticipant(conversation.Id, participantUserId, ConversationParticipantRole.MEMBER, now));
        conversationsRepository.AddConversation(conversation);

        try
        {
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            return (conversation, true);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Conversations_UserId1_UserId2" })
        {
            conversationsRepository.DetachAddedConversation(conversation);
            existing = await FindDirectConversationAsync(actorUserId, participantUserId, cancellationToken)
                ?? throw new BusinessException(ErrorCode.CONVERSATION_CREATION_CONFLICT);
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            return (existing, false);
        }
    }

    internal async Task PublishNewDirectConversationAsync(Conversation conversation, CancellationToken cancellationToken)
    {
        var participants = conversation.Participants.ToArray();
        foreach (var participant in participants)
        {
            var response = ConversationMapper.ToConversationResponse(conversation, participant.UserId, participant, null, 0, participants);
            try
            {
                await messagesHubContext.Clients.User(participant.UserId.ToString()).SendAsync("ConversationCreated", response, cancellationToken);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Realtime delivery failed for conversation {ConversationId}", conversation.Id);
            }
        }
    }

    public async Task<ConversationResponse> CreateGroupConversationAsync(Guid actorUserId, CreateGroupConversationRequest request, CancellationToken cancellationToken = default)
    {
        var participantIds = request.ParticipantUserIds.ToArray();
        if (participantIds.Contains(actorUserId))
            throw new BusinessException(ErrorCode.INVALID_GROUP_PARTICIPANTS);
        if (await conversationParticipantsRepository.CountUsersAsync(participantIds, cancellationToken) != participantIds.Length)
            throw new BusinessException(ErrorCode.GROUP_CONVERSATION_PARTICIPANT_NOT_FOUND);
        if (request.PhotoMediaId is not null)
        {
            await mediaService.ValidateGroupCoverImageAsync(actorUserId, request.PhotoMediaId.Value, cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;
        var conversation = new Conversation(Guid.NewGuid(), request.Title, now);
        conversation.UpdateGroup(request.Title, request.PhotoMediaId);
        conversationsRepository.AddConversation(conversation);
        conversationParticipantsRepository.AddConversationParticipant(new ConversationParticipant(conversation.Id, actorUserId, ConversationParticipantRole.OWNER, now));
        conversationParticipantsRepository.AddConversationParticipants(participantIds.Select(id => new ConversationParticipant(conversation.Id, id, ConversationParticipantRole.MEMBER, now)));
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        var response = await BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
        await messagesHubContext.Clients.Users(participantIds.Append(actorUserId).Select(id => id.ToString())).SendAsync("ConversationCreated", response, cancellationToken);
        return response;
    }

    public async Task<PagedResponse<ConversationResponse>> GetConversationsAsync(
        Guid actorUserId,
        MessagePageRequest request,
        bool includeArchived,
        string? query,
        CancellationToken cancellationToken = default)
    {
        var searchTerm = query?.Trim().ToLowerInvariant();

        var blockedUserIds = await userBlockService.GetBlockedUserIdsAsync(
            actorUserId,
            cancellationToken);

        var (page, total) = await conversationsRepository.LoadConversationsForUserAsync(
            actorUserId,
            blockedUserIds,
            includeArchived,
            searchTerm,
            request.Offset,
            request.Limit,
            cancellationToken);

        var ids = page.Select(item => item.Conversation.Id).ToArray();

        var participants = await LoadParticipantMapAsync(
            ids,
            cancellationToken);

        var latestMessages = await LoadLatestMessagesAsync(
            ids,
            blockedUserIds,
            cancellationToken);

        var unreadCounts = await GetUnreadCountsAsync(
            actorUserId,
            ids,
            blockedUserIds,
            cancellationToken);

        var items = page.Select(item =>
            ConversationMapper.ToConversationResponse(
                item.Conversation,
                actorUserId,
                item.Participant,
                latestMessages.GetValueOrDefault(item.Conversation.Id),
                unreadCounts.GetValueOrDefault(item.Conversation.Id),
                participants.GetValueOrDefault(item.Conversation.Id, []))).ToArray();

        var participantProfiles = await userProfileRepository.LoadAuthorIdentitiesAsync(
            items.Select(item => item.ParticipantUserId).OfType<Guid>(),
            cancellationToken,
            viewerUserId: actorUserId);

        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            if (item.ParticipantUserId is Guid participantUserId &&
                participantProfiles.TryGetValue(participantUserId, out var profile))
            {
                items[index] = item with { ParticipantProfile = profile };
            }
        }

        return new PagedResponse<ConversationResponse>(
            items,
            request.Offset,
            request.Limit,
            total);
    }

    public async Task<ConversationResponse> GetConversationAsync(Guid actorUserId, Guid conversationId, CancellationToken cancellationToken = default)
    {
        var (conversation, _) = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        await EnsureConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        return await BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
    }

    public async Task<ConversationResponse> UpdateConversationAsync(Guid actorUserId, Guid conversationId, UpdateConversationRequest request, CancellationToken cancellationToken = default)
    {
        var (conversation, participant) = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        var updateGroup = request.Title is not null || request.PhotoMediaId is not null || request.RemovePhoto;
        if (updateGroup)
        {
            if (conversation.Type != ConversationType.GROUP || !CanManageConversation(participant.Role)) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
            if (request.PhotoMediaId is not null)
            {
                await mediaService.ValidateGroupCoverImageAsync(actorUserId, request.PhotoMediaId.Value, cancellationToken);
            }
            conversation.UpdateGroup(request.Title ?? conversation.Title!, request.RemovePhoto ? null : request.PhotoMediaId ?? conversation.PhotoMediaId);
        }
        if (request.Archived is not null) participant.SetArchived(request.Archived.Value, DateTimeOffset.UtcNow);
        if (request.MutedUntilUtc is not null) participant.SetMutedUntil(request.MutedUntilUtc);
        if (request.Nickname is not null) participant.SetNickname(request.Nickname);

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        var response = await BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", response, cancellationToken);
        return response;
    }

    internal async Task<(Conversation Conversation, ConversationParticipant Participant)> GetActiveConversationAccessAsync(
        Guid actorUserId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var conversation = await conversationsRepository.FindAsync(
            item => item.Id == conversationId,
            cancellationToken: cancellationToken)
        ?? throw new BusinessException(ErrorCode.CONVERSATION_NOT_FOUND);

        var participant = await conversationParticipantsRepository.FindAsync(
            item => item.ConversationId == conversationId && item.UserId == actorUserId && item.LeftAtUtc == null,
            includeDetails: false,
            cancellationToken: cancellationToken)
        ?? throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);

        return (conversation, participant);
    }

    internal async Task EnsureConversationRelationshipAsync(
        Conversation conversation,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        if (conversation.Type != ConversationType.DIRECT)
        {
            return;
        }

        if (!conversation.Contains(actorUserId))
        {
            throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        }

        var otherUserId = conversation.OtherUserId(actorUserId);

        if (await userBlockService.IsBlockedAsync(actorUserId, otherUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.MESSAGING_BLOCKED);
        }
    }

    internal async Task EnsureMessageVisibleAsync(
        Guid actorUserId,
        Message message,
        CancellationToken cancellationToken)
    {
        if (message.SenderUserId == actorUserId) return;

        await userBlockService.EnsureNotBlockedAsync(
            actorUserId,
            message.SenderUserId,
            cancellationToken,
            ErrorCode.MESSAGE_ACCESS_DENIED);
    }

    internal async Task<Guid[]> GetVisibleRecipientUserIdsAsync(
        Conversation conversation,
        Guid senderUserId,
        CancellationToken cancellationToken)
    {
        var recipients = await conversationParticipantsRepository.LoadRecipientsAsync(
            conversation,
            senderUserId,
            cancellationToken);

        var blocked = await userBlockService.GetBlockedUserIdsAsync(
            senderUserId,
            cancellationToken);

        return recipients.Where(userId => !blocked.Contains(userId)).ToArray();
    }

    internal async Task<Guid[]> GetVisibleRecipientUserIdsForMessageAsync(Conversation conversation, Guid senderUserId, Guid messageSenderUserId, CancellationToken cancellationToken)
    {
        var recipients = await GetVisibleRecipientUserIdsAsync(conversation, senderUserId, cancellationToken);
        if (recipients.Length == 0 || senderUserId == messageSenderUserId) return recipients;

        var blockedUserIds = await userBlockService.GetBlockedUserIdsAsync(messageSenderUserId, cancellationToken);
        return recipients.Where(recipient => !blockedUserIds.Contains(recipient)).ToArray();
    }

    internal async Task NotifyActiveParticipantsAsync(Conversation conversation, Guid actorUserId, string eventName, object payload, CancellationToken cancellationToken)
    {
        var recipients = await GetVisibleRecipientUserIdsAsync(conversation, actorUserId, cancellationToken);
        if (recipients.Length > 0) await messagesHubContext.Clients.Users(recipients.Select(userId => userId.ToString())).SendAsync(eventName, payload, cancellationToken);
    }

    internal async Task<ConversationResponse> BuildConversationResponseAsync(Conversation conversation, Guid actorUserId, CancellationToken cancellationToken)
    {
        var actor = await conversationParticipantsRepository.LoadActorAsync(conversation, actorUserId, cancellationToken);
        var participants = await conversationParticipantsRepository.LoadParticipantsAsync(conversation, cancellationToken);
        var blocked = await userBlockService.GetBlockedUserIdsAsync(actorUserId, cancellationToken);
        var latest = (await LoadLatestMessagesAsync([conversation.Id], blocked, cancellationToken)).GetValueOrDefault(conversation.Id);
        var unread = (await GetUnreadCountsAsync(actorUserId, [conversation.Id], blocked, cancellationToken)).GetValueOrDefault(conversation.Id);
        return ConversationMapper.ToConversationResponse(conversation, actorUserId, actor, latest, unread, participants);
    }

    internal async Task<Dictionary<Guid, IReadOnlyList<ConversationParticipant>>> LoadParticipantMapAsync(IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken)
    {
        if (conversationIds.Count == 0) return [];
        var participants = await conversationParticipantsRepository.LoadConversationParticipantsAsync(conversationIds, cancellationToken);
        return participants.GroupBy(item => item.ConversationId).ToDictionary(group => group.Key, group => (IReadOnlyList<ConversationParticipant>)group.ToArray());
    }

    internal async Task<Dictionary<Guid, int>> GetUnreadCountsAsync(Guid actorUserId, IReadOnlyCollection<Guid> conversationIds, IReadOnlySet<Guid> blockedUserIds, CancellationToken cancellationToken)
    {
        if (conversationIds.Count == 0) return [];
        return await messagesRepository.LoadUnreadCountsAsync(actorUserId, conversationIds, blockedUserIds, cancellationToken);
    }

    private async Task<Dictionary<Guid, Message>> LoadLatestMessagesAsync(IReadOnlyCollection<Guid> conversationIds, IReadOnlySet<Guid> blockedUserIds, CancellationToken cancellationToken)
    {
        if (conversationIds.Count == 0) return [];
        var messages = await messagesRepository.LoadLatestMessagesAsync(conversationIds, blockedUserIds, cancellationToken);
        return messages.ToDictionary(message => message.ConversationId);
    }

    private async Task<Conversation?> FindDirectConversationAsync(Guid firstUserId, Guid secondUserId, CancellationToken cancellationToken)
    {
        var (userId1, userId2) = firstUserId.CompareTo(secondUserId) < 0 ? (firstUserId, secondUserId) : (secondUserId, firstUserId);
        return await conversationsRepository.FindDirectConversationAsync(userId1, userId2, cancellationToken);
    }

    internal static bool CanManageConversation(ConversationParticipantRole role) => role is ConversationParticipantRole.OWNER or ConversationParticipantRole.ADMIN;
}
