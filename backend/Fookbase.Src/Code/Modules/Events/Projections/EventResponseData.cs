using Fookbase.Api.Modules.Events.DTOs.Responses;

namespace Fookbase.Api.Modules.Events.Projections;

internal sealed record EventResponseData(
    EventHostResponse? Host,
    string? CoverUrl,
    bool CanManage,
    bool IsHostBlocked);
