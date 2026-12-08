using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Messages.Common;
using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Messages.Hubs;
using Fookbase.Api.Modules.Messages.Mappers;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class ConversationsService(
    MessagesRepository messagesRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    IHubContext<MessagesHub> messagesHubContext,
    UserBlockService userBlockService,
    MediaService mediaService,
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
        if (await messagesRepository.CountUsersAsync([participantUserId], cancellationToken) == 0)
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
        messagesRepository.AddConversation(conversation);

        try
        {
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            return (conversation, true);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Conversations_UserId1_UserId2" })
        {
            messagesRepository.DetachAddedConversation(conversation);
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
            var response = MessagesMapper.ToConversationResponse(conversation, participant.UserId, participant, null, 0, participants);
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
        if (await messagesRepository.CountUsersAsync(participantIds, cancellationToken) != participantIds.Length)
            throw new BusinessException(ErrorCode.GROUP_CONVERSATION_PARTICIPANT_NOT_FOUND);
        if (request.PhotoMediaId is not null)
        {
            await mediaService.ValidateGroupCoverImageAsync(actorUserId, request.PhotoMediaId.Value, cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;
        var conversation = new Conversation(Guid.NewGuid(), request.Title, now);
        conversation.UpdateGroup(request.Title, request.PhotoMediaId);
        messagesRepository.AddConversation(conversation);
        messagesRepository.AddConversationParticipant(new ConversationParticipant(conversation.Id, actorUserId, ConversationParticipantRole.OWNER, now));
        messagesRepository.AddConversationParticipants(participantIds.Select(id => new ConversationParticipant(conversation.Id, id, ConversationParticipantRole.MEMBER, now)));
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        var response = await BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
        await messagesHubContext.Clients.Users(participantIds.Append(actorUserId).Select(id => id.ToString())).SendAsync("ConversationCreated", response, cancellationToken);
        return response;
    }

    public async Task<PagedResponse<ConversationResponse>> GetConversationsAsync(Guid actorUserId, ConversationPageRequest request, CancellationToken cancellationToken = default)
    {
        var cursor = string.IsNullOrWhiteSpace(request.Before) ? null : MessageCursorCodec.Decode<ConversationCursor>(request.Before);
        var searchTerm = request.Query?.Trim().ToLowerInvariant();
        var limit = request.Limit;

        var snapshot = await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken);
        var candidates = await messagesRepository.LoadConversationsForUserAsync(
            actorUserId, snapshot.BlockedUserIds, request.IncludeArchived, searchTerm, cursor, limit, cancellationToken);
        var page = candidates.Take(limit).ToArray();
        var ids = page.Select(item => item.Conversation.Id).ToArray();
        var participants = await LoadParticipantMapAsync(ids, cancellationToken);
        var latestMessages = await LoadLatestMessagesAsync(ids, snapshot.BlockedUserIds, cancellationToken);
        var unreadCounts = await GetUnreadCountsAsync(actorUserId, ids, snapshot.BlockedUserIds, cancellationToken);
        var items = page.Select(item => MessagesMapper.ToConversationResponse(item.Conversation, actorUserId, item.Participant,
            latestMessages.GetValueOrDefault(item.Conversation.Id), unreadCounts.GetValueOrDefault(item.Conversation.Id),
            participants.GetValueOrDefault(item.Conversation.Id, []))).ToArray();
        var nextCursor = candidates.Count > limit && page.Length > 0 ? EncodeConversationCursor(page[^1].Conversation) : null;
        return new PagedResponse<ConversationResponse>(items, 0, limit, items.Length, nextCursor);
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

    public async Task<ConversationResponse> AddParticipantsAsync(Guid actorUserId, Guid conversationId, AddConversationParticipantsRequest request, CancellationToken cancellationToken = default)
    {
        var userIds = request.UserIds.ToArray();
        var (conversation, actor) = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP || !CanManageConversation(actor.Role)) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        var existing = await messagesRepository.LoadConversationParticipantsForUpdateAsync(conversationId, cancellationToken);
        var newIds = userIds.Except(existing.Where(participant => participant.LeftAtUtc is null).Select(participant => participant.UserId)).ToArray();
        if (existing.Count(participant => participant.LeftAtUtc is null) + newIds.Length > MaximumGroupSize)
        {
            throw new BusinessException(ErrorCode.CONVERSATION_GROUP_SIZE_LIMIT with
            {
                Message = $"Cuộc trò chuyện nhóm chỉ có thể có tối đa {MaximumGroupSize} thành viên."
            });
        }
        if (await messagesRepository.CountUsersAsync(newIds, cancellationToken) != newIds.Length) throw new BusinessException(ErrorCode.GROUP_CONVERSATION_PARTICIPANT_NOT_FOUND);
        var now = DateTimeOffset.UtcNow;
        var latest = await messagesRepository.FindLatestMessageAsync(conversationId, cancellationToken);
        foreach (var userId in newIds)
        {
            var target = existing.SingleOrDefault(participant => participant.UserId == userId);
            if (target is null) { target = new ConversationParticipant(conversationId, userId, ConversationParticipantRole.MEMBER, now); messagesRepository.AddConversationParticipant(target); }
            else target.Rejoin(ConversationParticipantRole.MEMBER, now);
            if (latest is not null) target.AdvanceReadCursor(latest.Id, latest.CreatedAtUtc, now);
        }
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        var response = await BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
        await messagesHubContext.Clients.Users(newIds.Select(id => id.ToString())).SendAsync("ParticipantAdded", new { ConversationId = conversationId, UserIds = newIds }, cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", response, cancellationToken);
        return response;
    }

    public async Task RemoveParticipantAsync(Guid actorUserId, Guid conversationId, Guid userId, CancellationToken cancellationToken = default)
    {
        var (conversation, actor) = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP) throw new BusinessException(ErrorCode.INVALID_CONVERSATION_TYPE);
        var target = await messagesRepository.FindParticipantForUpdateAsync(conversationId, userId, cancellationToken);
        if (target is null) throw new BusinessException(ErrorCode.CONVERSATION_PARTICIPANT_NOT_FOUND);
        if (!CanRemoveParticipant(actor.Role, target.Role, actorUserId == userId)) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        target.Leave(DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await messagesHubContext.Clients.User(userId.ToString()).SendAsync("ParticipantRemoved", new { ConversationId = conversationId, UserId = userId }, cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ParticipantRemoved", new { ConversationId = conversationId, UserId = userId }, cancellationToken);
    }

    public async Task ChangeParticipantRoleAsync(Guid actorUserId, Guid conversationId, Guid userId, ChangeConversationParticipantRoleRequest request, CancellationToken cancellationToken = default)
    {
        var role = Enum.Parse<ConversationParticipantRole>(request.Role, true);
        var (conversation, actor) = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP || actor.Role != ConversationParticipantRole.OWNER) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        var target = await messagesRepository.FindParticipantForUpdateAsync(conversationId, userId, cancellationToken);
        if (target is null) throw new BusinessException(ErrorCode.CONVERSATION_PARTICIPANT_NOT_FOUND);
        if (target.Role == ConversationParticipantRole.OWNER) throw new BusinessException(ErrorCode.CONVERSATION_OWNER_ROLE_PROTECTED);
        target.ChangeRole(role);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", new { ConversationId = conversationId, UserId = userId, Role = role.ToString().ToLowerInvariant() }, cancellationToken);
    }

    public async Task LeaveConversationAsync(Guid actorUserId, Guid conversationId, CancellationToken cancellationToken = default)
    {
        var (conversation, participant) = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP) throw new BusinessException(ErrorCode.INVALID_CONVERSATION_TYPE);
        if (participant.Role == ConversationParticipantRole.OWNER) throw new BusinessException(ErrorCode.CONVERSATION_OWNER_MUST_TRANSFER);
        participant.Leave(DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ParticipantRemoved", new { ConversationId = conversationId, UserId = actorUserId }, cancellationToken);
    }

    public async Task TransferOwnershipAsync(Guid actorUserId, Guid conversationId, TransferConversationOwnershipRequest request, CancellationToken cancellationToken = default)
    {
        var (conversation, owner) = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP || owner.Role != ConversationParticipantRole.OWNER) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        var target = await messagesRepository.FindActiveParticipantAsync(conversationId, request.UserId, cancellationToken);
        if (target is null || target.UserId == actorUserId) throw new BusinessException(ErrorCode.INVALID_CONVERSATION_OWNERSHIP_TARGET);
        owner.ChangeRole(ConversationParticipantRole.ADMIN);
        target.ChangeRole(ConversationParticipantRole.OWNER);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", new { ConversationId = conversationId, OwnerUserId = target.UserId }, cancellationToken);
    }

    internal async Task<(Conversation Conversation, ConversationParticipant Participant)> GetActiveConversationAccessAsync(Guid actorUserId, Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await messagesRepository.FindActiveConversationAsync(conversationId, cancellationToken);
        if (conversation is null) throw new BusinessException(ErrorCode.CONVERSATION_NOT_FOUND);
        var participant = await messagesRepository.FindActiveParticipantAsync(conversationId, actorUserId, cancellationToken);
        if (participant is null) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        return (conversation, participant);
    }

    internal async Task EnsureConversationRelationshipAsync(Conversation conversation, Guid actorUserId, CancellationToken cancellationToken)
    {
        var errorCode = await GetConversationRelationshipErrorAsync(conversation, actorUserId, cancellationToken);
        if (errorCode is not null) throw new BusinessException(errorCode);
    }

    internal async Task<ErrorCode?> GetConversationRelationshipErrorAsync(Conversation conversation, Guid actorUserId, CancellationToken cancellationToken)
    {
        if (conversation.Type != ConversationType.DIRECT) return null;
        var otherUserId = await messagesRepository.FindOtherUserIdAsync(conversation, actorUserId, cancellationToken);
        if (otherUserId is null) return ErrorCode.CONVERSATION_ACCESS_DENIED;
        return await userBlockService.IsBlockedAsync(actorUserId, otherUserId.Value, cancellationToken)
            ? ErrorCode.MESSAGING_BLOCKED
            : null;
    }

    internal async Task EnsureMessageVisibleAsync(Guid actorUserId, Message message, CancellationToken cancellationToken)
    {
        if (message.SenderUserId == actorUserId) return;
        var blockedUserIds = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        if (blockedUserIds.Contains(message.SenderUserId)) throw new BusinessException(ErrorCode.MESSAGE_ACCESS_DENIED);
    }

    internal async Task<Guid[]> GetVisibleRecipientUserIdsAsync(Conversation conversation, Guid senderUserId, CancellationToken cancellationToken)
    {
        var recipients = await messagesRepository.LoadRecipientsAsync(conversation, senderUserId, cancellationToken);
        // Group membership survives blocks, while Direct conversations may remain in storage after a block.
        // In both cases a block filters realtime delivery for that pair.
        var blocked = (await userBlockService.GetAccessSnapshotAsync(senderUserId, cancellationToken)).BlockedUserIds;
        return recipients.Where(userId => !blocked.Contains(userId)).ToArray();
    }

    internal async Task<Guid[]> GetVisibleRecipientUserIdsForMessageAsync(Conversation conversation, Guid senderUserId, Guid messageSenderUserId, CancellationToken cancellationToken)
    {
        var recipients = await GetVisibleRecipientUserIdsAsync(conversation, senderUserId, cancellationToken);
        if (recipients.Length == 0) return recipients;
        var visibleRecipients = new List<Guid>(recipients.Length);
        foreach (var recipient in recipients)
        {
            var blockedUserIds = (await userBlockService.GetAccessSnapshotAsync(recipient, cancellationToken)).BlockedUserIds;
            if (!blockedUserIds.Contains(messageSenderUserId)) visibleRecipients.Add(recipient);
        }
        return visibleRecipients.ToArray();
    }

    internal async Task NotifyActiveParticipantsAsync(Conversation conversation, Guid actorUserId, string eventName, object payload, CancellationToken cancellationToken)
    {
        var recipients = await GetVisibleRecipientUserIdsAsync(conversation, actorUserId, cancellationToken);
        if (recipients.Length > 0) await messagesHubContext.Clients.Users(recipients.Select(userId => userId.ToString())).SendAsync(eventName, payload, cancellationToken);
    }

    internal async Task<ConversationResponse> BuildConversationResponseAsync(Conversation conversation, Guid actorUserId, CancellationToken cancellationToken)
    {
        var actor = await messagesRepository.LoadActorAsync(conversation, actorUserId, cancellationToken);
        var participants = await messagesRepository.LoadParticipantsAsync(conversation, cancellationToken);
        var blocked = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var latest = (await LoadLatestMessagesAsync([conversation.Id], blocked, cancellationToken)).GetValueOrDefault(conversation.Id);
        var unread = (await GetUnreadCountsAsync(actorUserId, [conversation.Id], blocked, cancellationToken)).GetValueOrDefault(conversation.Id);
        return MessagesMapper.ToConversationResponse(conversation, actorUserId, actor, latest, unread, participants);
    }

    internal async Task<Dictionary<Guid, IReadOnlyList<ConversationParticipant>>> LoadParticipantMapAsync(IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken)
    {
        if (conversationIds.Count == 0) return [];
        var participants = await messagesRepository.LoadConversationParticipantsAsync(conversationIds, cancellationToken);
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
        return await messagesRepository.FindDirectConversationAsync(userId1, userId2, cancellationToken);
    }

    private static bool CanManageConversation(ConversationParticipantRole role) => role is ConversationParticipantRole.OWNER or ConversationParticipantRole.ADMIN;

    private static bool CanRemoveParticipant(ConversationParticipantRole actor, ConversationParticipantRole target, bool self) => target != ConversationParticipantRole.OWNER && (actor == ConversationParticipantRole.OWNER || (actor == ConversationParticipantRole.ADMIN && target == ConversationParticipantRole.MEMBER && !self));

    private static string EncodeConversationCursor(Conversation conversation) =>
        MessageCursorCodec.Encode(new ConversationCursor(conversation.LastMessageAtUtc, conversation.Id));
}
