using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Messages.Hubs;
using Fookbase.Api.Modules.Messages.Mappers;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.SignalR;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class MessageReactionsService(
    MessagesRepository messagesRepository,
    MessageReactionsRepository messageReactionsRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    IHubContext<MessagesHub> messagesHubContext,
    ConversationsService conversationsService)
{
    public async Task<MessageReactionResponse> SetReactionAsync(
        Guid actorUserId,
        Guid messageId,
        SetMessageReactionRequest request,
        CancellationToken cancellationToken = default)
    {
        var type = Enum.Parse<MessageReactionType>(request.Type, true);
        var message = await messagesRepository.FindAsync(
            item => item.Id == messageId, includeDetails: false, cancellationToken: cancellationToken);
        if (message is null || message.DeletedAtUtc is not null)
            throw new BusinessException(ErrorCode.MESSAGE_NOT_FOUND);

        var conversation = await GetReactionConversationAsync(actorUserId, message, cancellationToken);

        var reaction = await messageReactionsRepository.FindReactionForUpdateAsync(messageId, actorUserId, cancellationToken);
        if (reaction is null)
        {
            reaction = new MessageReaction(messageId, actorUserId, type, DateTimeOffset.UtcNow);
            await messageReactionsRepository.InsertAsync(reaction, cancellationToken: cancellationToken);
        }
        else
        {
            reaction.ChangeTo(type, DateTimeOffset.UtcNow);
        }
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        var response = MessageReactionMapper.ToReactionResponse(reaction);
        var recipients = await conversationsService.GetVisibleRecipientUserIdsForMessageAsync(
            conversation, actorUserId, message.SenderUserId, cancellationToken);
        if (recipients.Length > 0)
        {
            await messagesHubContext.Clients.Users(recipients.Select(userId => userId.ToString())).SendAsync(
                "MessageReactionChanged", new { MessageId = messageId, Reaction = response }, cancellationToken);
        }
        return response;
    }

    public async Task RemoveReactionAsync(
        Guid actorUserId,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        var message = await messagesRepository.FindMessageAsync(messageId, cancellationToken);
        if (message is null || message.DeletedAtUtc is not null)
            throw new BusinessException(ErrorCode.MESSAGE_NOT_FOUND);

        var conversation = await GetReactionConversationAsync(actorUserId, message, cancellationToken);

        var reaction = await messageReactionsRepository.FindReactionForUpdateAsync(messageId, actorUserId, cancellationToken);
        if (reaction is not null)
        {
            await messageReactionsRepository.DeleteAsync(reaction, cancellationToken: cancellationToken);
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        }

        var recipients = await conversationsService.GetVisibleRecipientUserIdsForMessageAsync(
            conversation, actorUserId, message.SenderUserId, cancellationToken);
        if (recipients.Length > 0)
        {
            await messagesHubContext.Clients.Users(recipients.Select(userId => userId.ToString())).SendAsync(
                "MessageReactionChanged", new { MessageId = messageId, RemovedUserId = actorUserId }, cancellationToken);
        }
    }

    private async Task<Conversation> GetReactionConversationAsync(
        Guid actorUserId, Message message, CancellationToken cancellationToken)
    {
        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, message.ConversationId, cancellationToken);
        await conversationsService.EnsureConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        await conversationsService.EnsureMessageVisibleAsync(actorUserId, message, cancellationToken);
        return conversation;
    }
}
