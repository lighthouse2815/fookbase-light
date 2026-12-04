using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Projections;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Friends.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class UserFollowMapper
{
    internal static partial UserFollowResponse ToFollowResponse(FollowRow follow);
}
