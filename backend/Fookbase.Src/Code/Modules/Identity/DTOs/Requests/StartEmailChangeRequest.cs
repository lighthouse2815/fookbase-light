using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record StartEmailChangeRequest(
    [Required(ErrorMessage = "Địa chỉ email là bắt buộc.")]
    [TrimmedStringLength(256, ErrorMessage = "Địa chỉ email không được vượt quá {1} ký tự.")]
    [EmailAddress(ErrorMessage = "Địa chỉ email không hợp lệ.")]
    string Email,
    [MaxLength(1024)] string? Token = null);
