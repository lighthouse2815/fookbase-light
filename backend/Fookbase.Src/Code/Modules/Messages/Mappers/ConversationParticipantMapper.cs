using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Messages.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class ConversationParticipantMapper
{
    internal static partial ConversationParticipantResponse ToParticipantResponse(ConversationParticipant participant);

    private static string MapParticipantRole(ConversationParticipantRole value) => value.ToString().ToLowerInvariant();
}
