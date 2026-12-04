using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Repositories;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class FriendSuggestionService(
    FriendSuggestionsRepository friendSuggestionsRepository)
{
    public Task<PagedResponse<FriendSuggestionResponse>> GetSuggestionsAsync(
        Guid viewerUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        return friendSuggestionsRepository.GetSuggestionsAsync(
            viewerUserId, 
            offset, 
            limit, 
            cancellationToken);
    }
}
        
