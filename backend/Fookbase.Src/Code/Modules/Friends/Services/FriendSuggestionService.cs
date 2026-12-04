using Fookbase.Api.Modules.Friends.Mappers;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Friends.Config;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Repositories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class FriendSuggestionService(
    FriendSuggestionsRepository friendSuggestionsRepository,
    UserProfileRepository userProfileRepository,
    IDataProtectionProvider dataProtectionProvider,
    FriendSuggestionOptions friendSuggestionOptions)
{
    public async Task<CursorPageResponse<FriendSuggestionResponse>> GetSuggestionsAsync(
        Guid viewerUserId,
        string? cursorValue,
        int? requestedLimit,
        CancellationToken cancellationToken = default)
    {
        var limit = requestedLimit ?? friendSuggestionOptions.DefaultPageSize;
        var cursor = FriendSuggestionCursor.DecodeOrNull(cursorValue, viewerUserId, dataProtectionProvider);

        var (rows, total) = await friendSuggestionsRepository.GetSuggestionsAsync(
            viewerUserId, cursor, limit, friendSuggestionOptions, cancellationToken);
        var page = rows.Take(limit).ToList();
        var nextCursor = rows.Count > limit
            ? new FriendSuggestionCursor(FriendSuggestionCursor.CurrentVersion, viewerUserId, page[^1].Score, page[^1].UserId)
                .Encode(viewerUserId, dataProtectionProvider)
            : null;
        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync(
            page.Select(row => row.UserId), cancellationToken);
        var response = page.Select(row => FriendSuggestionMapper.ToSuggestionResponse(row,
            profiles.GetValueOrDefault(row.UserId)?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar())).ToList();
        return new CursorPageResponse<FriendSuggestionResponse>(response, nextCursor, total);
    }
}
