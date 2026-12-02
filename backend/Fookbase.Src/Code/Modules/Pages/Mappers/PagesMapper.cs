using Fookbase.Api.Modules.Pages.DTOs.Responses;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Pages.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class PagesMapper
{
    internal static PageResponse ToPageResponse(Page page, int followerCount, bool isFollowing, PageRole? role) =>
        MapPage(page, followerCount, isFollowing, role is null ? null : RoleName(role.Value));

    [MapPropertyFromSource(nameof(PageResponse.AvatarUrl), Use = nameof(AvatarUrl))]
    [MapPropertyFromSource(nameof(PageResponse.CoverUrl), Use = nameof(CoverUrl))]
    private static partial PageResponse MapPage(Page page, int followerCount, bool isFollowing, string? viewerRole);

    internal static partial PageRoleInvitationResponse ToInvitationResponse(PageRoleInvitation invitation);

    internal static partial PageMemberResponse ToMemberResponse(PageMember member, string username, string displayName);

    internal static string RoleName(PageRole role) => role.ToString().ToLowerInvariant();

    private static string StatusName(PageStatus status) => status.ToString().ToLowerInvariant();

    private static string InvitationStatusName(PageRoleInvitationStatus status) => status.ToString().ToLowerInvariant();

    private static string? AvatarUrl(Page page) => page.AvatarMediaId is null ? null : $"/api/pages/{page.Id}/avatar";

    private static string? CoverUrl(Page page) => page.CoverMediaId is null ? null : $"/api/pages/{page.Id}/cover";
}
