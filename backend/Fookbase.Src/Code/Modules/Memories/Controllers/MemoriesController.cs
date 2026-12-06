using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Memories.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Memories.Controllers;

[ApiController]
[Authorize]
[Route("api/memories")]
public sealed class MemoriesController(MemoriesService memoriesService) : ControllerBase
{
    [HttpGet("today")]
    public async Task<IResult> GetTodayAsync(CancellationToken cancellationToken) =>
        Results.Ok(
            await memoriesService.GetTodayAsync(
                User.GetUserId(),
                cancellationToken));
}
