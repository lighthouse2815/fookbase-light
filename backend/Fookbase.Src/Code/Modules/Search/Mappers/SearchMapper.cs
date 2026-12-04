using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Modules.Search.DTOs.Responses;
using Fookbase.Api.Modules.Search.Repositories;
using Fookbase.Api.Modules.Profile.Common;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Search.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class SearchMapper
{
    [MapProperty(nameof(SearchRepository.PersonRow.Username), nameof(SearchPersonResponse.Username), Use = nameof(ProfileHandle))]
    [MapProperty(nameof(SearchRepository.PersonRow.Bio), nameof(SearchPersonResponse.Bio), Use = nameof(ShortBio))]
    [MapPropertyFromSource(nameof(SearchPersonResponse.AvatarUrl), Use = nameof(PersonAvatarUrl))]
    internal static partial SearchPersonResponse ToPersonResponse(SearchRepository.PersonRow person);

    [MapProperty(nameof(SearchRepository.GroupRow.Description), nameof(SearchGroupResponse.Description), Use = nameof(ShortBio))]
    [MapPropertyFromSource(nameof(SearchGroupResponse.CoverUrl), Use = nameof(GroupCoverUrl))]
    [MapPropertyFromSource(nameof(SearchGroupResponse.ViewerMembershipState), Use = nameof(GroupMembershipState))]
    internal static partial SearchGroupResponse ToGroupResponse(SearchRepository.GroupRow group);

    [MapProperty(nameof(SearchRepository.PageRow.Bio), nameof(SearchPageResponse.Bio), Use = nameof(ShortBio))]
    [MapPropertyFromSource(nameof(SearchPageResponse.AvatarUrl), Use = nameof(PageAvatarUrl))]
    internal static partial SearchPageResponse ToPageResponse(SearchRepository.PageRow page);

    [MapProperty(nameof(PostResponse.Id), nameof(SearchPostResponse.PostId))]
    [MapProperty(nameof(PostResponse.Content), nameof(SearchPostResponse.Snippet), Use = nameof(Snippet))]
    [MapProperty(nameof(PostResponse.ContainerType), nameof(SearchPostResponse.ContainerType), Use = nameof(DefaultContainerType))]
    [MapPropertyFromSource(nameof(SearchPostResponse.Post))]
    internal static partial SearchPostResponse ToPostResponse(PostResponse post, Guid containerId, string? groupName);

    [MapProperty(nameof(SearchRepository.EventRow.Id), nameof(SearchEventResponse.EventId))]
    [MapProperty(nameof(SearchRepository.EventRow.Going), nameof(SearchEventResponse.GoingCount))]
    [MapProperty(nameof(SearchRepository.EventRow.Interested), nameof(SearchEventResponse.InterestedCount))]
    [MapPropertyFromSource(nameof(SearchEventResponse.CoverUrl), Use = nameof(EventCoverUrl))]
    internal static partial SearchEventResponse ToEventResponse(SearchRepository.EventRow item, string hostName);

    [MapProperty(nameof(Post.Id), nameof(SearchReelResponse.ReelId))]
    [MapProperty(nameof(Post.Content), nameof(SearchReelResponse.Snippet), Use = nameof(Snippet))]
    internal static partial SearchReelResponse ToReelResponse(
        Post reel, SearchReelAuthorResponse author, SearchReelMediaResponse media, int commentCount, int reactionCount, long viewCount);

    [MapPropertyFromSource(nameof(SearchReelMediaResponse.VideoAccessPath), Use = nameof(ReelVideoAccessPath))]
    [MapPropertyFromSource(nameof(SearchReelMediaResponse.PosterAccessPath), Use = nameof(ReelPosterAccessPath))]
    internal static partial SearchReelMediaResponse ToReelMediaResponse(SearchRepository.ReelMediaRow media);

    [MapProperty(nameof(HashtagSearchResult.NormalizedName), nameof(SearchHashtagResponse.Tag))]
    internal static partial SearchHashtagResponse ToHashtagResponse(HashtagSearchResult hashtag);

    private static string? PersonAvatarUrl(SearchRepository.PersonRow person) =>
        UserProfileRoutes.AvatarUrl(person.UserId);

    private static string? GroupCoverUrl(SearchRepository.GroupRow group) =>
        group.CoverMediaId is null ? null : $"/api/groups/{group.GroupId}/cover";

    private static string? GroupMembershipState(SearchRepository.GroupRow group) =>
        group.IsMember ? "member" : group.HasPendingRequest ? "pending" : null;

    private static string? PageAvatarUrl(SearchRepository.PageRow page) =>
        page.AvatarMediaId is null ? null : $"/api/pages/{page.PageId}/avatar";

    private static string? EventCoverUrl(SearchRepository.EventRow item) =>
        item.CoverMediaId is null ? null : $"/api/events/{item.Id}/cover";

    private static string ReelVideoAccessPath(SearchRepository.ReelMediaRow media) => $"/api/reels/{media.ReelId}/video/access";

    private static string ReelPosterAccessPath(SearchRepository.ReelMediaRow media) => $"/api/reels/{media.ReelId}/poster/access";

    private static string MapGroupPrivacy(GroupPrivacy value) => value.ToString().ToLowerInvariant();

    private static string MapEventHostType(EventHostType value) => value.ToString().ToLowerInvariant();

    private static string MapEventLocationType(EventLocationType value) => value.ToString().ToLowerInvariant();

    [UserMapping(Default = false)]
    private static string ProfileHandle(string? username) => PublicProfileHandle.From(username);

    [UserMapping(Default = false)]
    private static string DefaultContainerType(string? value) => value ?? "profile";

    [UserMapping(Default = false)]
    private static string? ShortBio(string? value) => value is null ? null : Snippet(value);

    [UserMapping(Default = false)]
    private static string Snippet(string value) => value.Length <= 280 ? value : value[..280].TrimEnd() + "…";
}
