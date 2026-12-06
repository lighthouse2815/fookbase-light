using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Pages.Common;
using Fookbase.Api.Modules.Pages.DTOs.Requests;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Pages.Controllers;

[ApiController]
[Route("api/pages")]
public sealed class PagesController(
    PagesService pagesService,
    PageMembershipService pageMembershipService) : ControllerBase
{
    [HttpPost]
    [Authorize]
    public async Task<IResult> CreateAsync(
        CreatePageRequest request,
        CancellationToken cancellationToken)
    {
        var response = await pagesService.CreateAsync(User.GetUserId(), request, cancellationToken);
        return Results.Created($"/api/pages/{response.Id}", response);
    }

    [HttpGet("{idOrUsername}")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicPages)]
    [AllowAnonymous]
    public async Task<IResult> GetAsync(
        string idOrUsername,
        CancellationToken cancellationToken) =>
        Results.Ok(await pagesService.GetAsync(idOrUsername, User.GetUserIdOrNull(), cancellationToken));

    [HttpPatch("{pageId:guid}")]
    [Authorize]
    public async Task<IResult> UpdateAsync(
        Guid pageId,
        UpdatePageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await pagesService.UpdateAsync(User.GetUserId(), pageId, request, cancellationToken));

    [HttpPatch("{pageId:guid}/media")]
    [Authorize]
    public async Task<IResult> SetMediaAsync(
        Guid pageId,
        SetPageMediaRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await pagesService.SetMediaAsync(User.GetUserId(), pageId, request, cancellationToken));

    [HttpDelete("{pageId:guid}")]
    [Authorize]
    public async Task<IResult> DeleteAsync(
        Guid pageId,
        CancellationToken cancellationToken)
    {
        await pagesService.DeleteAsync(User.GetUserId(), pageId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("{pageId:guid}/publish")]
    [Authorize]
    public async Task<IResult> PublishAsync(
        Guid pageId,
        CancellationToken cancellationToken) =>
        Results.Ok(await pagesService.PublishAsync(User.GetUserId(), pageId, cancellationToken));

    [HttpPost("{pageId:guid}/unpublish")]
    [Authorize]
    public async Task<IResult> UnpublishAsync(
        Guid pageId,
        CancellationToken cancellationToken) =>
        Results.Ok(await pagesService.UnpublishAsync(User.GetUserId(), pageId, cancellationToken));

    [HttpPost("{pageId:guid}/follow")]
    [Authorize]
    public async Task<IResult> FollowAsync(
        Guid pageId,
        CancellationToken cancellationToken)
    {
        await pagesService.FollowAsync(User.GetUserId(), pageId, cancellationToken);
        return Results.NoContent();
    }

    [HttpDelete("{pageId:guid}/follow")]
    [Authorize]
    public async Task<IResult> UnfollowAsync(
        Guid pageId,
        CancellationToken cancellationToken)
    {
        await pagesService.UnfollowAsync(User.GetUserId(), pageId, cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("mine")]
    [Authorize]
    public async Task<IResult> GetMineAsync(
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = PagePagination.DefaultPageSize) =>
        Results.Ok(await pagesService.GetMineAsync(User.GetUserId(), cursor, limit, cancellationToken));

    [HttpGet("following")]
    [Authorize]
    public async Task<IResult> GetFollowingAsync(
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = PagePagination.DefaultPageSize) =>
        Results.Ok(await pagesService.GetFollowingAsync(User.GetUserId(), cursor, limit, cancellationToken));

    [HttpGet("discover")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicPages)]
    [AllowAnonymous]
    public async Task<IResult> DiscoverAsync(
        CancellationToken cancellationToken,
        string? query = null,
        string? cursor = null,
        int limit = PagePagination.DefaultPageSize) =>
        Results.Ok(await pagesService.DiscoverAsync(query, cursor, limit, User.GetUserIdOrNull(), cancellationToken));

    [HttpGet("{pageId:guid}/members")]
    [Authorize]
    public async Task<IResult> GetMembersAsync(
        Guid pageId,
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = PagePagination.DefaultPageSize) =>
        Results.Ok(await pageMembershipService.GetMembersAsync(User.GetUserId(), pageId, cursor, limit, cancellationToken));

    [HttpPost("{pageId:guid}/invitations")]
    [Authorize]
    public async Task<IResult> InviteAsync(
        Guid pageId,
        CreatePageRoleInvitationRequest request,
        CancellationToken cancellationToken)
    {
        var response = await pageMembershipService.InviteAsync(User.GetUserId(), pageId, request, cancellationToken);
        return Results.Created($"/api/pages/{pageId}/invitations/{response.Id}", response);
    }

    [HttpGet("invitations/mine")]
    [Authorize]
    public async Task<IResult> GetMyInvitationsAsync(
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = PagePagination.DefaultPageSize) =>
        Results.Ok(await pageMembershipService.GetMyInvitationsAsync(User.GetUserId(), cursor, limit, cancellationToken));

    [HttpPost("invitations/{inviteId:guid}/accept")]
    [Authorize]
    public async Task<IResult> AcceptInvitationAsync(
        Guid inviteId,
        CancellationToken cancellationToken) =>
        Results.Ok(await pageMembershipService.AcceptInvitationAsync(User.GetUserId(), inviteId, cancellationToken));

    [HttpPost("invitations/{inviteId:guid}/decline")]
    [Authorize]
    public async Task<IResult> DeclineInvitationAsync(
        Guid inviteId,
        CancellationToken cancellationToken) =>
        Results.Ok(await pageMembershipService.DeclineInvitationAsync(User.GetUserId(), inviteId, cancellationToken));

    [HttpPatch("{pageId:guid}/members/{userId:guid}/role")]
    [Authorize]
    public async Task<IResult> ChangeRoleAsync(
        Guid pageId,
        Guid userId,
        ChangePageMemberRoleRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await pageMembershipService.ChangeMemberRoleAsync(User.GetUserId(), pageId, userId, request, cancellationToken));

    [HttpDelete("{pageId:guid}/members/{userId:guid}")]
    [Authorize]
    public async Task<IResult> RemoveMemberAsync(
        Guid pageId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await pageMembershipService.RemoveMemberAsync(User.GetUserId(), pageId, userId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("{pageId:guid}/transfer-ownership")]
    [Authorize]
    public async Task<IResult> TransferOwnershipAsync(
        Guid pageId,
        TransferPageOwnershipRequest request,
        CancellationToken cancellationToken)
    {
        await pageMembershipService.TransferOwnershipAsync(User.GetUserId(), pageId, request, cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("{pageId:guid}/posts")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicPosts)]
    [AllowAnonymous]
    public async Task<IResult> GetPostsAsync(
        Guid pageId,
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = PagePagination.DefaultPageSize) =>
        Results.Ok(await pagesService.GetPostsAsync(pageId, User.GetUserIdOrNull(), cursor, limit, cancellationToken));

    [HttpPost("{pageId:guid}/posts")]
    [Authorize]
    public async Task<IResult> CreatePostAsync(
        Guid pageId,
        CreatePostRequest request,
        CancellationToken cancellationToken)
    {
        var response = await pagesService.CreatePostAsync(User.GetUserId(), pageId, request, cancellationToken);
        return Results.Created($"/api/posts/{response.Id}", response);
    }

    [HttpGet("{pageId:guid}/avatar")]
    [AllowAnonymous]
    public async Task<IResult> GetAvatarAsync(
        Guid pageId,
        CancellationToken cancellationToken,
        bool redirect = true) => await GetMediaAsync(pageId, PageMediaSlot.AVATAR, redirect, cancellationToken);

    [HttpGet("{pageId:guid}/cover")]
    [AllowAnonymous]
    public async Task<IResult> GetCoverAsync(
        Guid pageId,
        CancellationToken cancellationToken,
        bool redirect = true) => await GetMediaAsync(pageId, PageMediaSlot.COVER, redirect, cancellationToken);

    private async Task<IResult> GetMediaAsync(Guid pageId, PageMediaSlot slot, bool redirect, CancellationToken cancellationToken)
    {
        var media = await pagesService.GetMediaAsync(pageId, slot, User.GetUserIdOrNull(), cancellationToken);
        return redirect ? Results.Redirect(media.Url) : Results.Ok(media);
    }
}
