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
using Fookbase.Api.Shared.Common;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class ConversationsService(
    MessagesRepository repository,
    FookbaseUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IHubContext<MessagesHub> hubContext,
    RelationshipQueryService relationshipQueries,
    MediaService mediaService)
{
    public const int MaximumGroupSize = 50;

    internal static ApplicationError AccessDeniedError { get; } =
        new("conversation_access_denied", "You do not have access to this conversation.", ApplicationErrorType.FORBIDDEN);

    public async Task<ApplicationResult<ConversationResponse>> GetOrCreateDirectConversationAsync(Guid actorUserId, Guid participantUserId, CancellationToken cancellationToken = default)
    {
        if (actorUserId == participantUserId)
            return Failure<ConversationResponse>("cannot_message_self", "You cannot create a conversation with yourself.");

        var relationshipError = await ValidateDirectRelationshipAsync(actorUserId, participantUserId, cancellationToken);
        if (relationshipError is not null) return ApplicationResult<ConversationResponse>.Failure(relationshipError);

        var conversation = await FindDirectConversationAsync(actorUserId, participantUserId, cancellationToken);
        if (conversation is null)
        {
            var now = timeProvider.GetUtcNow();
            conversation = new Conversation(Guid.NewGuid(), actorUserId, participantUserId, now);
            repository.AddConversation(conversation);
            repository.AddConversationParticipants([
                new ConversationParticipant(conversation.Id, conversation.User1Id!.Value, ConversationParticipantRole.MEMBER, now),
                new ConversationParticipant(conversation.Id, conversation.User2Id!.Value, ConversationParticipantRole.MEMBER, now)]);
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                unitOfWork.ClearTracking();
                conversation = await FindDirectConversationAsync(actorUserId, participantUserId, cancellationToken);
                if (conversation is null) return Conflict<ConversationResponse>("conversation_creation_conflict", "The conversation was created concurrently. Please try again.");
            }
        }

        var response = await BuildConversationResponseAsync(conversation!, actorUserId, cancellationToken);
        await hubContext.Clients.User(participantUserId.ToString()).SendAsync("ConversationCreated", response, cancellationToken);
        return ApplicationResult<ConversationResponse>.Success(response);
    }

    public async Task<ApplicationResult<ConversationResponse>> CreateGroupConversationAsync(Guid actorUserId, CreateGroupConversationRequest request, CancellationToken cancellationToken = default)
    {
        var participantIds = request.ParticipantUserIds.ToArray();
        if (participantIds.Contains(actorUserId))
            return Failure<ConversationResponse>("invalid_group_participants", "The creator is already a group participant.");
        if (await repository.CountUsersAsync(participantIds, cancellationToken) != participantIds.Length)
            return Failure<ConversationResponse>("group_participant_not_found", "Every group participant must be an existing user.", ApplicationErrorType.NOT_FOUND);
        if (request.PhotoMediaId is not null)
        {
            var media = await mediaService.ValidateGroupCoverImageAsync(actorUserId, request.PhotoMediaId.Value, cancellationToken);
            if (!media.Succeeded) return ApplicationResult<ConversationResponse>.Failure(media.Error!);
        }

        var now = timeProvider.GetUtcNow();
        Conversation conversation;
        await using (var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken))
        {
            conversation = new Conversation(Guid.NewGuid(), request.Title, now);
            conversation.UpdateGroup(request.Title, request.PhotoMediaId);
            repository.AddConversation(conversation);
            repository.AddConversationParticipant(new ConversationParticipant(conversation.Id, actorUserId, ConversationParticipantRole.OWNER, now));
            repository.AddConversationParticipants(participantIds.Select(id => new ConversationParticipant(conversation.Id, id, ConversationParticipantRole.MEMBER, now)));
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var response = await BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
        await hubContext.Clients.Users(participantIds.Append(actorUserId).Select(id => id.ToString())).SendAsync("ConversationCreated", response, cancellationToken);
        return ApplicationResult<ConversationResponse>.Success(response);
    }

    public async Task<ApplicationResult<PagedResponse<ConversationResponse>>> GetConversationsAsync(Guid actorUserId, string? before, int limit, bool includeArchived, CancellationToken cancellationToken = default)
    {
        var cursor = string.IsNullOrWhiteSpace(before) ? null : MessageCursorCodec.Decode<ConversationCursor>(before);

        var snapshot = await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken);
        var permittedDirectUsers = snapshot.FriendUserIds.Except(snapshot.BlockedUserIds).ToArray();
        var candidates = await repository.LoadConversationsForUserAsync(
            actorUserId, permittedDirectUsers, includeArchived, cursor, limit, cancellationToken);
        var page = candidates.Take(limit).ToArray();
        var ids = page.Select(item => item.Conversation.Id).ToArray();
        var participants = await LoadParticipantMapAsync(ids, cancellationToken);
        var latestMessages = await LoadLatestMessagesAsync(ids, snapshot.BlockedUserIds, cancellationToken);
        var unreadCounts = await GetUnreadCountsAsync(actorUserId, ids, snapshot.BlockedUserIds, cancellationToken);
        var items = page.Select(item => MessagesMapper.ToConversationResponse(item.Conversation, actorUserId, item.Participant,
            latestMessages.GetValueOrDefault(item.Conversation.Id), unreadCounts.GetValueOrDefault(item.Conversation.Id),
            participants.GetValueOrDefault(item.Conversation.Id, []))).ToArray();
        var nextCursor = candidates.Count > limit && page.Length > 0 ? EncodeConversationCursor(page[^1].Conversation) : null;
        return ApplicationResult<PagedResponse<ConversationResponse>>.Success(new PagedResponse<ConversationResponse>(items, 0, limit, items.Length, nextCursor));
    }

    public async Task<ApplicationResult<ConversationResponse>> GetConversationAsync(Guid actorUserId, Guid conversationId, CancellationToken cancellationToken = default)
    {
        var access = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<ConversationResponse>.Failure(access.Error!);
        var relationshipError = await ValidateConversationRelationshipAsync(access.Value!.Conversation, actorUserId, cancellationToken);
        return relationshipError is not null
            ? ApplicationResult<ConversationResponse>.Failure(relationshipError)
            : ApplicationResult<ConversationResponse>.Success(await BuildConversationResponseAsync(access.Value!.Conversation, actorUserId, cancellationToken));
    }

    public async Task<ApplicationResult<ConversationResponse>> UpdateConversationAsync(Guid actorUserId, Guid conversationId, UpdateConversationRequest request, CancellationToken cancellationToken = default)
    {
        var access = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<ConversationResponse>.Failure(access.Error!);
        var (conversation, participant) = access.Value!;
        var updateGroup = request.Title is not null || request.PhotoMediaId is not null || request.RemovePhoto;
        if (updateGroup)
        {
            if (conversation.Type != ConversationType.GROUP || !CanManageConversation(participant.Role)) return Forbidden<ConversationResponse>();
            if (request.PhotoMediaId is not null)
            {
                var media = await mediaService.ValidateGroupCoverImageAsync(actorUserId, request.PhotoMediaId.Value, cancellationToken);
                if (!media.Succeeded) return ApplicationResult<ConversationResponse>.Failure(media.Error!);
            }
            conversation.UpdateGroup(request.Title ?? conversation.Title!, request.RemovePhoto ? null : request.PhotoMediaId ?? conversation.PhotoMediaId);
        }
        if (request.Archived is not null) participant.SetArchived(request.Archived.Value, timeProvider.GetUtcNow());
        if (request.MutedUntilUtc is not null) participant.SetMutedUntil(request.MutedUntilUtc);
        if (request.Nickname is not null) participant.SetNickname(request.Nickname);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        var response = await BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", response, cancellationToken);
        return ApplicationResult<ConversationResponse>.Success(response);
    }

    public async Task<ApplicationResult<ConversationResponse>> AddParticipantsAsync(Guid actorUserId, Guid conversationId, AddConversationParticipantsRequest request, CancellationToken cancellationToken = default)
    {
        var userIds = request.UserIds.ToArray();
        var access = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<ConversationResponse>.Failure(access.Error!);
        var (conversation, actor) = access.Value!;
        if (conversation.Type != ConversationType.GROUP || !CanManageConversation(actor.Role)) return Forbidden<ConversationResponse>();
        var existing = await repository.LoadConversationParticipantsForUpdateAsync(conversationId, cancellationToken);
        var newIds = userIds.Except(existing.Where(participant => participant.LeftAtUtc is null).Select(participant => participant.UserId)).ToArray();
        if (existing.Count(participant => participant.LeftAtUtc is null) + newIds.Length > MaximumGroupSize) return Failure<ConversationResponse>("group_size_limit", $"A group can contain at most {MaximumGroupSize} participants.");
        if (await repository.CountUsersAsync(newIds, cancellationToken) != newIds.Length) return Failure<ConversationResponse>("group_participant_not_found", "Every group participant must be an existing user.", ApplicationErrorType.NOT_FOUND);
        var now = timeProvider.GetUtcNow();
        var latest = await repository.FindLatestMessageAsync(conversationId, cancellationToken);
        foreach (var userId in newIds)
        {
            var target = existing.SingleOrDefault(participant => participant.UserId == userId);
            if (target is null) { target = new ConversationParticipant(conversationId, userId, ConversationParticipantRole.MEMBER, now); repository.AddConversationParticipant(target); }
            else target.Rejoin(ConversationParticipantRole.MEMBER, now);
            if (latest is not null) target.AdvanceReadCursor(latest.Id, latest.CreatedAtUtc, now);
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var response = await BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
        await hubContext.Clients.Users(newIds.Select(id => id.ToString())).SendAsync("ParticipantAdded", new { ConversationId = conversationId, UserIds = newIds }, cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", response, cancellationToken);
        return ApplicationResult<ConversationResponse>.Success(response);
    }

    public async Task<ApplicationResult<bool>> RemoveParticipantAsync(Guid actorUserId, Guid conversationId, Guid userId, CancellationToken cancellationToken = default)
    {
        var access = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<bool>.Failure(access.Error!);
        var (conversation, actor) = access.Value!;
        if (conversation.Type != ConversationType.GROUP) return Failure<bool>("invalid_conversation_type", "Only group conversations have removable participants.");
        var target = await repository.FindParticipantForUpdateAsync(conversationId, userId, cancellationToken);
        if (target is null) return Failure<bool>("participant_not_found", "The participant is not active in this conversation.", ApplicationErrorType.NOT_FOUND);
        if (!CanRemoveParticipant(actor.Role, target.Role, actorUserId == userId)) return Forbidden<bool>();
        target.Leave(timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await hubContext.Clients.User(userId.ToString()).SendAsync("ParticipantRemoved", new { ConversationId = conversationId, UserId = userId }, cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ParticipantRemoved", new { ConversationId = conversationId, UserId = userId }, cancellationToken);
        return ApplicationResult<bool>.Success(true);
    }

    public async Task<ApplicationResult<bool>> ChangeParticipantRoleAsync(Guid actorUserId, Guid conversationId, Guid userId, ChangeConversationParticipantRoleRequest request, CancellationToken cancellationToken = default)
    {
        var role = Enum.Parse<ConversationParticipantRole>(request.Role, true);
        var access = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<bool>.Failure(access.Error!);
        var (conversation, actor) = access.Value!;
        if (conversation.Type != ConversationType.GROUP || actor.Role != ConversationParticipantRole.OWNER) return Forbidden<bool>();
        var target = await repository.FindParticipantForUpdateAsync(conversationId, userId, cancellationToken);
        if (target is null) return Failure<bool>("participant_not_found", "The participant is not active in this conversation.", ApplicationErrorType.NOT_FOUND);
        if (target.Role == ConversationParticipantRole.OWNER) return Conflict<bool>("owner_role_protected", "Transfer ownership before changing the owner's role.");
        target.ChangeRole(role);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", new { ConversationId = conversationId, UserId = userId, Role = role.ToString().ToLowerInvariant() }, cancellationToken);
        return ApplicationResult<bool>.Success(true);
    }

    public async Task<ApplicationResult<bool>> LeaveConversationAsync(Guid actorUserId, Guid conversationId, CancellationToken cancellationToken = default)
    {
        var access = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<bool>.Failure(access.Error!);
        var (conversation, participant) = access.Value!;
        if (conversation.Type != ConversationType.GROUP) return Failure<bool>("invalid_conversation_type", "Direct conversation participants cannot leave the conversation.");
        if (participant.Role == ConversationParticipantRole.OWNER) return Conflict<bool>("owner_must_transfer", "Transfer ownership before leaving this group conversation.");
        participant.Leave(timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ParticipantRemoved", new { ConversationId = conversationId, UserId = actorUserId }, cancellationToken);
        return ApplicationResult<bool>.Success(true);
    }

    public async Task<ApplicationResult<bool>> TransferOwnershipAsync(Guid actorUserId, Guid conversationId, TransferConversationOwnershipRequest request, CancellationToken cancellationToken = default)
    {
        var access = await GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<bool>.Failure(access.Error!);
        var (conversation, owner) = access.Value!;
        if (conversation.Type != ConversationType.GROUP || owner.Role != ConversationParticipantRole.OWNER) return Forbidden<bool>();
        var target = await repository.FindActiveParticipantAsync(conversationId, request.UserId, cancellationToken);
        if (target is null || target.UserId == actorUserId) return Failure<bool>("participant_not_found", "Ownership must be transferred to another active participant.");
        owner.ChangeRole(ConversationParticipantRole.ADMIN);
        target.ChangeRole(ConversationParticipantRole.OWNER);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", new { ConversationId = conversationId, OwnerUserId = target.UserId }, cancellationToken);
        return ApplicationResult<bool>.Success(true);
    }

    internal async Task<ApplicationResult<(Conversation Conversation, ConversationParticipant Participant)>> GetActiveConversationAccessAsync(Guid actorUserId, Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await repository.FindActiveConversationAsync(conversationId, cancellationToken);
        if (conversation is null) return Failure<(Conversation, ConversationParticipant)>("conversation_not_found", "Conversation was not found.", ApplicationErrorType.NOT_FOUND);
        var participant = await repository.FindActiveParticipantAsync(conversationId, actorUserId, cancellationToken);
        return participant is null ? Forbidden<(Conversation, ConversationParticipant)>() : ApplicationResult<(Conversation, ConversationParticipant)>.Success((conversation, participant));
    }

    internal async Task<ApplicationError?> ValidateConversationRelationshipAsync(Conversation conversation, Guid actorUserId, CancellationToken cancellationToken)
    {
        if (conversation.Type != ConversationType.DIRECT) return null;
        var otherUserId = await repository.FindOtherUserIdAsync(conversation, actorUserId, cancellationToken);
        return otherUserId is null
            ? AccessDeniedError
            : await ValidateDirectRelationshipAsync(actorUserId, otherUserId.Value, cancellationToken);
    }

    internal async Task<ApplicationError?> ValidateMessageVisibilityAsync(Guid actorUserId, Message message, CancellationToken cancellationToken)
    {
        if (message.SenderUserId == actorUserId) return null;
        var blockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        return blockedUserIds.Contains(message.SenderUserId)
            ? new ApplicationError("message_access_denied", "You do not have access to this message.", ApplicationErrorType.FORBIDDEN)
            : null;
    }

    internal async Task<Guid[]> GetVisibleRecipientUserIdsAsync(Conversation conversation, Guid senderUserId, CancellationToken cancellationToken)
    {
        var recipients = await repository.LoadRecipientsAsync(conversation, senderUserId, cancellationToken);
        // Group membership survives blocks, while Direct conversations may remain in storage after a block.
        // In both cases a block filters realtime delivery for that pair.
        var blocked = (await relationshipQueries.GetAccessSnapshotAsync(senderUserId, cancellationToken)).BlockedUserIds;
        return recipients.Where(userId => !blocked.Contains(userId)).ToArray();
    }

    internal async Task<Guid[]> GetVisibleRecipientUserIdsForMessageAsync(Conversation conversation, Guid senderUserId, Guid messageSenderUserId, CancellationToken cancellationToken)
    {
        var recipients = await GetVisibleRecipientUserIdsAsync(conversation, senderUserId, cancellationToken);
        if (recipients.Length == 0) return recipients;
        var visibleRecipients = new List<Guid>(recipients.Length);
        foreach (var recipient in recipients)
        {
            var blockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(recipient, cancellationToken)).BlockedUserIds;
            if (!blockedUserIds.Contains(messageSenderUserId)) visibleRecipients.Add(recipient);
        }
        return visibleRecipients.ToArray();
    }

    internal async Task NotifyActiveParticipantsAsync(Conversation conversation, Guid actorUserId, string eventName, object payload, CancellationToken cancellationToken)
    {
        var recipients = await GetVisibleRecipientUserIdsAsync(conversation, actorUserId, cancellationToken);
        if (recipients.Length > 0) await hubContext.Clients.Users(recipients.Select(userId => userId.ToString())).SendAsync(eventName, payload, cancellationToken);
    }

    internal async Task<ConversationResponse> BuildConversationResponseAsync(Conversation conversation, Guid actorUserId, CancellationToken cancellationToken)
    {
        var actor = await repository.LoadActorAsync(conversation, actorUserId, cancellationToken);
        var participants = await repository.LoadParticipantsAsync(conversation, cancellationToken);
        var blocked = (await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var latest = (await LoadLatestMessagesAsync([conversation.Id], blocked, cancellationToken)).GetValueOrDefault(conversation.Id);
        var unread = (await GetUnreadCountsAsync(actorUserId, [conversation.Id], blocked, cancellationToken)).GetValueOrDefault(conversation.Id);
        return MessagesMapper.ToConversationResponse(conversation, actorUserId, actor, latest, unread, participants);
    }

    internal async Task<Dictionary<Guid, IReadOnlyList<ConversationParticipant>>> LoadParticipantMapAsync(IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken)
    {
        if (conversationIds.Count == 0) return [];
        var participants = await repository.LoadConversationParticipantsAsync(conversationIds, cancellationToken);
        return participants.GroupBy(item => item.ConversationId).ToDictionary(group => group.Key, group => (IReadOnlyList<ConversationParticipant>)group.ToArray());
    }

    internal async Task<Dictionary<Guid, int>> GetUnreadCountsAsync(Guid actorUserId, IReadOnlyCollection<Guid> conversationIds, IReadOnlySet<Guid> blockedUserIds, CancellationToken cancellationToken)
    {
        if (conversationIds.Count == 0) return [];
        return await repository.LoadUnreadCountsAsync(actorUserId, conversationIds, blockedUserIds, cancellationToken);
    }

    private async Task<Dictionary<Guid, Message>> LoadLatestMessagesAsync(IReadOnlyCollection<Guid> conversationIds, IReadOnlySet<Guid> blockedUserIds, CancellationToken cancellationToken)
    {
        if (conversationIds.Count == 0) return [];
        var messages = await repository.LoadLatestMessagesAsync(conversationIds, blockedUserIds, cancellationToken);
        return messages.ToDictionary(message => message.ConversationId);
    }

    private async Task<Conversation?> FindDirectConversationAsync(Guid firstUserId, Guid secondUserId, CancellationToken cancellationToken)
    {
        var (userId1, userId2) = firstUserId.CompareTo(secondUserId) < 0 ? (firstUserId, secondUserId) : (secondUserId, firstUserId);
        return await repository.FindDirectConversationAsync(userId1, userId2, cancellationToken);
    }

    private async Task<ApplicationError?> ValidateDirectRelationshipAsync(Guid actorUserId, Guid otherUserId, CancellationToken cancellationToken)
    {
        var snapshot = await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken);
        if (snapshot.BlockedUserIds.Contains(otherUserId)) return new ApplicationError("messaging_blocked", "Messaging is unavailable because one of you has blocked the other.", ApplicationErrorType.FORBIDDEN);
        return snapshot.FriendUserIds.Contains(otherUserId) ? null : new ApplicationError("messaging_requires_friendship", "You can only message friends.", ApplicationErrorType.FORBIDDEN);
    }

    private static bool CanManageConversation(ConversationParticipantRole role) => role is ConversationParticipantRole.OWNER or ConversationParticipantRole.ADMIN;

    private static bool CanRemoveParticipant(ConversationParticipantRole actor, ConversationParticipantRole target, bool self) => target != ConversationParticipantRole.OWNER && (actor == ConversationParticipantRole.OWNER || (actor == ConversationParticipantRole.ADMIN && target == ConversationParticipantRole.MEMBER && !self));

    private static string EncodeConversationCursor(Conversation conversation) =>
        MessageCursorCodec.Encode(new ConversationCursor(conversation.LastMessageAtUtc, conversation.Id));

    private static ApplicationResult<T> Failure<T>(string code, string message, ApplicationErrorType type = ApplicationErrorType.VALIDATION) => ApplicationResult<T>.Failure(new ApplicationError(code, message, type));

    private static ApplicationResult<T> Conflict<T>(string code, string message) => Failure<T>(code, message, ApplicationErrorType.CONFLICT);

    private static ApplicationResult<T> Forbidden<T>() => ApplicationResult<T>.Failure(AccessDeniedError);
}
