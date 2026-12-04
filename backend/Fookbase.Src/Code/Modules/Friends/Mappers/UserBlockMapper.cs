using System.Linq.Expressions;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Entities;

namespace Fookbase.Api.Modules.Friends.Mappers;

internal static class UserBlockMapper
{
    internal static Expression<Func<UserBlock, BlockedUserResponse>> ProjectBlockedUserResponse { get; } =
        block => new BlockedUserResponse(block.BlockedUserId, block.CreatedAtUtc, null);
}
