using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Posts.Controllers;

[ApiController]
[Route("api/hashtags")]
public sealed class HashtagsController(HashtagsService hashtagsService) : ControllerBase
{
    [HttpGet("{tag}/posts")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicPosts)]
    [AllowAnonymous]
    public async Task<IResult> GetHashtagPostsAsync(
        [FromRoute] string tag,
        CancellationToken cancellationToken,
        [FromQuery] string? cursor = null,
        [FromQuery] int limit = HashtagsService.DefaultPageSize)
    {
        var viewerUserId = User.Identity?.IsAuthenticated == true ? User.GetUserId() : (Guid?)null;

        var result = await hashtagsService.GetHashtagPostsAsync(viewerUserId, tag, cursor, limit, cancellationToken);
        return result.Succeeded ? Results.Ok(result.Value) : result.Error!.ToHttpResult();
    }
}
