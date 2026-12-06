using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Fookbase.Api.Modules.Messages.Hubs;

[Authorize]
public sealed class MessagesHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (Context.User?.GetUserIdOrNull() is Guid actorUserId)
        {
            var messagesPresenceService = Context.GetHttpContext()?.RequestServices.GetRequiredService<MessagesPresenceService>();
            if (messagesPresenceService is not null)
            {
                await messagesPresenceService.ConnectedAsync(actorUserId, Context.ConnectionId, Context.ConnectionAborted);
                var onlineUserIds = await messagesPresenceService.GetVisibleOnlineUserIdsAsync(actorUserId, Context.ConnectionAborted);
                await Clients.Caller.SendAsync("PresenceSnapshot", new { UserIds = onlineUserIds }, Context.ConnectionAborted);
            }
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.User?.GetUserIdOrNull() is Guid actorUserId)
        {
            var messagesPresenceService = Context.GetHttpContext()?.RequestServices.GetRequiredService<MessagesPresenceService>();
            if (messagesPresenceService is not null)
            {
                await messagesPresenceService.DisconnectedAsync(actorUserId, Context.ConnectionId, CancellationToken.None);
            }
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task Typing(Guid conversationId, MessagesService messagesService)
    {
        if (Context.User?.GetUserIdOrNull() is not Guid actorUserId)
        {
            return;
        }

        try
        {
            await messagesService.NotifyTypingAsync(actorUserId, conversationId, Context.ConnectionAborted);
        }
        catch (BusinessException exception) when (exception.Error.Code == ErrorCode.CONVERSATION_NOT_FOUND.Code ||
            exception.Error.Code == ErrorCode.CONVERSATION_ACCESS_DENIED.Code)
        {
            // Typing is transient and clients can send it after losing access to a conversation.
        }
    }
}
