using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Events.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class EventInvitationMapper
{
    internal static partial EventInvitationResponse ToInvitationResponse(
        EventInvitation eventInvitation,
        EventInvitationSummary? Event = null,
        string? inviterDisplayName = null,
        string? inviterAvatarUrl = null);

    private static string MapInvitationStatus(EventInvitationStatus eventInvitationStatus) => eventInvitationStatus.ToString().ToLowerInvariant();
}
