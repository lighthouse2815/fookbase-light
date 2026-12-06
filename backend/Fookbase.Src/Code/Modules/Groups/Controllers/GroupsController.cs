using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.Services;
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
    GroupsService groupsService,
    GroupMembershipService groupMembershipService,
    GroupInvitationsService groupInvitationsService,
    GroupPostsService groupPostsService,
    GroupRulesService groupRulesService) : ControllerBase
{
    [HttpPost]
    public async Task<IResult> CreateAsync(
        CreateGroupRequest request,
        CancellationToken cancellationToken)
    {
        var response = await groupsService.CreateAsync(User.GetUserId(), request, cancellationToken);
        return Results.Created($"/api/groups/{response.Id}", response);
    }

    [AllowAnonymous]
    [HttpGet("{groupId:guid}")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicGroups)]
    public async Task<IResult> GetAsync(
        Guid groupId,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupsService.GetAsync(groupId, User.GetUserIdOrNull(), cancellationToken));

    [HttpGet("mine")]
    public async Task<IResult> GetMineAsync(
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupsService.GetMineAsync(User.GetUserId(), request.Cursor, request.Limit, cancellationToken));

    [AllowAnonymous]
    [HttpGet("discover")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.GroupDiscovery)]
    public async Task<IResult> DiscoverAsync(
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken,
        string? query = null) =>
        Results.Ok(await groupsService.DiscoverAsync(User.GetUserIdOrNull(), query, request.Cursor, request.Limit, cancellationToken));

    [HttpGet("feed")]
    public async Task<IResult> GetFeedAsync(
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupPostsService.GetFeedAsync(User.GetUserId(), request.Cursor, request.Limit, cancellationToken));

    [HttpGet("invites/mine")]
    public async Task<IResult> GetMyInvitesAsync(
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupInvitationsService.GetMyInvitesAsync(User.GetUserId(), request.Cursor, request.Limit, cancellationToken));

    [AllowAnonymous]
    [HttpGet("{groupId:guid}/cover")]
    public async Task<IResult> GetCoverAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var cover = await groupsService.GetCoverAsync(groupId, User.GetUserIdOrNull(), cancellationToken);
        return Results.Redirect(cover.Url);
    }

    [HttpGet("{groupId:guid}/cover/access")]
    public async Task<IResult> GetCoverAccessAsync(
        Guid groupId,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupsService.GetCoverAsync(groupId, User.GetUserId(), cancellationToken));

    [HttpPatch("{groupId:guid}")]
    public async Task<IResult> UpdateAsync(
        Guid groupId,
        UpdateGroupRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupsService.UpdateAsync(User.GetUserId(), groupId, request, cancellationToken));

    [HttpDelete("{groupId:guid}")]
    public async Task<IResult> DeleteAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        await groupsService.DeleteAsync(User.GetUserId(), groupId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("{groupId:guid}/join")]
    public async Task<IResult> JoinAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var joinRequest = await groupMembershipService.JoinAsync(User.GetUserId(), groupId, cancellationToken);
        return joinRequest is null ? Results.NoContent() : Results.Ok(joinRequest);
    }

    [HttpPost("{groupId:guid}/leave")]
    public async Task<IResult> LeaveAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        await groupMembershipService.LeaveAsync(User.GetUserId(), groupId, cancellationToken);
        return Results.NoContent();
    }

    [AllowAnonymous]
    [HttpGet("{groupId:guid}/members")]
    public async Task<IResult> GetMembersAsync(
        Guid groupId,
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupMembershipService.GetMembersAsync(
            groupId,
            User.GetUserIdOrNull(),
            request.Cursor,
            request.Limit,
            cancellationToken));

    [HttpPatch("{groupId:guid}/members/{userId:guid}/role")]
    public async Task<IResult> ChangeMemberRoleAsync(
        Guid groupId,
        Guid userId,
        ChangeGroupMemberRoleRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupMembershipService.ChangeMemberRoleAsync(
            User.GetUserId(),
            groupId,
            userId,
            request,
            cancellationToken));

    [HttpDelete("{groupId:guid}/members/{userId:guid}")]
    public async Task<IResult> RemoveMemberAsync(
        Guid groupId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await groupMembershipService.RemoveMemberAsync(User.GetUserId(), groupId, userId, cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("{groupId:guid}/join-requests")]
    public async Task<IResult> GetJoinRequestsAsync(
        Guid groupId,
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupMembershipService.GetJoinRequestsAsync(
            User.GetUserId(),
            groupId,
            request.Cursor,
            request.Limit,
            cancellationToken));

    [HttpPost("{groupId:guid}/join-requests/{requestId:guid}/approve")]
    public async Task<IResult> ApproveJoinRequestAsync(
        Guid groupId,
        Guid requestId,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupMembershipService.ApproveJoinRequestAsync(
            User.GetUserId(),
            groupId,
            requestId,
            cancellationToken));

    [HttpPost("{groupId:guid}/join-requests/{requestId:guid}/decline")]
    public async Task<IResult> DeclineJoinRequestAsync(
        Guid groupId,
        Guid requestId,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupMembershipService.DeclineJoinRequestAsync(
            User.GetUserId(),
            groupId,
            requestId,
            cancellationToken));

    [HttpPost("{groupId:guid}/invites")]
    public async Task<IResult> InviteAsync(
        Guid groupId,
        CreateGroupInviteRequest request,
        CancellationToken cancellationToken)
    {
        var response = await groupInvitationsService.InviteAsync(User.GetUserId(), groupId, request, cancellationToken);
        return Results.Created($"/api/groups/{groupId}/invites/{response.Id}", response);
    }

    [HttpPost("{groupId:guid}/invites/{inviteId:guid}/accept")]
    public async Task<IResult> AcceptInviteAsync(
        Guid groupId,
        Guid inviteId,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupInvitationsService.AcceptInviteAsync(User.GetUserId(), groupId, inviteId, cancellationToken));

    [HttpPost("{groupId:guid}/invites/{inviteId:guid}/decline")]
    public async Task<IResult> DeclineInviteAsync(
        Guid groupId,
        Guid inviteId,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupInvitationsService.DeclineInviteAsync(User.GetUserId(), groupId, inviteId, cancellationToken));

    [AllowAnonymous]
    [HttpGet("{groupId:guid}/rules")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicGroups)]
    public async Task<IResult> GetRulesAsync(
        Guid groupId,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupRulesService.GetRulesAsync(groupId, User.GetUserIdOrNull(), cancellationToken));

    [HttpPost("{groupId:guid}/rules")]
    public async Task<IResult> CreateRuleAsync(
        Guid groupId,
        CreateGroupRuleRequest request,
        CancellationToken cancellationToken)
    {
        var response = await groupRulesService.CreateRuleAsync(User.GetUserId(), groupId, request, cancellationToken);
        return Results.Created($"/api/groups/{groupId}/rules/{response.Id}", response);
    }

    [HttpPatch("{groupId:guid}/rules/{ruleId:guid}")]
    public async Task<IResult> UpdateRuleAsync(
        Guid groupId,
        Guid ruleId,
        UpdateGroupRuleRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupRulesService.UpdateRuleAsync(User.GetUserId(), groupId, ruleId, request, cancellationToken));

    [HttpDelete("{groupId:guid}/rules/{ruleId:guid}")]
    public async Task<IResult> DeleteRuleAsync(
        Guid groupId,
        Guid ruleId,
        CancellationToken cancellationToken)
    {
        await groupRulesService.DeleteRuleAsync(
            User.GetUserId(),
            groupId,
            ruleId,
            cancellationToken);
        return Results.NoContent();
    }

    [AllowAnonymous]
    [HttpGet("{groupId:guid}/posts")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicPosts)]
    public async Task<IResult> GetPostsAsync(
        Guid groupId,
        [FromQuery] GroupPageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await groupPostsService.GetPostsAsync(
            groupId,
            User.GetUserIdOrNull(),
            request.Cursor,
            request.Limit,
            cancellationToken));

    [HttpPost("{groupId:guid}/posts")]
    public async Task<IResult> CreatePostAsync(
        Guid groupId,
        CreatePostRequest request,
        CancellationToken cancellationToken)
    {
        var response = await groupPostsService.CreatePostAsync(User.GetUserId(), groupId, request, cancellationToken);
        return Results.Created($"/api/posts/{response.Id}", response);
    }

    [HttpDelete("{groupId:guid}/posts/{postId:guid}")]
    public async Task<IResult> RemovePostAsync(
        Guid groupId,
        Guid postId,
        CancellationToken cancellationToken)
    {
        await groupPostsService.RemovePostAsync(
            User.GetUserId(),
            groupId,
            postId,
            cancellationToken);
        return Results.NoContent();
    }
}
