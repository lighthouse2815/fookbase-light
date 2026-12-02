using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Admin.DTOs.Requests;

public sealed record UpdateCommunityRestrictionRequest(
    [Required] bool? Restricted,
    [Required, TrimmedStringLength(500, MinimumLength = 1)] string Reason,
    [TrimmedStringLength(2_000)] string? InternalNote);
