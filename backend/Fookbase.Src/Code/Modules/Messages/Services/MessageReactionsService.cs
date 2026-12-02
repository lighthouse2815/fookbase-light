using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Messages.Hubs;
using Fookbase.Api.Modules.Messages.Mappers;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Shared.Common;
using Microsoft.AspNetCore.SignalR;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class MessageReactionsService(
    MessagesRepository repository,
    IRepository<MessageReaction> reactionRepository,
    FookbaseUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IHubContext<MessagesHub> hubContext,
    ConversationsService conversations)
{
    public async Task<ApplicationResult<MessageReactionResponse>> SetReactionAsync(
        Guid actorUserId,
        Guid messageId,
        SetMessageReactionRequest request,
        CancellationToken cancellationToken = default)
    {
        var type = Enum.Parse<MessageReactionType>(request.Type, true);
        var message = await repository.FindMessageAsync(messageId, cancellationToken);
        if (message is null || message.DeletedAtUtc is not null)
            return ApplicationResult<MessageReactionResponse>.Failure(MessagesService.MessageNotFoundError);

        var access = await GetReactionConversationAsync(actorUserId, message, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<MessageReactionResponse>.Failure(access.Error!);

        var reaction = await repository.FindReactionForUpdateAsync(messageId, actorUserId, cancellationToken);
        if (reaction is null)
        {
            reaction = new MessageReaction(messageId, actorUserId, type, timeProvider.GetUtcNow());
            await reactionRepository.InsertAsync(reaction, cancellationToken: cancellationToken);
        }
        else
        {
            reaction.ChangeTo(type, timeProvider.GetUtcNow());
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var response = MessagesMapper.ToReactionResponse(reaction);
        var recipients = await conversations.GetVisibleRecipientUserIdsForMessageAsync(
            access.Value!, actorUserId, message.SenderUserId, cancellationToken);
        if (recipients.Length > 0)
        {
            await hubContext.Clients.Users(recipients.Select(userId => userId.ToString())).SendAsync(
                "MessageReactionChanged", new { MessageId = messageId, Reaction = response }, cancellationToken);
        }
        return ApplicationResult<MessageReactionResponse>.Success(response);
    }

    public async Task<ApplicationResult<bool>> RemoveReactionAsync(
        Guid actorUserId,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        var message = await repository.FindMessageForRemoveReactionAsync(messageId, cancellationToken);
        if (message is null || message.DeletedAtUtc is not null)
            return ApplicationResult<bool>.Failure(MessagesService.MessageNotFoundError);

        var access = await GetReactionConversationAsync(actorUserId, message, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<bool>.Failure(access.Error!);

        var reaction = await repository.FindReactionForUpdateAsync(messageId, actorUserId, cancellationToken);
        if (reaction is not null)
        {
            await reactionRepository.DeleteAsync(reaction, cancellationToken: cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var recipients = await conversations.GetVisibleRecipientUserIdsForMessageAsync(
            access.Value!, actorUserId, message.SenderUserId, cancellationToken);
        if (recipients.Length > 0)
        {
            await hubContext.Clients.Users(recipients.Select(userId => userId.ToString())).SendAsync(
                "MessageReactionChanged", new { MessageId = messageId, RemovedUserId = actorUserId }, cancellationToken);
        }
        return ApplicationResult<bool>.Success(true);
    }

    private async Task<ApplicationResult<Conversation>> GetReactionConversationAsync(
        Guid actorUserId, Message message, CancellationToken cancellationToken)
    {
        var access = await conversations.GetActiveConversationAccessAsync(actorUserId, message.ConversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<Conversation>.Failure(access.Error!);

        var conversation = access.Value!.Conversation;
        var relationshipError = await conversations.ValidateConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        if (relationshipError is not null) return ApplicationResult<Conversation>.Failure(relationshipError);

        var visibilityError = await conversations.ValidateMessageVisibilityAsync(actorUserId, message, cancellationToken);
        return visibilityError is null
            ? ApplicationResult<Conversation>.Success(conversation)
            : ApplicationResult<Conversation>.Failure(visibilityError);
    }
}
