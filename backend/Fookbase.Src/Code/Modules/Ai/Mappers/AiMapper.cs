using Fookbase.Api.Modules.Ai.Config;
using Fookbase.Api.Modules.Ai.DTOs.Responses;
using Fookbase.Api.Modules.Search.DTOs.Responses;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Ai.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class AiMapper
{
    [MapperIgnoreTarget(nameof(AiChatResponse.Users))]
    [MapperIgnoreTarget(nameof(AiChatResponse.Posts))]
    internal static partial AiChatResponse ToChatResponse(AiChatProviderOptions provider, string content);

    internal static partial AiUserSearchResponse ToUserSearchResponse(SearchPersonResponse person);
}
