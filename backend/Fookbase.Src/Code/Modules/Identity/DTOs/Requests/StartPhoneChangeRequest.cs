using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record StartPhoneChangeRequest(
    [Required]
    [TrimmedStringLength(32)]
    [EmailOrPhoneNumber]
    string PhoneNumber,
    [MaxLength(1024)] string? Token = null);
