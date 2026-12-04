using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Profile.Projections;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Friends.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class FriendRequestMapper
{
    internal static partial FriendRequestResponse ToRequestResponse(
        FriendRequest request,
        AuthorDisplayIdentity? senderProfile = null,
        AuthorDisplayIdentity? receiverProfile = null);

    private static string MapStatus(FriendRequestStatus value) => value.ToString().ToLowerInvariant();
}
