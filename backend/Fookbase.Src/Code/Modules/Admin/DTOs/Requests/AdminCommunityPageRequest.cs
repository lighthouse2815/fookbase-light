using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Modules.Admin.DTOs.Requests;

public sealed record AdminCommunityPageRequest(
    [StringLength(120)] string? Query = null,
    [Range(0, int.MaxValue)] int Offset = 0,
    [Range(1, 100)] int Limit = 20);
