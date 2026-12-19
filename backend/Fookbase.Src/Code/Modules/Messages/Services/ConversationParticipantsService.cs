using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Messages.Hubs;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.SignalR;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class ConversationParticipantsService(
    ConversationParticipantsRepository conversationParticipantsRepository,
    MessagesRepository messagesRepository,
    MessageNotificationsRepository messageNotificationsRepository,
    ConversationsService conversationsService,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    IHubContext<MessagesHub> messagesHubContext,
    UserBlockService userBlockService)
{
    public async Task MarkConversationReadAsync(Guid actorUserId, Guid conversationId, MarkConversationReadRequest request, CancellationToken cancellationToken = default)
    {
        var (conversation, participant) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        await conversationsService.EnsureConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        var blockedUserIds = await userBlockService.GetBlockedUserIdsAsync(actorUserId, cancellationToken);
        var lastRead = request.LastReadMessageId is null
            ? await messagesRepository.FindLatestVisibleMessageAsync(conversationId, blockedUserIds, cancellationToken)
            : await messagesRepository.FindVisibleMessageForUpdateAsync(conversationId, request.LastReadMessageId.Value, blockedUserIds, cancellationToken);
        if (lastRead is null)
        {
            throw new BusinessException(ErrorCode.MESSAGE_NOT_FOUND with { Message = "Không tìm thấy tin nhắn trong cuộc trò chuyện này." });
        }
        var now = DateTimeOffset.UtcNow;
        if (!participant.AdvanceReadCursor(lastRead.Id, lastRead.CreatedAtUtc, now)) return;
        if (conversation.Type == ConversationType.DIRECT)
        {
            await messagesRepository.MarkMessagesReadAsync(conversationId, actorUserId, lastRead, now, cancellationToken);
        }
        await messageNotificationsRepository.MarkMessageNotificationsReadAsync(
            actorUserId, conversationId, lastRead.CreatedAtUtc, now, cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        var response = new MessagesReadResponse(conversationId, actorUserId, lastRead.Id, now);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "ReadCursorAdvanced", response, cancellationToken);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "MessagesRead", response, cancellationToken);
    }

    public async Task<ConversationResponse> AddParticipantsAsync(Guid actorUserId, Guid conversationId, AddConversationParticipantsRequest request, CancellationToken cancellationToken = default)
    {
        var userIds = request.UserIds.ToArray();
        var (conversation, actor) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP || !ConversationsService.CanManageConversation(actor.Role)) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        var existing = await conversationParticipantsRepository.LoadConversationParticipantsForUpdateAsync(conversationId, cancellationToken);
        var newIds = userIds.Except(existing.Where(participant => participant.LeftAtUtc is null).Select(participant => participant.UserId)).ToArray();
        if (existing.Count(participant => participant.LeftAtUtc is null) + newIds.Length > ConversationsService.MaximumGroupSize)
        {
            throw new BusinessException(ErrorCode.CONVERSATION_GROUP_SIZE_LIMIT with
            {
                Message = $"Cuộc trò chuyện nhóm chỉ có thể có tối đa {ConversationsService.MaximumGroupSize} thành viên."
            });
        }
        if (await conversationParticipantsRepository.CountUsersAsync(newIds, cancellationToken) != newIds.Length) throw new BusinessException(ErrorCode.GROUP_CONVERSATION_PARTICIPANT_NOT_FOUND);
        var now = DateTimeOffset.UtcNow;
        var latest = await messagesRepository.FindLatestMessageAsync(conversationId, cancellationToken);
        foreach (var userId in newIds)
        {
            var target = existing.SingleOrDefault(participant => participant.UserId == userId);
            if (target is null)
            {
                target = new ConversationParticipant(conversationId, userId, ConversationParticipantRole.MEMBER, now);
                conversationParticipantsRepository.AddConversationParticipant(target);
            }
            else
            {
                target.Rejoin(ConversationParticipantRole.MEMBER, now);
            }

            if (latest is not null) target.AdvanceReadCursor(latest.Id, latest.CreatedAtUtc, now);
        }
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        var response = await conversationsService.BuildConversationResponseAsync(conversation, actorUserId, cancellationToken);
        await messagesHubContext.Clients.Users(newIds.Select(id => id.ToString())).SendAsync("ParticipantAdded", new { ConversationId = conversationId, UserIds = newIds }, cancellationToken);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", response, cancellationToken);
        return response;
    }

    public async Task RemoveParticipantAsync(Guid actorUserId, Guid conversationId, Guid userId, CancellationToken cancellationToken = default)
    {
        var (conversation, actor) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP) throw new BusinessException(ErrorCode.INVALID_CONVERSATION_TYPE);
        var target = await conversationParticipantsRepository.FindAsync(
            item => item.ConversationId == conversationId && item.UserId == userId && item.LeftAtUtc == null,
            includeDetails: false,
            cancellationToken: cancellationToken);
        if (target is null) throw new BusinessException(ErrorCode.CONVERSATION_PARTICIPANT_NOT_FOUND);
        if (!CanRemoveParticipant(actor.Role, target.Role, actorUserId == userId)) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        target.Leave(DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await messagesHubContext.Clients.User(userId.ToString()).SendAsync("ParticipantRemoved", new { ConversationId = conversationId, UserId = userId }, cancellationToken);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "ParticipantRemoved", new { ConversationId = conversationId, UserId = userId }, cancellationToken);
    }

    public async Task ChangeParticipantRoleAsync(Guid actorUserId, Guid conversationId, Guid userId, ChangeConversationParticipantRoleRequest request, CancellationToken cancellationToken = default)
    {
        var role = Enum.Parse<ConversationParticipantRole>(request.Role, true);
        var (conversation, actor) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP || actor.Role != ConversationParticipantRole.OWNER) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        var target = await conversationParticipantsRepository.FindAsync(
            item => item.ConversationId == conversationId && item.UserId == userId && item.LeftAtUtc == null,
            includeDetails: false,
            cancellationToken: cancellationToken);
        if (target is null) throw new BusinessException(ErrorCode.CONVERSATION_PARTICIPANT_NOT_FOUND);
        if (target.Role == ConversationParticipantRole.OWNER) throw new BusinessException(ErrorCode.CONVERSATION_OWNER_ROLE_PROTECTED);
        target.ChangeRole(role);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", new { ConversationId = conversationId, UserId = userId, Role = role.ToString().ToLowerInvariant() }, cancellationToken);
    }

    public async Task LeaveConversationAsync(Guid actorUserId, Guid conversationId, CancellationToken cancellationToken = default)
    {
        var (conversation, participant) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP) throw new BusinessException(ErrorCode.INVALID_CONVERSATION_TYPE);
        if (participant.Role == ConversationParticipantRole.OWNER) throw new BusinessException(ErrorCode.CONVERSATION_OWNER_MUST_TRANSFER);
        participant.Leave(DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "ParticipantRemoved", new { ConversationId = conversationId, UserId = actorUserId }, cancellationToken);
    }

    public async Task TransferOwnershipAsync(Guid actorUserId, Guid conversationId, TransferConversationOwnershipRequest request, CancellationToken cancellationToken = default)
    {
        var (conversation, owner) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (conversation.Type != ConversationType.GROUP || owner.Role != ConversationParticipantRole.OWNER) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        var target = await conversationParticipantsRepository.FindAsync(
            item => item.ConversationId == conversationId && item.UserId == request.UserId && item.LeftAtUtc == null,
            includeDetails: false,
            cancellationToken: cancellationToken);
        if (target is null || target.UserId == actorUserId) throw new BusinessException(ErrorCode.INVALID_CONVERSATION_OWNERSHIP_TARGET);
        owner.ChangeRole(ConversationParticipantRole.ADMIN);
        target.ChangeRole(ConversationParticipantRole.OWNER);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "ConversationUpdated", new { ConversationId = conversationId, OwnerUserId = target.UserId }, cancellationToken);
    }

    private static bool CanRemoveParticipant(
        ConversationParticipantRole actor, ConversationParticipantRole target, bool self) =>
        target != ConversationParticipantRole.OWNER &&
        (actor == ConversationParticipantRole.OWNER ||
         (actor == ConversationParticipantRole.ADMIN && target == ConversationParticipantRole.MEMBER && !self));
}
