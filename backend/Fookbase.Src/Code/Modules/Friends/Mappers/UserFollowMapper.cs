using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Repositories;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Friends.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class UserFollowMapper
{
    [MapValue(nameof(UserFollowResponse.Username), "")]
    internal static partial UserFollowResponse ToFollowResponse(UserFollowRepository.FollowRow follow, string avatarUrl);
}
