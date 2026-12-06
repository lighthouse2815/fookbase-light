using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Events.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class EventsMapper
{
    internal static partial EventResponse ToEventResponse(
        Event eventEntity,
        EventHostResponse displayHost,
        string? coverUrl,
        int goingCount,
        int interestedCount,
        string? viewerRsvpStatus,
        DateTimeOffset? viewerRespondedAtUtc,
        bool canManage,
        bool canPost);

    [MapProperty(nameof(Event.HostId), nameof(EventHostResponse.Id))]
    internal static partial EventHostResponse ToHostResponse(
        Event eventEntity,
        string type,
        string name,
        string? username = null,
        string? avatarUrl = null);

    private static string MapPrivacy(EventPrivacy eventPrivacy) => eventPrivacy.ToString().ToLowerInvariant();

    private static string MapLocationType(EventLocationType eventLocationType) => eventLocationType.ToString().ToLowerInvariant();

    private static string MapStatus(EventStatus eventStatus) => eventStatus.ToString().ToLowerInvariant();
}
