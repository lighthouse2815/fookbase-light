using Fookbase.Api.Modules.Friends.Mappers;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Friends.Config;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class FriendSuggestionService(
    FriendSuggestionsRepository repository,
    IDataProtectionProvider protectionProvider,
    FriendSuggestionOptions options)
{
    public async Task<ApplicationResult<CursorPageResponse<FriendSuggestionResponse>>> GetSuggestionsAsync(
        Guid viewerUserId,
        string? cursorValue,
        int? requestedLimit,
        CancellationToken cancellationToken = default)
    {
        var limit = requestedLimit ?? options.DefaultPageSize;
        var cursor = FriendSuggestionCursor.DecodeOrNull(cursorValue, viewerUserId, protectionProvider);

        var (rows, total) = await repository.GetSuggestionsAsync(viewerUserId, cursor, limit, options, cancellationToken);
        var page = rows.Take(limit).ToList();
        var nextCursor = rows.Count > limit
            ? new FriendSuggestionCursor(FriendSuggestionCursor.CurrentVersion, viewerUserId, page[^1].Score, page[^1].UserId)
                .Encode(viewerUserId, protectionProvider)
            : null;
        var response = page.Select(FriendsMapper.ToSuggestionResponse).ToList();
        return ApplicationResult<CursorPageResponse<FriendSuggestionResponse>>.Success(
            new CursorPageResponse<FriendSuggestionResponse>(response, nextCursor, total));
    }
}
