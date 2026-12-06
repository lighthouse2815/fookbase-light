using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Search.DTOs.Requests;
using Fookbase.Api.Modules.Search.Services;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Fookbase.Api.Modules.Search.Controllers;

[ApiController]
[Authorize]
[Route("api/search")]
public sealed class SearchController(SearchService searchService) : ControllerBase
{
    [HttpGet("profiles")]
    [HttpGet("/api/user-profiles/search")]
    public Task<IResult> SearchProfilesAsync(
        string? query,
        CancellationToken cancellationToken,
        [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu không được âm.")]
        int offset = 0,
        [Range(1, 25, ErrorMessage = "Số hồ sơ mỗi trang phải từ {1} đến {2}.")]
        int limit = 20) =>
        ExecuteSearchAsync(userId => searchService.SearchProfilesAsync(query, offset, limit, userId, cancellationToken));

    [HttpGet]
    [EnableRateLimiting("search")]
    public Task<IResult> SearchAsync(
        [FromQuery] SearchRequest request,
        CancellationToken cancellationToken) =>
        ExecuteSearchAsync(userId => searchService.SearchAsync(
            userId, request.Query, request.Type, request.Cursor, request.Limit, cancellationToken));

    [HttpGet("suggestions")]
    [EnableRateLimiting("search")]
    public Task<IResult> SuggestionsAsync(
        [FromQuery] SearchSuggestionsRequest request,
        CancellationToken cancellationToken) =>
        ExecuteSearchAsync(userId => searchService.GetSuggestionsAsync(
            userId, request.Query, request.Limit, cancellationToken));

    private async Task<IResult> ExecuteSearchAsync<T>(Func<Guid, Task<T>> execute)
    {
        try
        {
            var response = await execute(User.GetUserId());
            return Results.Ok(response);
        }
        catch (BusinessException exception)
        {
            return exception.Error.ToHttpResult();
        }
    }
}
