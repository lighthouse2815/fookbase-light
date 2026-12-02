using Fookbase.Api.Modules.Ai.Config;
using Fookbase.Api.Modules.Ai.DTOs.Responses;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Ai.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class AiMapper
{
    internal static partial AiChatResponse ToChatResponse(AiChatProviderOptions provider, string content);
}
