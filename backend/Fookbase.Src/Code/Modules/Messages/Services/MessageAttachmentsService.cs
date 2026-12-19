using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class MessageAttachmentsService(
    MessageAttachmentsRepository messageAttachmentsRepository,
    ConversationsService conversationsService,
    UserBlockService userBlockService,
    MediaReadService mediaReadService)
{
    public async Task<MediaReadUrlResponse> CreateMessageMediaReadUrlAsync(Guid actorUserId, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var blockedUserIds = await userBlockService.GetBlockedUserIdsAsync(actorUserId, cancellationToken);
        var candidates = await messageAttachmentsRepository.LoadConversationsWithMediaAsync(actorUserId, mediaId, blockedUserIds, cancellationToken);
        foreach (var conversation in candidates)
        {
            try
            {
                await conversationsService.EnsureConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
            }
            catch (BusinessException exception) when (
                exception.Error.Code == ErrorCode.CONVERSATION_ACCESS_DENIED.Code ||
                exception.Error.Code == ErrorCode.MESSAGING_BLOCKED.Code)
            {
                continue;
            }

            return await mediaReadService.FindReadUrlAsync(mediaId, cancellationToken)
                ?? throw new BusinessException(ErrorCode.MESSAGE_MEDIA_NOT_FOUND);
        }

        throw new BusinessException(ErrorCode.MESSAGE_MEDIA_ACCESS_DENIED);
    }
}
