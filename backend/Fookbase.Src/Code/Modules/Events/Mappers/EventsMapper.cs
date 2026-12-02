using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Events.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class EventsMapper
{
    [MapPropertyFromSource(nameof(EventResponse.CoverUrl), Use = nameof(CoverUrl))]
    internal static partial EventResponse ToEventResponse(
        Event item, EventHostResponse displayHost, int goingCount, int interestedCount,
        string? viewerRsvpStatus, bool canManage, bool canPost);

    [MapProperty(nameof(Event.HostId), nameof(EventHostResponse.Id))]
    internal static partial EventHostResponse ToHostResponse(
        Event item, string type, string name, string? username = null, string? avatarUrl = null);

    internal static partial EventParticipantResponse ToParticipantResponse(
        EventParticipant participant, string username, string displayName, string? avatarUrl);

    [MapProperty(nameof(EventInvitation.EventId), nameof(EventInvitationResponse.EventId))]
    internal static partial EventInvitationResponse ToInvitationResponse(EventInvitation invitation, EventResponse? Event);

    private static string? CoverUrl(Event item) => item.CoverMediaId is null ? null : $"/api/events/{item.Id}/cover";

    private static string MapPrivacy(EventPrivacy value) => value.ToString().ToLowerInvariant();

    private static string MapLocationType(EventLocationType value) => value.ToString().ToLowerInvariant();

    private static string MapStatus(EventStatus value) => value.ToString().ToLowerInvariant();

    private static string MapParticipantStatus(EventParticipantStatus value) => value.ToString().ToLowerInvariant();

    private static string MapInvitationStatus(EventInvitationStatus value) => value.ToString().ToLowerInvariant();
}
