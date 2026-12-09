using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Messages.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class MessageReactionMapper
{
    internal static partial MessageReactionResponse ToReactionResponse(MessageReaction reaction);

    private static string MapReactionType(MessageReactionType value) => value.ToString().ToLowerInvariant();
}
