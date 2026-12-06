using Fookbase.Api.Modules.Messages.Repositories;
using System.Collections.Concurrent;
using Fookbase.Api.Modules.Messages.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Fookbase.Api.Modules.Messages.Services;

/// <summary>
/// In-memory presence for one API instance. Scaling SignalR/presence across instances
/// needs a shared backplane and is intentionally deferred.
/// </summary>
public sealed class MessagesPresenceService(
    IServiceScopeFactory serviceScopeFactory,
    IHubContext<MessagesHub> messagesHubContext)
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> connections = [];

    public async Task ConnectedAsync(Guid userId, string connectionId, CancellationToken cancellationToken)
    {
        var userConnections = connections.GetOrAdd(userId, _ => []);
        if (userConnections.TryAdd(connectionId, 0) && userConnections.Count == 1)
        {
            await BroadcastAsync(userId, true, cancellationToken);
        }
    }

    public async Task DisconnectedAsync(Guid userId, string connectionId, CancellationToken cancellationToken)
    {
        if (!connections.TryGetValue(userId, out var userConnections))
        {
            return;
        }

        userConnections.TryRemove(connectionId, out _);
        if (!userConnections.IsEmpty || !connections.TryRemove(userId, out _))
        {
            return;
        }

        await BroadcastAsync(userId, false, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetVisibleOnlineUserIdsAsync(Guid viewerUserId, CancellationToken cancellationToken)
    {
        var onlineUserIds = connections
            .Where(entry => !entry.Value.IsEmpty && entry.Key != viewerUserId)
            .Select(entry => entry.Key)
            .ToArray();
        if (onlineUserIds.Length == 0)
        {
            return [];
        }

        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var messagesRepository = scope.ServiceProvider.GetRequiredService<MessagesRepository>();
        var conversationIds = await messagesRepository.LoadActiveConversationIdsAsync(viewerUserId, cancellationToken);
        if (conversationIds.Length == 0)
        {
            return [];
        }

        var blockedUserIds = await messagesRepository.LoadBlockedUserIdsAsync(viewerUserId, cancellationToken);
        return await messagesRepository.LoadVisibleOnlineParticipantsAsync(conversationIds, onlineUserIds, blockedUserIds, cancellationToken);
    }

    private async Task BroadcastAsync(Guid subjectUserId, bool isOnline, CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var messagesRepository = scope.ServiceProvider.GetRequiredService<MessagesRepository>();
        var conversationIds = await messagesRepository.LoadActiveConversationIdsAsync(subjectUserId, cancellationToken);
        if (conversationIds.Length == 0)
        {
            return;
        }

        var blockedUserIds = await messagesRepository.LoadBlockedUserIdsAsync(subjectUserId, cancellationToken);
        var recipients = await messagesRepository.LoadPresenceRecipientsAsync(conversationIds, subjectUserId, blockedUserIds, cancellationToken);
        if (recipients.Length > 0)
        {
            await messagesHubContext.Clients.Users(recipients.Select(userId => userId.ToString())).SendAsync(
                "PresenceChanged",
                new { UserId = subjectUserId, IsOnline = isOnline },
                cancellationToken);
        }
    }
}
