using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record VerifyContactChangeRequest(
    [Required]
    [StringLength(6, MinimumLength = 6)]
    string Code);
