using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Events.Mappers;
using Fookbase.Api.Modules.Events.Repositories;
using Fookbase.Api.Modules.Users.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Events.Services;

public sealed class EventResponseLoader(EventsRepository repository, EventAccessService access)
{
    internal async Task<EventResponse> LoadAsync(Event item, Guid? viewer, CancellationToken ct)
    {
        var host = await HostAsync(item, ct);
        var counts = await repository.QueryParticipantCounts(item).Select(x => new { x.Key, Count = x.Count() }).ToListAsync(ct);
        var participant = viewer is null ? null : await repository.FindParticipationStatusAsync(item, viewer, ct);
        var manage = viewer is not null && await access.CanManageAsync(item, viewer.Value, ct);
        var post = viewer is not null && await access.CanPostAsync(item, viewer.Value, ct);
        return EventsMapper.ToEventResponse(
            item,
            host,
            counts.Where(x => x.Key == EventParticipantStatus.GOING).Select(x => x.Count).FirstOrDefault(),
            counts.Where(x => x.Key == EventParticipantStatus.INTERESTED).Select(x => x.Count).FirstOrDefault(),
            participant?.Status.ToString().ToLowerInvariant(),
            manage,
            post);
    }

    private async Task<EventHostResponse> HostAsync(Event item, CancellationToken ct)
    {
        if (item.HostType == EventHostType.GROUP)
        {
            var x = await repository.QueryGroupHost(item).Select(x => new { x.Name }).SingleOrDefaultAsync(ct);
            return EventsMapper.ToHostResponse(item, "group", x?.Name ?? "Group");
        }
        if (item.HostType == EventHostType.PAGE)
        {
            var x = await repository.QueryPageHost(item).Select(x => new { x.Name, x.Username, x.AvatarMediaId }).SingleOrDefaultAsync(ct);
            return EventsMapper.ToHostResponse(
                item,
                "page",
                x?.Name ?? "Page",
                x?.Username,
                x?.AvatarMediaId is null ? null : $"/api/pages/{item.HostId}/avatar");
        }
        var u = await repository.QueryUserHost(item)
            .Select(profile => new { profile.DisplayName, Username = profile.User.UserName, profile.AvatarMediaId })
            .SingleOrDefaultAsync(ct);
        return EventsMapper.ToHostResponse(
            item,
            "user",
            u?.DisplayName ?? "User",
            u is null ? null : PublicProfileHandle.From(u.Username),
            UserProfileRoutes.AvatarUrl(item.HostId, u?.AvatarMediaId));
    }
}
