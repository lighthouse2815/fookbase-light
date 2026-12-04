using System.Linq.Expressions;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Friends.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class FriendshipMapper
{
    [MapProperty(nameof(Friendship.CreatedAtUtc), nameof(FriendResponse.FriendsSinceUtc))]
    [MapperIgnoreTarget(nameof(FriendResponse.Profile))]
    internal static partial FriendResponse ToFriendResponse(Friendship friendship, Guid userId);

    internal static Expression<Func<Friendship, FriendResponse>> ProjectFriendResponse(Guid userId) =>
        friendship => new FriendResponse(
            friendship.User1Id == userId ? friendship.User2Id : friendship.User1Id,
            friendship.CreatedAtUtc,
            null);
}
