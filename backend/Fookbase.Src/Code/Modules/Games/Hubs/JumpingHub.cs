using Fookbase.Api.Modules.Games.Services;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Profile.Repositories;
using Microsoft.AspNetCore.Authorization;

namespace Fookbase.Api.Modules.Games.Hubs;

[Authorize]
public sealed class JumpingHub(
    [FromKeyedServices("jumping")] GameRoomService roomService,
    UserProfileRepository userProfiles)
    : GameRoomHub(roomService, "jumping")
{
    public override async Task OnConnectedAsync()
    {
        if (Context.User?.GetUserIdOrNull() is { } userId)
        {
            var profiles = await userProfiles.LoadAuthorIdentitiesAsync([userId], Context.ConnectionAborted);
            Context.Items[nameof(AuthorName)] = profiles.GetValueOrDefault(userId)?.DisplayName;
        }

        await base.OnConnectedAsync();
    }

    private string AuthorName =>
        Context.Items.TryGetValue(nameof(AuthorName), out var name) && name is string displayName
            ? displayName
            : "Bạn chơi";

    public Task UpdatePlayer(JumpingPlayerUpdate update)
    {
        if (!double.IsFinite(update.Height) || update.Height is < 0 or > 220 ||
            update.Score is < 0 or > 100_000 || update.Phase is not ("playing" or "over"))
        {
            return Task.CompletedTask;
        }

        return BroadcastPlayerAsync(update.RoundId, new
        {
            ConnectionId = Context.ConnectionId,
            Username = AuthorName,
            update.RoundId, update.Height, update.Phase, update.Score
        });
    }
}

public sealed record JumpingPlayerUpdate(Guid RoundId, double Height, string Phase, int Score);
