using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Repositories;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Friends.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class FriendSuggestionMapper
{
    internal static FriendSuggestionResponse ToSuggestionResponse(
        FriendSuggestionsRepository.SuggestionRow suggestion, string avatarUrl) =>
        MapSuggestion(suggestion, MapSuggestionProfile(suggestion, avatarUrl), relationshipStatus: "none");

    private static partial FriendSuggestionResponse MapSuggestion(
        FriendSuggestionsRepository.SuggestionRow suggestion, FriendSuggestionProfileResponse profile, string relationshipStatus);

    [MapValue(nameof(FriendSuggestionProfileResponse.Username), "")]
    private static partial FriendSuggestionProfileResponse MapSuggestionProfile(
        FriendSuggestionsRepository.SuggestionRow suggestion, string avatarUrl);
}
