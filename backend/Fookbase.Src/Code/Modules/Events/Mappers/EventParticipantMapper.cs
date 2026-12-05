using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Events.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class EventParticipantMapper
{
    internal static partial EventParticipantResponse ToParticipantResponse(
        EventParticipant eventParticipant,
        string displayName,
        string avatarUrl);

    private static string MapParticipantStatus(EventParticipantStatus eventParticipantStatus) => eventParticipantStatus.ToString().ToLowerInvariant();
}
