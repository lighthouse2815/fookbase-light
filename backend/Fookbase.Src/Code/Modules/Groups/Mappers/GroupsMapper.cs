using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Groups.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class GroupsMapper
{
    internal static GroupResponse ToGroupResponse(Group group, int memberCount, GroupMemberRole? viewerRole) =>
        MapGroup(group, memberCount, viewerRole?.ToString().ToLowerInvariant());

    [MapPropertyFromSource(nameof(GroupResponse.CoverUrl), Use = nameof(CoverUrl))]
    private static partial GroupResponse MapGroup(Group group, int memberCount, string? viewerRole);

    internal static partial GroupRuleResponse ToRuleResponse(GroupRule rule);

    internal static partial GroupMemberResponse ToMemberResponse(
        GroupMember member, string? username = null, string? displayName = null, string? avatarUrl = null);

    internal static partial GroupJoinRequestResponse ToJoinRequestResponse(GroupJoinRequest request);

    [MapProperty(nameof(GroupInvite.GroupId), nameof(GroupInviteResponse.GroupId))]
    internal static partial GroupInviteResponse ToInviteResponse(GroupInvite invite, GroupResponse? group = null);

    private static string? CoverUrl(Group group) => group.CoverMediaId is null ? null : $"/api/groups/{group.Id}/cover";

    private static string MapPrivacy(GroupPrivacy value) => value.ToString().ToLowerInvariant();

    private static string MapRole(GroupMemberRole value) => value.ToString().ToLowerInvariant();

    private static string MapJoinStatus(GroupJoinRequestStatus value) => value.ToString().ToLowerInvariant();

    private static string MapInviteStatus(GroupInviteStatus value) => value.ToString().ToLowerInvariant();
}
