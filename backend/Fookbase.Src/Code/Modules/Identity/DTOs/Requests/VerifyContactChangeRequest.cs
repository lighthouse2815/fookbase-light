using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record VerifyContactChangeRequest(
    [NonEmptyGuid] Guid OtpId,
    [Required] [RegularExpression("[0-9]{6}")] string Code,
    [MaxLength(1024)] string? Token = null);
