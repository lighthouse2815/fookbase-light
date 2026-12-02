using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Groups.Controllers;

[ApiController]
[Authorize]
[Route("api/groups")]
public sealed class GroupsController(
    GroupsService groups,
    GroupMembershipService membership,
    GroupInvitationsService invitations,
    GroupPostsService posts,
    GroupRulesService rules,
    MediaReadService mediaRead) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> CreateAsync(
        CreateGroupRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await groups.CreateAsync(actorUserId, request, cancellationToken);
        return result.Succeeded
            ? Created($"/api/groups/{result.Value!.Id}", result.Value)
            : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [AllowAnonymous]
    [HttpGet("{groupId:guid}")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicGroups)]
    public async Task<IActionResult> GetAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var result = await groups.GetAsync(groupId, TryGetViewerUserId(User), cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpGet("mine")]
    public async Task<IActionResult> GetMineAsync(
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await groups.GetMineAsync(actorUserId, request.Cursor, request.Limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [AllowAnonymous]
    [HttpGet("discover")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.GroupDiscovery)]
    public async Task<IActionResult> DiscoverAsync(
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken,
        string? query = null)
    {
        var result = await groups.DiscoverAsync(query, request.Cursor, request.Limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpGet("feed")]
    public async Task<IActionResult> GetFeedAsync(
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await posts.GetFeedAsync(actorUserId, request.Cursor, request.Limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpGet("invites/mine")]
    public async Task<IActionResult> GetMyInvitesAsync(
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await invitations.GetMyInvitesAsync(actorUserId, request.Cursor, request.Limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [AllowAnonymous]
    [HttpGet("{groupId:guid}/cover")]
    public async Task<IActionResult> GetCoverAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var mediaId = await groups.GetCoverMediaIdAsync(
            groupId,
            TryGetViewerUserId(User),
            cancellationToken);
        if (!mediaId.Succeeded)
        {
            return new ObjectResult(mediaId.Error!.ToProblemDetails()) { StatusCode = mediaId.Error!.ToStatusCode() };
        }

        var readUrl = await mediaRead.CreateReadUrlAsync(mediaId.Value!, cancellationToken);
        return readUrl.Succeeded ? Redirect(readUrl.Value!.Url) : NotFound();
    }

    [HttpGet("{groupId:guid}/cover/access")]
    public async Task<IActionResult> GetCoverAccessAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var mediaId = await groups.GetCoverMediaIdAsync(groupId, actorUserId, cancellationToken);
        if (!mediaId.Succeeded)
        {
            return new ObjectResult(mediaId.Error!.ToProblemDetails()) { StatusCode = mediaId.Error!.ToStatusCode() };
        }

        var readUrl = await mediaRead.CreateReadUrlAsync(mediaId.Value!, cancellationToken);
        return readUrl.Succeeded ? Ok(readUrl.Value) : NotFound();
    }

    [HttpPatch("{groupId:guid}")]
    public async Task<IActionResult> UpdateAsync(
        Guid groupId,
        UpdateGroupRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await groups.UpdateAsync(actorUserId, groupId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpDelete("{groupId:guid}")]
    public async Task<IActionResult> DeleteAsync(
        Guid groupId,
        CancellationToken cancellationToken) =>
        await ExecuteAsync(actorUserId => groups.DeleteAsync(actorUserId, groupId, cancellationToken));

    [HttpPost("{groupId:guid}/join")]
    public async Task<IActionResult> JoinAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await membership.JoinAsync(actorUserId, groupId, cancellationToken);
        if (!result.Succeeded)
        {
            return new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
        }

        return result.Value is null ? Ok() : Ok(result.Value);
    }

    [HttpPost("{groupId:guid}/leave")]
    public async Task<IActionResult> LeaveAsync(
        Guid groupId,
        CancellationToken cancellationToken) =>
        await ExecuteAsync(actorUserId => membership.LeaveAsync(actorUserId, groupId, cancellationToken));

    [AllowAnonymous]
    [HttpGet("{groupId:guid}/members")]
    public async Task<IActionResult> GetMembersAsync(
        Guid groupId,
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken)
    {
        var result = await membership.GetMembersAsync(
            groupId,
            TryGetViewerUserId(User),
            request.Cursor,
            request.Limit,
            cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpPatch("{groupId:guid}/members/{userId:guid}/role")]
    public async Task<IActionResult> ChangeMemberRoleAsync(
        Guid groupId,
        Guid userId,
        ChangeGroupMemberRoleRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await membership.ChangeMemberRoleAsync(
            actorUserId,
            groupId,
            userId,
            request,
            cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpDelete("{groupId:guid}/members/{userId:guid}")]
    public async Task<IActionResult> RemoveMemberAsync(
        Guid groupId,
        Guid userId,
        CancellationToken cancellationToken) =>
        await ExecuteAsync(
            actorUserId => membership.RemoveMemberAsync(actorUserId, groupId, userId, cancellationToken));

    [HttpGet("{groupId:guid}/join-requests")]
    public async Task<IActionResult> GetJoinRequestsAsync(
        Guid groupId,
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await membership.GetJoinRequestsAsync(
            actorUserId,
            groupId,
            request.Cursor,
            request.Limit,
            cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpPost("{groupId:guid}/join-requests/{requestId:guid}/approve")]
    public async Task<IActionResult> ApproveJoinRequestAsync(
        Guid groupId,
        Guid requestId,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await membership.ApproveJoinRequestAsync(
            actorUserId,
            groupId,
            requestId,
            cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpPost("{groupId:guid}/join-requests/{requestId:guid}/decline")]
    public async Task<IActionResult> DeclineJoinRequestAsync(
        Guid groupId,
        Guid requestId,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await membership.DeclineJoinRequestAsync(
            actorUserId,
            groupId,
            requestId,
            cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpPost("{groupId:guid}/invites")]
    public async Task<IActionResult> InviteAsync(
        Guid groupId,
        CreateGroupInviteRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await invitations.InviteAsync(actorUserId, groupId, request, cancellationToken);
        return result.Succeeded
            ? Created($"/api/groups/{groupId}/invites/{result.Value!.Id}", result.Value)
            : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpPost("{groupId:guid}/invites/{inviteId:guid}/accept")]
    public async Task<IActionResult> AcceptInviteAsync(
        Guid groupId,
        Guid inviteId,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await invitations.AcceptInviteAsync(actorUserId, groupId, inviteId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpPost("{groupId:guid}/invites/{inviteId:guid}/decline")]
    public async Task<IActionResult> DeclineInviteAsync(
        Guid groupId,
        Guid inviteId,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await invitations.DeclineInviteAsync(actorUserId, groupId, inviteId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [AllowAnonymous]
    [HttpGet("{groupId:guid}/rules")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicGroups)]
    public async Task<IActionResult> GetRulesAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var result = await rules.GetRulesAsync(groupId, TryGetViewerUserId(User), cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpPost("{groupId:guid}/rules")]
    public async Task<IActionResult> CreateRuleAsync(
        Guid groupId,
        CreateGroupRuleRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await rules.CreateRuleAsync(actorUserId, groupId, request, cancellationToken);
        return result.Succeeded
            ? Created($"/api/groups/{groupId}/rules/{result.Value!.Id}", result.Value)
            : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpPatch("{groupId:guid}/rules/{ruleId:guid}")]
    public async Task<IActionResult> UpdateRuleAsync(
        Guid groupId,
        Guid ruleId,
        UpdateGroupRuleRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await rules.UpdateRuleAsync(actorUserId, groupId, ruleId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpDelete("{groupId:guid}/rules/{ruleId:guid}")]
    public async Task<IActionResult> DeleteRuleAsync(
        Guid groupId,
        Guid ruleId,
        CancellationToken cancellationToken) =>
        await ExecuteAsync(actorUserId => rules.DeleteRuleAsync(
            actorUserId,
            groupId,
            ruleId,
            cancellationToken));

    [AllowAnonymous]
    [HttpGet("{groupId:guid}/posts")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicPosts)]
    public async Task<IActionResult> GetPostsAsync(
        Guid groupId,
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken)
    {
        var result = await posts.GetPostsAsync(
            groupId,
            TryGetViewerUserId(User),
            request.Cursor,
            request.Limit,
            cancellationToken);
        return result.Succeeded ? Ok(result.Value) : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpPost("{groupId:guid}/posts")]
    public async Task<IActionResult> CreatePostAsync(
        Guid groupId,
        CreatePostRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await posts.CreatePostAsync(actorUserId, groupId, request, cancellationToken);
        return result.Succeeded
            ? Created($"/api/posts/{result.Value!.Id}", result.Value)
            : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    [HttpDelete("{groupId:guid}/posts/{postId:guid}")]
    public async Task<IActionResult> RemovePostAsync(
        Guid groupId,
        Guid postId,
        CancellationToken cancellationToken) =>
        await ExecuteAsync(actorUserId => posts.RemovePostAsync(
            actorUserId,
            groupId,
            postId,
            cancellationToken));

    private async Task<IActionResult> ExecuteAsync(
        Func<Guid, Task<ApplicationResult>> command)
    {
        if (!TryGetActorUserId(User, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await command(actorUserId);
        return result.Succeeded ? NoContent() : new ObjectResult(result.Error!.ToProblemDetails()) { StatusCode = result.Error!.ToStatusCode() };
    }

    private static bool TryGetActorUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out userId);

    private static Guid? TryGetViewerUserId(ClaimsPrincipal principal) =>
        TryGetActorUserId(principal, out var userId) ? userId : null;
}
